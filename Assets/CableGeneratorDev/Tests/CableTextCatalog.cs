#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor.Compilation;

namespace TokageWorks
{
    /// <summary>
    /// パッケージのコードから、日本語の文字列を全部拾う（テストと、訳の表のひな形づくりに使う）。
    /// 拾った文字列ごとに、どこに書かれているか（L.T / L.F / L.N の中、属性、const、それ以外）を見分ける。
    /// C# を正しく解釈するわけではなく、文字列・注釈・括弧だけを追う。
    /// </summary>
    public static class CableTextCatalog
    {
        public enum Place
        {
            // L.T / L.F / L.N の、訳す文の引数
            Wrapped,
            // 属性（Tooltip、InspectorName など）。出す所で L.T を通す
            Attribute,
            // const。使う所で L.T を通す
            Constant,
            // どれでもない（包み忘れか、データ）
            Bare,
        }

        public class Entry
        {
            public string file;
            public int line;
            // 文字列の中身（エスケープを戻したもの）
            public string text;
            public Place place;
            public override string ToString() => $"{file}:{line} [{place}] {text}";
        }

        // ひらがな・カタカナ・漢字・全角の記号
        private static readonly Regex JAPANESE = new Regex("[぀-ヿ㐀-鿿＀-￯　-〿]");
        private static readonly HashSet<string> ATTRIBUTES = new HashSet<string>
        {
            "Tooltip", "InspectorName", "Header", "MenuItem", "ContextMenu", "CreateAssetMenu", "HelpURL", "Obsolete", "AddComponentMenu",
        };

        public static bool HasJapanese(string text) => !string.IsNullOrEmpty(text) && JAPANESE.IsMatch(text);

        /// <summary>パッケージの Editor フォルダ（ディスク上の場所）</summary>
        public static string EditorFolder()
        {
            string asmdef = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName("TokageWorks.CableGenerator.Editor");
            return Path.GetFullPath(Path.GetDirectoryName(asmdef));
        }

        /// <summary>パッケージの全部の .cs から、日本語の文字列を拾う</summary>
        public static List<Entry> Collect()
        {
            var entries = new List<Entry>();
            string folder = EditorFolder();
            string[] files = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories);
            System.Array.Sort(files, System.StringComparer.Ordinal);
            foreach (string file in files)
            {
                string name = file.Substring(folder.Length + 1).Replace('\\', '/');
                Scan(File.ReadAllText(file), name, entries);
            }
            return entries;
        }

        /// <summary>訳の表の 1 つの欄に書く形にする（改行・タブ・\ を \n・\t・\\ にする）</summary>
        public static string Escape(string text)
        {
            return text.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\t", "\\t").Replace("\r", string.Empty);
        }

