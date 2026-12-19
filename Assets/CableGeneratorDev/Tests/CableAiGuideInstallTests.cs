using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace TokageWorks.Tests
{
    /// <summary>
    /// 「AI 用ガイド」を入れる・外す（CableAiGuide）。本当のプロジェクトには書かず、一時フォルダをプロジェクトのフォルダの代わりにして確かめる
    /// </summary>
    public class CableAiGuideInstallTests
    {
        private string root;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Application.temporaryCachePath, "CableAiGuideTest_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            CableAiGuide.SetRootForTests(root);
        }

        [TearDown]
        public void TearDown()
        {
            CableAiGuide.SetRootForTests(null);
            L.SetOverride(null);
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        private string FileOf(string folder) { return Path.Combine(root, CableAiGuide.FileIn(folder)); }

        [Test]
        public void Targets_AreTheFoldersTheAgentsRead()
        {
            Assert.AreEqual(".claude/skills", CableAiGuide.TARGETS[0].folder);
            Assert.AreEqual(".agents/skills", CableAiGuide.TARGETS[1].folder);
            Assert.AreEqual(".claude/skills/procedural-cable-generator/SKILL.md", CableAiGuide.FileIn(".claude/skills"));
        }

        [Test]
        public void Install_WritesAShortFileThatPointsToTheGuide()
        {
            Assert.IsFalse(CableAiGuide.IsInstalled(".claude/skills"));
            Assert.AreEqual(CableAiGuide.Result.Installed, CableAiGuide.Install(".claude/skills"));
            Assert.IsTrue(CableAiGuide.IsInstalled(".claude/skills"));
            Assert.IsFalse(CableAiGuide.IsInstalled(".agents/skills"), "選んだ所にだけ入る");

            string text = File.ReadAllText(FileOf(".claude/skills"));
            StringAssert.StartsWith("---\nname: procedural-cable-generator\ndescription: ", text);
            StringAssert.Contains(CableAiGuide.MARK, text);
            // 本文の場所は、プロジェクトのフォルダからの場所で書く（PC のフォルダの名前を入れない）
            string guide = CableAiGuide.GuidePath();
            StringAssert.EndsWith("/AI/SKILL.md", guide);
            Assert.IsFalse(Path.IsPathRooted(guide), guide);
            StringAssert.Contains("`" + guide + "`", text);
            Assert.Less(text.Split('\n').Length, 20, "場所を指すだけの短いファイル");

            // 先頭の説明は、ガイドの本文と同じ
            string full = Path.Combine(Path.GetDirectoryName(Application.dataPath), guide);
            string description = System.Array.Find(File.ReadAllLines(full), line => line.StartsWith("description:"));
            StringAssert.Contains("\n" + description + "\n", text);
        }

        [Test]
        public void Install_InEnglish_PointsToTheEnglishGuide()
        {
            L.SetOverride("en");
            Assert.AreEqual(CableAiGuide.Result.Installed, CableAiGuide.Install(".agents/skills"));
            string text = File.ReadAllText(FileOf(".agents/skills"));
            StringAssert.Contains("/AI/SKILL.en.md`", text);
            StringAssert.Contains("description: Make cable meshes", text);
            StringAssert.Contains("/AI/SKILL.en.md", CableAiGuide.Prompt());
        }

        [Test]
        public void Uninstall_RemovesOnlyWhatThisToolMade()
        {
            CableAiGuide.Install(".claude/skills");
            // 利用者のほかのスキルは残る
            string mine = Path.Combine(root, ".claude/skills/my-skill");
            Directory.CreateDirectory(mine);
            File.WriteAllText(Path.Combine(mine, "SKILL.md"), "mine");

            Assert.AreEqual(CableAiGuide.Result.Removed, CableAiGuide.Uninstall(".claude/skills"));
            Assert.IsFalse(Directory.Exists(Path.Combine(root, ".claude/skills/" + CableAiGuide.FOLDER)));
            Assert.IsTrue(File.Exists(Path.Combine(mine, "SKILL.md")));

            // 何も残らないときは、作ったフォルダも消える
            CableAiGuide.Install(".agents/skills");
            Assert.AreEqual(CableAiGuide.Result.Removed, CableAiGuide.Uninstall(".agents/skills"));
            Assert.IsFalse(Directory.Exists(Path.Combine(root, ".agents")));
        }

        [Test]
        public void FileThatIsNotOurs_IsNeitherOverwrittenNorDeleted()
        {
            string path = FileOf(".claude/skills");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "利用者が自分で書いたファイル");

            Assert.IsFalse(CableAiGuide.IsInstalled(".claude/skills"));
            Assert.AreEqual(CableAiGuide.Result.NotOurs, CableAiGuide.Install(".claude/skills"));
            Assert.AreEqual(CableAiGuide.Result.NotOurs, CableAiGuide.Uninstall(".claude/skills"));
            Assert.AreEqual("利用者が自分で書いたファイル", File.ReadAllText(path));
        }

        [Test]
        public void OtherFolder_IsRememberedAndStaysInsideTheProject()
        {
            string picked = Path.Combine(root, "tools", "skills");
            Directory.CreateDirectory(picked);
            Assert.AreEqual(CableAiGuide.Result.Installed, CableAiGuide.InstallOther(picked, out string folder));
            Assert.AreEqual("tools/skills", folder);
            CollectionAssert.AreEqual(new[] { "tools/skills" }, CableAiGuide.Others());
            CollectionAssert.AreEqual(new[] { "tools/skills" }, CableAiGuide.InstalledFolders());

            // 外すと一覧からも消える。自分で選んだフォルダそのものは、空になっても消さない
            Assert.AreEqual(CableAiGuide.Result.Removed, CableAiGuide.Uninstall("tools/skills"));
            CollectionAssert.IsEmpty(CableAiGuide.Others());
            Assert.IsTrue(Directory.Exists(picked));

            // プロジェクトの外には入れない
            string outside = Path.GetDirectoryName(root);
            Assert.AreEqual(CableAiGuide.Result.OutsideProject, CableAiGuide.InstallOther(outside, out folder));
            Assert.AreEqual(CableAiGuide.Result.OutsideProject, CableAiGuide.Install("../elsewhere"));
            Assert.IsFalse(Directory.Exists(Path.Combine(outside, CableAiGuide.FOLDER)));
        }

        [Test]
        public void Refresh_RewritesInstalledFilesForTheCurrentLanguage()
        {
            CableAiGuide.Install(".claude/skills");
            Assert.AreEqual(0, CableAiGuide.RefreshInstalled(), "同じなら書かない");
            L.SetOverride("en");
            Assert.AreEqual(1, CableAiGuide.RefreshInstalled());
            StringAssert.Contains("/AI/SKILL.en.md`", File.ReadAllText(FileOf(".claude/skills")));
        }

        [Test]
        public void Summary_SaysWhereItIsInstalled()
        {
            Assert.AreEqual("入れていない（入れる先を選ぶ）", CableEditSession.AiGuideSummary(CableAiGuide.InstalledFolders()));
            CableAiGuide.Install(".claude/skills");
            Assert.AreEqual("Claude Code に入れてある", CableEditSession.AiGuideSummary(CableAiGuide.InstalledFolders()));
            CableAiGuide.Install(".agents/skills");
            Assert.AreEqual("2 か所に入れてある", CableEditSession.AiGuideSummary(CableAiGuide.InstalledFolders()));
        }
    }
}
