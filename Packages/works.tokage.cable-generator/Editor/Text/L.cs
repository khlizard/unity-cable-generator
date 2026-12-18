#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 画面とログに出す文を、いまの言語の文にして返す。
    /// 日本語の文をそのままキーにする：<c>L.T("重力でなじませる")</c>。日本語のとき、または訳が無いときは、渡した文をそのまま返す。
    /// 値を入れる文は <c>L.F("{0}が {1} cm 動きます", name, cm)</c> と書く（訳で語順を変えられるよう、番号つきの書式にする）。
    /// 同じ文で意味が違うときだけ、文脈を足す：<c>L.T("固定", "中間点")</c>。
    /// メソッドの外に作り置く文は <c>L.N("…")</c> で印だけ付け、出す所で <c>L.T(変数)</c> を通す。
    ///
    /// 訳の表は、言語ごとに Editor/Text/&lt;言語&gt;.tsv。1 行が「日本語（タブ）文脈（タブ）訳」。
    /// # で始まる行は注釈。改行・タブ・\ は \n・\t・\\ と書く。訳が空の行は、無いものと扱う。
    /// </summary>
    public static class L
    {
        /// <summary>言語の設定を覚える EditorPrefs のキー。値は AUTO か、言語の名前（"ja"、"en" など）</summary>
        public const string PREF_KEY = "TokageWorks.CableGenerator.Language";
        /// <summary>Unity のエディターの言語に合わせる（既定）</summary>
        public const string AUTO = "auto";
        /// <summary>元の言語。表を引かない</summary>
        public const string JAPANESE = "ja";
        /// <summary>確認用の仮の言語。全部の文を 【 】 で囲む。囲まれていない文が画面に残っていれば、まだ L を通していない所。
        /// 設定には保存できず、<see cref="SetOverride"/> でだけ使える</summary>
        public const string PSEUDO = "pseudo";

        public const string PSEUDO_OPEN = "【";
        public const string PSEUDO_CLOSE = "】";

        private const string ASSEMBLY_NAME = "TokageWorks.CableGenerator.Editor";
        private const char KEY_SEPARATOR = '\u0001';

        /// <summary>いまの言語が変わった。作り置きの文（タブの名前、メニューの項目）を作り直す合図</summary>
        public static event Action Changed;

        /// <summary>いまの言語が変わるたびに増える。作り置きの文が古いかどうかを、これで見分けられる</summary>
        public static int Version { get; private set; }

        private static readonly Dictionary<string, Dictionary<string, string>> tables = new Dictionary<string, Dictionary<string, string>>();
        private static readonly HashSet<string> triedFiles = new HashSet<string>();
        private static string overrideLanguage;
        private static string testLanguage;
        private static bool resolved;
        private static string current = JAPANESE;
        private static Dictionary<string, string> currentTable;
        private static bool pseudo;

        /// <summary>言語の設定（AUTO か、言語の名前）。この PC の全プロジェクトで共通</summary>
        public static string Setting
        {
            get => EditorPrefs.GetString(PREF_KEY, AUTO);
            set
            {
                string v = string.IsNullOrEmpty(value) || value == PSEUDO ? AUTO : value;
                if (v == AUTO) EditorPrefs.DeleteKey(PREF_KEY);
                else EditorPrefs.SetString(PREF_KEY, v);
                Invalidate();
            }
        }

        /// <summary>いま使っている言語の名前。訳の表が無い言語を選んでいるときは "ja"</summary>
        public static string Current
        {
            get { Resolve(); return current; }
        }

        /// <summary>選べる言語。日本語と、訳の表がある言語。1 つだけのときは、切り替えの欄を出さない</summary>
        public static IReadOnlyList<string> Available
        {
            get
            {
                var list = new List<string> { JAPANESE };
                string folder = TextFolder();
                if (folder != null && Directory.Exists(folder))
                {
                    foreach (string file in Directory.GetFiles(folder, "*.tsv"))
                    {
                        string name = Path.GetFileNameWithoutExtension(file);
                        if (name != JAPANESE && TableOf(name) != null && !list.Contains(name)) list.Add(name);
                    }
                }
                foreach (var pair in tables)
                    if (pair.Value != null && pair.Value.Count > 0 && !list.Contains(pair.Key)) list.Add(pair.Key);
                list.Sort(1, list.Count - 1, StringComparer.Ordinal);
                return list;
            }
        }

        /// <summary>文を、いまの言語にして返す</summary>
        public static string T(string text)
        {
            if (!resolved) Resolve();
            if (currentTable == null && !pseudo) return text;
            return Lookup(text, null);
        }

        /// <summary>作り置きの一覧（L.N で印を付けたもの）を、いまの言語にした写しを返す。日本語のときは、同じ配列をそのまま返す</summary>
        public static string[] Each(string[] texts)
        {
            if (!resolved) Resolve();
            if (texts == null || (currentTable == null && !pseudo)) return texts;
            var result = new string[texts.Length];
            for (int i = 0; i < texts.Length; i++) result[i] = Lookup(texts[i], null);
            return result;
        }

        /// <summary>文脈つきで引く。文脈つきの訳が無ければ、文脈なしの訳を使う</summary>
        public static string T(string text, string context)
        {
            if (!resolved) Resolve();
            if (currentTable == null && !pseudo) return text;
            return Lookup(text, context);
        }

        /// <summary>書式（{0}、{1:F1} など）をいまの言語にしてから、値を入れる</summary>
        public static string F(string format, object arg0)
        {
            return string.Format(T(format), arg0);
        }

        public static string F(string format, object arg0, object arg1)
        {
            return string.Format(T(format), arg0, arg1);
        }

        public static string F(string format, object arg0, object arg1, object arg2)
        {
            return string.Format(T(format), arg0, arg1, arg2);
        }

        public static string F(string format, params object[] args)
        {
            return string.Format(T(format), args);
        }

        /// <summary>
        /// ボタンや短いラベルの幅。日本語のときは、決めてある幅 japaneseWidth のまま（画面は変わらない）。
        /// ほかの言語では、出す文 shown が切れないよう、文の幅まで広げる
        /// </summary>
        internal static GUILayoutOption Width(float japaneseWidth, string shown)
        {
            if (Current == JAPANESE || string.IsNullOrEmpty(shown)) return GUILayout.Width(japaneseWidth);
            float needed = EditorStyles.miniButton.CalcSize(new GUIContent(shown)).x + 4f;
            return GUILayout.Width(Mathf.Max(japaneseWidth, needed));
        }

        /// <summary>
        /// 訳す文だという印だけを付けて、そのまま返す（訳さない）。作り置きの名前や一覧（フィールドの初期値）に使い、
        /// 画面に出す所で <see cref="T(string)"/> を通す。保存するデータに入る名前も、これで印を付ける
        /// </summary>
        public static string N(string text)
        {
            return text;
        }

        /// <summary>設定を変えずに、いまの言語だけを変える（テストと、仮の言語での確認用）。null で元に戻す。保存はしない</summary>
        public static void SetOverride(string language)
        {
            overrideLanguage = string.IsNullOrEmpty(language) ? null : language;
            Invalidate();
        }

        /// <summary>
        /// テストを回すあいだの言語（null で元に戻す）。テストは日本語の文で結果を確かめるので、この PC の設定や Unity の言語に
        /// 左右されないよう、テストの始めに "ja" にする。<see cref="SetOverride"/> のほうが優先し、SetOverride(null) では消えない
        /// </summary>
        internal static void SetTestLanguage(string language)
        {
            testLanguage = string.IsNullOrEmpty(language) ? null : language;
            Invalidate();
        }

        /// <summary>訳の表を、文字から読み込んで登録する（ファイルの表より優先する）。text が null なら登録を消す</summary>
        public static void LoadTable(string language, string text)
        {
            if (string.IsNullOrEmpty(language) || language == JAPANESE || language == PSEUDO) return;
            if (text == null)
            {
                tables.Remove(language);
                triedFiles.Remove(language);
            }
            else
            {
                tables[language] = Parse(text);
                triedFiles.Add(language);
            }
            Invalidate();
        }

        /// <summary>Unity のエディターの言語を、表の名前にする</summary>
        public static string NameOf(SystemLanguage language)
        {
            switch (language)
            {
                case SystemLanguage.Japanese: return JAPANESE;
                case SystemLanguage.English: return "en";
                case SystemLanguage.ChineseSimplified:
                case SystemLanguage.Chinese: return "zh-CN";
                case SystemLanguage.ChineseTraditional: return "zh-TW";
                case SystemLanguage.Korean: return "ko";
                default: return "en";
            }
        }

        // ---------------------------------------------------------------

        private static string Lookup(string text, string context)
        {
            if (string.IsNullOrEmpty(text)) return text;
            if (pseudo) return PSEUDO_OPEN + text + PSEUDO_CLOSE;
            if (!string.IsNullOrEmpty(context)
                && currentTable.TryGetValue(text + KEY_SEPARATOR + context, out string withContext)) return withContext;
            return currentTable.TryGetValue(text, out string found) ? found : text;
        }

        private static void Invalidate()
        {
            resolved = false;
            Version++;
            Changed?.Invoke();
        }

        private static void Resolve()
        {
            resolved = true;
            string want = overrideLanguage ?? testLanguage ?? Setting;
            if (want == AUTO) want = NameOf(EditorLanguage());

            pseudo = want == PSEUDO;
            if (pseudo)
            {
                current = PSEUDO;
                currentTable = null;
                return;
            }
            currentTable = want == JAPANESE ? null : TableOf(want);
            current = currentTable == null ? JAPANESE : want;
        }

        // Unity のエディターの言語（Preferences > Languages）。公開の API が無いので名前で呼び、取れなければ OS の言語にする
        private static SystemLanguage EditorLanguage()
        {
            try
            {
                var type = typeof(Editor).Assembly.GetType("UnityEditor.LocalizationDatabase");
                var property = type?.GetProperty("currentEditorLanguage",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (property != null) return (SystemLanguage)property.GetValue(null);
            }
            catch (Exception) { }
            return Application.systemLanguage;
        }

        // 訳が 1 つも無い表は、無いものと扱う（null を返す）
        private static Dictionary<string, string> TableOf(string language)
        {
            if (!tables.TryGetValue(language, out var table) && triedFiles.Add(language))
            {
                string folder = TextFolder();
                string file = folder == null ? null : Path.Combine(folder, language + ".tsv");
                if (file != null && File.Exists(file))
                {
                    table = Parse(File.ReadAllText(file));
                    tables[language] = table;
                }
            }
            return table != null && table.Count > 0 ? table : null;
        }

        // <ツール>/Editor/Text の、ディスク上の場所。パッケージとして入っているときも読めるよう、実際のパスにする
        private static string TextFolder()
        {
            string asmdef = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(ASSEMBLY_NAME);
            if (string.IsNullOrEmpty(asmdef)) return null;
            return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(asmdef), "Text"));
        }

        private static Dictionary<string, string> Parse(string text)
        {
            var table = new Dictionary<string, string>();
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                string[] cells = line.Split('\t');
                if (cells.Length < 3) continue;
                string source = Unescape(cells[0]);
                string context = Unescape(cells[1]);
                string translated = Unescape(cells[2]);
                if (source.Length == 0 || translated.Length == 0) continue;
                table[context.Length == 0 ? source : source + KEY_SEPARATOR + context] = translated;
            }
            return table;
        }

        private static string Unescape(string cell)
        {
            if (cell.IndexOf('\\') < 0) return cell;
            var sb = new System.Text.StringBuilder(cell.Length);
            for (int i = 0; i < cell.Length; i++)
            {
                char c = cell[i];
                if (c != '\\' || i + 1 >= cell.Length) { sb.Append(c); continue; }
                char next = cell[++i];
                if (next == 'n') sb.Append('\n');
                else if (next == 't') sb.Append('\t');
                else if (next == '\\') sb.Append('\\');
                else sb.Append('\\').Append(next);
            }
            return sb.ToString();
        }
    }
}
#endif
