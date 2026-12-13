using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace TokageWorks
{
    /// <summary>
    /// パッケージのコードに、L を通していない日本語の文字列が無いことを確かめる。
    /// 新しい文を足すときは L.T("…") か L.F("…{0}…", 値) で包む。作り置きの名前は L.N("…") で印を付け、出す所で L.T を通す。
    /// 訳さないデータ（保存した名前との比較など）は、下の DATA に理由つきで書く。
    /// </summary>
    public class CableTextGuardTests
    {
        // 「ファイル|文字列」。画面に出さないので、包まないもの
        private static readonly string[] DATA =
        {
            // メニューの項目の名前で「/」がサブメニューになるのを避けるための、全角の斜線
            "UI/CableCustomizeWindow.cs|／",
            // 差し込み口の名前を比べる前に取り除く、全角の空白
            "Services/CablePort.cs|　",
        };

        [Test]
        public void EveryJapaneseText_GoesThroughL()
        {
            List<CableTextCatalog.Entry> entries = CableTextCatalog.Collect();
            Assert.Greater(entries.Count, 800, "文字列を拾えていない（フォルダの場所が変わった？）");
            var allowed = new HashSet<string>(DATA);
            var used = new HashSet<string>();
            var bare = new List<string>();
            foreach (CableTextCatalog.Entry entry in entries)
            {
                if (entry.place != CableTextCatalog.Place.Bare) continue;
                string key = entry.file + "|" + entry.text;
                if (allowed.Contains(key)) used.Add(key);
                else bare.Add(entry.ToString());
            }
            Assert.IsEmpty(bare, "L.T / L.F / L.N で包んでいない日本語の文字列があります:\n" + string.Join("\n", bare.ToArray()));
            CollectionAssert.AreEquivalent(DATA, used.ToArray(), "DATA に、もう無い項目があります");
        }

        [Test]
        public void Constants_AreTranslatedWhereTheyAreShown()
        {
            // const の文は、宣言では包めない。使う所で L.T(名前) を通しているか、名前がデータ（比べるだけ）だと分かっていること
            // PSEUDO_OPEN・PSEUDO_CLOSE は、仮の言語の囲み（訳す文ではない）
            var data = new HashSet<string> { "OTHER", "NEW_GATHER_NAME", "OLD_GATHER_NAME", "PSEUDO_OPEN", "PSEUDO_CLOSE" };
            string folder = CableTextCatalog.EditorFolder();
            foreach (CableTextCatalog.Entry entry in CableTextCatalog.Collect())
            {
                if (entry.place != CableTextCatalog.Place.Constant) continue;
                string[] lines = File.ReadAllLines(Path.Combine(folder, entry.file));
                var match = System.Text.RegularExpressions.Regex.Match(lines[entry.line - 1], @"const\s+string\s+(\w+)");
                Assert.IsTrue(match.Success, "const の名前を読めません: " + entry);
                string name = match.Groups[1].Value;
                if (data.Contains(name)) continue;
                string all = File.ReadAllText(Path.Combine(folder, entry.file));
                Assert.That(all, Does.Contain("L.T(" + name + ")"), "const「" + name + "」を、L.T を通さずに出しています: " + entry);
            }
        }

        [Test]
        public void Scanner_TellsWrappedFromBare()
        {
            var entries = new List<CableTextCatalog.Entry>();
            CableTextCatalog.Scan(
                "class A {\n" +
                "  // 注釈の \"日本語\" は拾わない\n" +
                "  [Tooltip(\"属性の文\")] public float x;\n" +
                "  const string C = \"定数の文\";\n" +
                "  static readonly string[] N = { L.N(\"印の文\") };\n" +
                "  void M() {\n" +
                "    Show(L.T(\"包んだ文\"), L.F(\"{0} 本\", n), L.T(\"固定\", \"中間点\"));\n" +
                "    Show(\"裸の文\");\n" +
                "    Show($\"穴のある{n}裸の文\");\n" +
                "    Show(L.F(\"{0}\", ok ? \"引数の裸の文\" : \"\"));\n" +
                "    Show(L.T(\"長い文の前半\" +\n" +
                "             \"後半\"));\n" +
                "    Show($\"{(ok ? \"穴の中の裸の文\" : \"\")}\");\n" +
                "    Show(\"ascii only\", 'あ');\n" +
                "  }\n" +
                "}\n", "x.cs", entries);
            string[] got = entries.Select(e => e.place + ":" + e.text).ToArray();
            CollectionAssert.AreEqual(new[]
            {
                "Attribute:属性の文",
                "Constant:定数の文",
                "Wrapped:印の文",
                "Wrapped:包んだ文",
                "Wrapped:{0} 本",
                "Wrapped:固定",
                "Wrapped:中間点",
                "Bare:裸の文",
                "Bare:穴のある裸の文",
                "Bare:引数の裸の文",
                "Wrapped:長い文の前半",
                "Wrapped:後半",
                "Bare:穴の中の裸の文",
            }, got, string.Join("\n", got));
            Assert.AreEqual(8, entries.First(e => e.text == "裸の文").line);
        }

        [Test]
        public void TranslationTables_HaveNoStaleKeys()
        {
            // 訳の表（Editor/Text/<言語>.tsv）を足したら、コードに無い文が表に残っていないことを見る。まだ表は無い
            var keys = new HashSet<string>(CableTextCatalog.Collect().Where(e => e.place != CableTextCatalog.Place.Bare).Select(e => e.text));
            string folder = Path.Combine(CableTextCatalog.EditorFolder(), "Text");
            foreach (string file in Directory.GetFiles(folder, "*.tsv"))
            {
                foreach (string line in File.ReadAllLines(file))
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    string source = line.Split('\t')[0].Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\\\", "\\");
                    Assert.IsTrue(keys.Contains(source), Path.GetFileName(file) + " に、コードに無い文があります: " + source);
                }
            }
        }
    }
}
