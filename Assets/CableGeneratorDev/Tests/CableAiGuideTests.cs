#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// AI 向けのガイド（パッケージの AI/SKILL.md）が、実装と食い違っていないこと。
    /// 例のコードは、CableAiGuideExamples.cs に写してコンパイルさせる（写しが古ければ失敗する。CABLE_GOLDEN_RECORD=1 で写し直す）。
    /// </summary>
    public class CableAiGuideTests
    {
        private const string GUIDE = "Packages/works.tokage.cable-generator/AI/SKILL.md";
        private const string EXAMPLES_FILE = "CableAiGuideExamples.cs";

        private static string Guide()
        {
            Assert.IsTrue(File.Exists(GUIDE), GUIDE);
            return File.ReadAllText(GUIDE, Encoding.UTF8).Replace("\r\n", "\n");
        }

        private static List<string> CodeBlocks(string guide)
        {
            var blocks = new List<string>();
            foreach (Match m in Regex.Matches(guide, "```csharp\n(.*?)\n```", RegexOptions.Singleline)) blocks.Add(m.Groups[1].Value);
            return blocks;
        }

        /// <summary>ガイドの例をつないで、1 つのクラスにする。1 つ目がクラス全体、2 つ目からはそのクラスに足すメソッド</summary>
        private static string BuildExamples(string guide)
        {
            List<string> blocks = CodeBlocks(guide);
            Assert.GreaterOrEqual(blocks.Count, 3);
            string first = blocks[0].TrimEnd();
            Assert.IsTrue(first.EndsWith("\n}"), "1 つ目の例は、クラスを閉じる } で終わる");
            var sb = new StringBuilder();
            sb.Append("#if UNITY_EDITOR\n");
            sb.Append("// AI/SKILL.md の例を写したもの（CableAiGuideTests が作る。手で直さない）\n");
            sb.Append(first.Substring(0, first.Length - 2));
            for (int i = 1; i < blocks.Count; i++) sb.Append("\n").Append(blocks[i].TrimEnd()).Append("\n");
            sb.Append("}\n#endif\n");
            string text = sb.ToString();
            // 開発用のプロジェクトのメニューに、例の項目を出さない
            text = Regex.Replace(text, "[ \t]*\\[MenuItem\\([^\n]*\\)\\]\n", string.Empty);
            return text.Replace("public static class WireBooth", "internal static class CableAiGuideExamples");
        }

        [Test]
        public void Examples_AreCompiledAsWritten()
        {
            string expected = BuildExamples(Guide());
            string path = CableGolden.TestsFolder + "/" + EXAMPLES_FILE;
            if (CableGolden.Recording)
            {
                File.WriteAllText(path, expected, new UTF8Encoding(false));
                return;
            }
            Assert.IsTrue(File.Exists(path), path);
            Assert.AreEqual(expected, File.ReadAllText(path, Encoding.UTF8).Replace("\r\n", "\n"),
                "ガイドの例と、コンパイルしている写しが違う（CABLE_GOLDEN_RECORD=1 で写し直す）");
        }

        private static string Section(string guide, string heading)
        {
            int at = guide.IndexOf("\n" + heading + "\n", StringComparison.Ordinal);
            Assert.GreaterOrEqual(at, 0, heading);
            int next = guide.IndexOf("\n#", at + heading.Length + 2, StringComparison.Ordinal);
            return next < 0 ? guide.Substring(at) : guide.Substring(at, next - at);
        }

        private static HashSet<string> Ticked(string text)
        {
            var set = new HashSet<string>();
            foreach (Match m in Regex.Matches(text, "`([^`\n]+)`")) set.Add(m.Groups[1].Value);
            return set;
        }

        [Test]
        public void Presets_AreAllListed_AndAllExist()
        {
            string guide = Guide();
            HashSet<string> listed = Ticked(Section(guide, "### プリセット"));
            var ids = new HashSet<string>();
            foreach (CablePresets.Preset p in CablePresets.ALL) ids.Add(p.id);
            CollectionAssert.AreEquivalent(ids, listed, "プリセットの表");
            foreach (Match m in Regex.Matches(guide, "preset = \"([^\"]+)\""))
            {
                CablePresets.Preset found = CablePresets.Find(m.Groups[1].Value);
                Assert.IsNotNull(found, m.Groups[1].Value);
                Assert.AreEqual(m.Groups[1].Value, found.id);
            }
        }

        [Test]
        public void Connectors_AndPortTags_AreAllListed()
        {
            string guide = Guide();
            HashSet<string> listed = Ticked(Section(guide, "### 端子"));
            var names = new HashSet<string>();
            var tags = new HashSet<string>();
            foreach (CableConnectorType type in Enum.GetValues(typeof(CableConnectorType)))
            {
                if (type == CableConnectorType.Custom) continue;
                names.Add(type.ToString());
                string tag = CablePort.TagIdOf(type);
                if (tag != null) tags.Add(tag);
            }
            CollectionAssert.AreEquivalent(names, listed, "端子の一覧");
            HashSet<string> written = Ticked(Section(guide, "## つなぐ先と階層パス"));
            foreach (string tag in tags) Assert.IsTrue(written.Contains(tag), "合う端子の名前: " + tag);
        }

        [Test]
        public void Fields_InTheTable_Exist()
        {
            string table = Section(Guide(), "## CableConnection の項目");
            int count = 0;
            foreach (Match row in Regex.Matches(table, "\n\\| (`[^|]+) \\|([^\n]*)"))
            {
                foreach (string name in Ticked(row.Groups[1].Value))
                {
                    Assert.IsNotNull(typeof(CableConnection).GetField(name), "CableConnection." + name);
                    count++;
                }
            }
            Assert.GreaterOrEqual(count, 20);
            foreach (string name in new[] { "axisStart", "axisEnd", "rodRadius", "turns", "jitter" })
            {
                Assert.IsNotNull(typeof(CableWrapSpec).GetField(name), "CableWrapSpec." + name);
                StringAssert.Contains("`" + name + "`", table);
            }
        }
    }
}
#endif