        /// <summary>訳の表の 1 つの欄を、元の文に戻す</summary>
        public static string Unescape(string cell)
        {
            var sb = new StringBuilder(cell.Length);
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

        /// <summary>訳の表（「日本語 タブ 文脈 タブ 訳」の行）を読む。訳が空の行も入る。文脈つきの行は「日本語 \u0001 文脈」がキー</summary>
        public static Dictionary<string, string> ReadTable(string table)
        {
            var rows = new Dictionary<string, string>();
            foreach (string raw in table.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                string[] cells = line.Split('\t');
                string source = Unescape(cells[0]);
                string context = cells.Length > 1 ? Unescape(cells[1]) : string.Empty;
                rows[context.Length == 0 ? source : source + "\u0001" + context] = cells.Length > 2 ? Unescape(cells[2]) : string.Empty;
            }
            return rows;
        }

        /// <summary>
        /// 訳の表を作り直す：コードにある文（L を通すもの）を、ファイルごとに、出てくる順に並べる。
        /// existing（今の表）にある訳は残し、コードから消えた文の行は落とす。新しい文は、訳を空にして足す
        /// </summary>
        public static string BuildTable(string existing)
        {
            Dictionary<string, string> old = ReadTable(existing ?? string.Empty);
            var sb = new StringBuilder();
            foreach (string raw in (existing ?? string.Empty).Split('\n'))
            {
                // 先頭の注釈（表の説明）は残す
                string line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] != '#' || line.StartsWith("# ---")) break;
                sb.Append(line).Append('\n');
            }
            var seen = new HashSet<string>();
            string file = null;
            foreach (Entry entry in Collect())
            {
                if (entry.place == Place.Bare || !seen.Add(entry.text)) continue;
                if (entry.file != file)
                {
                    file = entry.file;
                    sb.Append("# --- ").Append(file).Append('\n');
                }
                string translated;
                old.TryGetValue(entry.text, out translated);
                sb.Append(Escape(entry.text)).Append("\t\t").Append(Escape(translated ?? string.Empty)).Append('\n');
            }
            // 文脈つきの行（同じ文で意味が違うもの）は、手で足したものなので残す
            bool header = false;
            foreach (var pair in old)
            {
                int at = pair.Key.IndexOf('\u0001');
                if (at < 0 || !seen.Contains(pair.Key.Substring(0, at))) continue;
                if (!header) { sb.Append("# --- 文脈つき\n"); header = true; }
                sb.Append(Escape(pair.Key.Substring(0, at))).Append('\t').Append(Escape(pair.Key.Substring(at + 1))).Append('\t').Append(Escape(pair.Value)).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>C# の文字（ファイルの全体でも、式の一部でもよい）から、日本語の文字列を拾って entries に足す</summary>
        public static void Scan(string source, string file, List<Entry> entries)
        {
            new Scanner(source, file, entries, 1, false).Run();
        }

        private class Open
        {
            public char bracket;
            // ( の前の名前（L.T、Tooltip など）。無ければ空
            public string callee = "";
            // この括弧の中で、これまでに出たコンマの数（いま何番目の引数か）
            public int commas;
        }

        private class Scanner
        {
            private readonly string src;
            private readonly string file;
            private readonly List<Entry> entries;
            private readonly int firstLine;
            // $"…{ここ}…" の中を見ているか（外側が包んであっても、穴の中の文字列は包まれていない）
            private readonly bool inHole;
            private readonly List<Open> stack = new List<Open>();
            private bool inConst;
            private int at;
            private int line;
            // 直前の、意味のある字句（名前や記号）をつないだもの。( の前の名前を知るのに使う
            private readonly StringBuilder lastName = new StringBuilder();

            public Scanner(string src, string file, List<Entry> entries, int firstLine, bool inHole)
            {
                this.src = src;
                this.file = file;
                this.entries = entries;
                this.firstLine = firstLine;
                this.inHole = inHole;
            }

            public void Run()
            {
                line = firstLine;
                while (at < src.Length)
                {
                    char c = src[at];
                    char next = at + 1 < src.Length ? src[at + 1] : '\0';
                    if (c == '\n') { line++; at++; }
                    else if (char.IsWhiteSpace(c)) at++;
                    else if (c == '/' && next == '/') SkipTo('\n');
                    else if (c == '/' && next == '*') { int end = src.IndexOf("*/", at + 2, System.StringComparison.Ordinal); Advance(end < 0 ? src.Length : end + 2); }
                    else if (c == '#' && IsLineStart()) SkipTo('\n');
                    else if (c == '"') { Regular(); lastName.Length = 0; }
                    else if ((c == '@' && next == '"')) { Verbatim(at + 1); lastName.Length = 0; }
                    else if ((c == '$' && next == '@') || (c == '@' && next == '$')) { Verbatim(at + 2); lastName.Length = 0; }
                    else if (c == '$' && next == '"') { Interpolated(); lastName.Length = 0; }
                    else if (c == '\'') { CharLiteral(); lastName.Length = 0; }
                    else if (char.IsLetter(c) || c == '_')
                    {
                        int start = at;
                        while (at < src.Length && (char.IsLetterOrDigit(src[at]) || src[at] == '_')) at++;
                        string word = src.Substring(start, at - start);
                        if (word == "const") inConst = true;
                        // 名前は「A.B」の形でつないで覚える
                        if (lastName.Length > 0 && lastName[lastName.Length - 1] != '.') lastName.Length = 0;
                        lastName.Append(word);
                    }
                    else
                    {
                        if (c == '.' && lastName.Length > 0) lastName.Append('.');
                        else
                        {
                            if (c == '(' || c == '[' || c == '{') stack.Add(new Open { bracket = c, callee = c == '(' ? lastName.ToString() : "" });
                            else if ((c == ')' || c == ']' || c == '}') && stack.Count > 0) stack.RemoveAt(stack.Count - 1);
                            else if (c == ',' && stack.Count > 0) stack[stack.Count - 1].commas++;
                            else if (c == ';') inConst = false;
                            lastName.Length = 0;
                        }
                        at++;
                    }
                }
            }

            private bool IsLineStart()
            {
                for (int i = at - 1; i >= 0 && src[i] != '\n'; i--)
                {
                    if (!char.IsWhiteSpace(src[i])) return false;
                }
                return true;
            }

            private void SkipTo(char end)
            {
                while (at < src.Length && src[at] != end) at++;
            }

            private void Advance(int to)
            {
                for (int i = at; i < to && i < src.Length; i++) if (src[i] == '\n') line++;
                at = to;
            }

            private Place PlaceNow()
            {
                Open open = stack.Count > 0 ? stack[stack.Count - 1] : null;
                if (open != null && open.bracket == '(')
                {
                    string callee = open.callee;
                    // L.T は 2 つ目の引数（文脈）も、訳の表のキーになる
                    if (!inHole && (callee == "L.F" || callee == "L.N") && open.commas == 0) return Place.Wrapped;
                    if (!inHole && callee == "L.T" && open.commas <= 1) return Place.Wrapped;
                    string last = callee.Substring(callee.LastIndexOf('.') + 1);
                    if (ATTRIBUTES.Contains(last)) return Place.Attribute;
                }
                return inConst ? Place.Constant : Place.Bare;
            }

            private void Add(string text, int atLine)
            {
                if (!HasJapanese(text)) return;
                entries.Add(new Entry { file = file, line = atLine, text = text, place = PlaceNow() });
            }

            private void Regular()
            {
                int startLine = line;
                var sb = new StringBuilder();
                at++;
                while (at < src.Length && src[at] != '"')
                {
                    if (src[at] == '\\' && at + 1 < src.Length)
                    {
                        sb.Append(Unescape(src[at + 1]));
                        at += 2;
                    }
                    else sb.Append(src[at++]);
                }
                at++;
                Add(sb.ToString(), startLine);
            }

            private static string Unescape(char c)
            {
                switch (c)
                {
                    case 'n': return "\n";
                    case 't': return "\t";
                    case 'r': return "\r";
                    case '0': return "\0";
                    case 'u': return "\\u";
                    default: return c.ToString();
                }
            }

            private void Verbatim(int quote)
            {
                int startLine = line;
                var sb = new StringBuilder();
                int i = quote + 1;
                while (i < src.Length)
                {
                    if (src[i] == '"')
                    {
                        if (i + 1 < src.Length && src[i + 1] == '"') { sb.Append('"'); i += 2; continue; }
                        break;
                    }
                    sb.Append(src[i++]);
                }
                Advance(i + 1);
                Add(sb.ToString(), startLine);
            }

            private void CharLiteral()
            {
                at++;
                while (at < src.Length && src[at] != '\'') at += src[at] == '\\' ? 2 : 1;
                at++;
            }

            // $"…" は、文字の部分に日本語があれば「包んでいない文」として拾い、{ } の中は式として見直す
            private void Interpolated()
            {
                int startLine = line;
                var text = new StringBuilder();
                at += 2;
                while (at < src.Length && src[at] != '"')
                {
                    char c = src[at];
                    if (c == '\\') { text.Append(src, at, 2); at += 2; }
                    else if (c == '{' && at + 1 < src.Length && src[at + 1] == '{') { text.Append('{'); at += 2; }
                    else if (c == '}' && at + 1 < src.Length && src[at + 1] == '}') { text.Append('}'); at += 2; }
                    else if (c == '{')
                    {
                        int end = HoleEnd(at + 1);
                        new Scanner(src.Substring(at + 1, end - at - 1), file, entries, line, true).Run();
                        Advance(end + 1);
                    }
                    else
                    {
                        if (c == '\n') line++;
                        text.Append(c);
                        at++;
                    }
                }
                at++;
                if (HasJapanese(text.ToString())) entries.Add(new Entry { file = file, line = startLine, text = text.ToString(), place = Place.Bare });
            }

            private int HoleEnd(int from)
            {
                int depth = 0;
                int i = from;
                while (i < src.Length)
                {
                    char c = src[i];
                    if (c == '"') { i++; while (i < src.Length && src[i] != '"') i += src[i] == '\\' ? 2 : 1; }
                    else if (c == '\'') { i++; while (i < src.Length && src[i] != '\'') i += src[i] == '\\' ? 2 : 1; }
                    else if (c == '(' || c == '[' || c == '{') depth++;
                    else if (c == ')' || c == ']') depth--;
                    else if (c == '}')
                    {
                        if (depth == 0) return i;
                        depth--;
                    }
                    i++;
                }
                return src.Length - 1;
            }
        }
    }
}
#endif
