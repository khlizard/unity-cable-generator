#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// AI のエージェントが読む場所（プロジェクトの中のスキルのフォルダ）に、AI 向けのガイドを指す短いファイルを入れる・外す。
    /// 入れるのは場所を指すファイルだけで、本文はパッケージの AI/SKILL.md を読ませる（パッケージを更新しても古くならない）。
    /// 外すのは、このツールが作った印のあるファイルだけ
    /// </summary>
    internal static class CableAiGuide
    {
        /// <summary>スキルのフォルダの名前（ガイドの先頭の name と同じ）</summary>
        internal const string FOLDER = "procedural-cable-generator";
        internal const string FILE = "SKILL.md";
        /// <summary>このツールが作ったファイルの印。外すときは、これのあるファイルだけを消す</summary>
        internal const string MARK = "<!-- installed-by: works.tokage.cable-generator -->";

        internal enum Result { Installed, Removed, NotOurs, OutsideProject, NoGuide, Failed }

        /// <summary>入れる先。folder はプロジェクトのフォルダからの場所</summary>
        internal sealed class Target
        {
            public string id;
            public string label;
            public string folder;
        }

        // どの道具がどこを読むか（2026-12 に各社の文書で確かめた）：
        // Claude Code は .claude/skills、Codex・Antigravity・Cursor は .agents/skills
        internal static readonly Target[] TARGETS =
        {
            new Target { id = "claude", label = "Claude Code", folder = ".claude/skills" },
            new Target { id = "agents", label = L.N("Codex・Antigravity・Cursor"), folder = ".agents/skills" },
        };

        // 「そのほかの場所」で選んだフォルダを、プロジェクトごとに覚える（UserSettings。ファイルは増えない）
        private const string OTHERS_KEY = "TokageWorks.CableGenerator.AiGuideFolders";

        /// <summary>テストのときだけ、プロジェクトのフォルダの代わりに使う場所</summary>
        internal static string rootForTests;
        private static List<string> othersForTests;

        internal static string ProjectRoot
        {
            get
            {
                string root = rootForTests ?? Path.GetDirectoryName(Application.dataPath);
                return Path.GetFullPath(root).Replace('\\', '/').TrimEnd('/');
            }
        }

        internal static void SetRootForTests(string root)
        {
            rootForTests = root;
            othersForTests = root != null ? new List<string>() : null;
        }

        /// <summary>入れる先のファイルの場所（プロジェクトのフォルダからの場所）</summary>
        internal static string FileIn(string folder)
        {
            return folder.Replace('\\', '/').Trim('/') + "/" + FOLDER + "/" + FILE;
        }

        private static string Full(string relative) { return ProjectRoot + "/" + relative; }

        /// <summary>そこに、このツールが入れたファイルがあるか</summary>
        internal static bool IsInstalled(string folder)
        {
            string path = Full(FileIn(folder));
            try { return File.Exists(path) && File.ReadAllText(path).Contains(MARK); }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// ガイドの本文の場所。プロジェクトの中にあれば、プロジェクトのフォルダからの場所。
        /// パッケージがプロジェクトの外にあるとき（PC 全体のキャッシュなど）は、そのままの場所。見つからなければ null
        /// </summary>
        internal static string GuidePath()
        {
            string name = L.Current == L.JAPANESE ? "SKILL.md" : "SKILL.en.md";
            string asset = CablePaths.Root + "/AI/" + name;
            string full;
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(asset);
            if (package != null && !string.IsNullOrEmpty(package.resolvedPath))
                full = package.resolvedPath + asset.Substring(package.assetPath.Length);
            else
                full = Path.GetFullPath(asset);
            full = full.Replace('\\', '/');
            if (!File.Exists(full)) return null;
            // 実際の場所は、テストで root を替えていても、本当のプロジェクトのフォルダから数える
            string project = Path.GetFullPath(Path.GetDirectoryName(Application.dataPath)).Replace('\\', '/').TrimEnd('/') + "/";
            return full.StartsWith(project, StringComparison.OrdinalIgnoreCase) ? full.Substring(project.Length) : full;
        }

        /// <summary>AI にそのまま渡せる 1 文（どの道具でも使える）。ガイドが見つからなければ null</summary>
        internal static string Prompt()
        {
            string guide = GuidePath();
            if (guide == null) return null;
            return L.F("このプロジェクトには、ケーブルのメッシュを作る Unity のエディター拡張「Procedural Cable Generator」が入っています。スクリプトから使う方法は {0} に書いてあります。先に全部読んでから、作業してください。", guide);
        }

        /// <summary>入れるファイルの中身。先頭の name と description は、ガイドの本文と同じにする</summary>
        internal static string StubText()
        {
            string guide = GuidePath();
            if (guide == null) return null;
            string description = null;
            string full = Path.IsPathRooted(guide) ? guide : Path.GetFullPath(Path.GetDirectoryName(Application.dataPath)) + "/" + guide;
            foreach (string line in File.ReadAllLines(full))
            {
                if (line.StartsWith("description:")) { description = line; break; }
            }
            if (description == null) return null;
            var text = new System.Text.StringBuilder();
            text.Append("---\n");
            text.Append("name: ").Append(FOLDER).Append("\n");
            text.Append(description).Append("\n");
            text.Append("---\n\n");
            text.Append(MARK).Append("\n\n");
            text.Append("# Procedural Cable Generator\n\n");
            text.Append(L.T("このファイルは、Cable Generator のウィンドウの「AI 用ガイド」が作りました。同じ所から外せます。")).Append("\n\n");
            text.Append(L.T("ここには場所だけを書いてあります。使い方の本文は次のファイルです。作業の前に、全部読んでください。")).Append("\n\n");
            text.Append("`").Append(guide).Append("`\n\n");
            text.Append(L.T("見つからないときは、Unity のパッケージ works.tokage.cable-generator のフォルダ（Packages か Library/PackageCache の中）の AI/SKILL.md を探してください。")).Append("\n");
            return text.ToString();
        }

        /// <summary>入れる。同じ名前のファイルがもうあって、このツールのものでなければ、上書きしない（NotOurs）</summary>
        internal static Result Install(string folder)
        {
            if (!InsideProject(folder)) return Result.OutsideProject;
            string text = StubText();
            if (text == null) return Result.NoGuide;
            string path = Full(FileIn(folder));
            try
            {
                if (File.Exists(path) && !File.ReadAllText(path).Contains(MARK)) return Result.NotOurs;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, text, new System.Text.UTF8Encoding(false));
                return Result.Installed;
            }
            catch (Exception e)
            {
                Debug.LogWarning(L.F("AI 用ガイドを入れられませんでした: {0}", e.Message));
                return Result.Failed;
            }
        }

        /// <summary>外す。印のあるファイルだけを消し、空になったフォルダも消す（入れる先のフォルダまで）</summary>
        internal static Result Uninstall(string folder)
        {
            if (!InsideProject(folder)) return Result.OutsideProject;
            string path = Full(FileIn(folder));
            try
            {
                if (!File.Exists(path)) { ForgetOther(folder); return Result.Removed; }
                if (!File.ReadAllText(path).Contains(MARK)) return Result.NotOurs;
                File.Delete(path);
                // 空になった所だけを、下から順に消す（.claude のような、ほかの物も入るフォルダは、空のときだけ）
                string directory = Path.GetDirectoryName(path).Replace('\\', '/');
                // 自分で選んだ場所（そのほかの場所）は、前からあったフォルダなので、スキルのフォルダだけを消す
                int levels = IsFixedTarget(folder) ? int.MaxValue : 1;
                while (levels-- > 0 && directory.Length > ProjectRoot.Length && Directory.Exists(directory)
                    && Directory.GetFileSystemEntries(directory).Length == 0)
                {
                    Directory.Delete(directory);
                    directory = Path.GetDirectoryName(directory).Replace('\\', '/');
                }
                ForgetOther(folder);
                return Result.Removed;
            }
            catch (Exception e)
            {
                Debug.LogWarning(L.F("AI 用ガイドを外せませんでした: {0}", e.Message));
                return Result.Failed;
            }
        }

        /// <summary>もう入れてある所の中身を、いまのガイドの場所と言語に合わせ直す（パッケージの場所が変わったとき用）。直した数</summary>
        internal static int RefreshInstalled()
        {
            string text = StubText();
            if (text == null) return 0;
            int count = 0;
            foreach (string folder in InstalledFolders())
            {
                string path = Full(FileIn(folder));
                try
                {
                    if (File.ReadAllText(path) == text) continue;
                    File.WriteAllText(path, text, new System.Text.UTF8Encoding(false));
                    count++;
                }
                catch (Exception) { }
            }
            return count;
        }

        /// <summary>いま入っている所（決まった 2 つと、そのほかの場所）</summary>
        internal static List<string> InstalledFolders()
        {
            var list = new List<string>();
            foreach (Target target in TARGETS) if (IsInstalled(target.folder)) list.Add(target.folder);
            foreach (string other in Others()) if (IsInstalled(other) && !list.Contains(other)) list.Add(other);
            return list;
        }

        /// <summary>「そのほかの場所」で選んで、いまも入っている所</summary>
        internal static List<string> Others()
        {
            var list = new List<string>();
            foreach (string folder in ReadOthers())
            {
                if (IsFixedTarget(folder) || !IsInstalled(folder) || list.Contains(folder)) continue;
                list.Add(folder);
            }
            return list;
        }

        /// <summary>
        /// 選んだフォルダ（絶対の場所でも、プロジェクトからの場所でもよい）に入れて、覚える。
        /// プロジェクトの外は OutsideProject（ほかのプロジェクトや PC 全体には書かない）
        /// </summary>
        internal static Result InstallOther(string pickedFolder, out string folder)
        {
            folder = Relative(pickedFolder);
            if (folder == null) return Result.OutsideProject;
            Result result = Install(folder);
            if (result == Result.Installed && !IsFixedTarget(folder))
            {
                List<string> all = ReadOthers();
                if (!all.Contains(folder)) all.Add(folder);
                WriteOthers(all);
            }
            return result;
        }

        /// <summary>プロジェクトのフォルダからの場所にする。プロジェクトの外や、プロジェクトのフォルダそのものなら null ではなく "" を返さないよう、外だけ null</summary>
        internal static string Relative(string pickedFolder)
        {
            if (string.IsNullOrEmpty(pickedFolder)) return null;
            string full = Path.IsPathRooted(pickedFolder) ? pickedFolder : ProjectRoot + "/" + pickedFolder;
            full = Path.GetFullPath(full).Replace('\\', '/').TrimEnd('/');
            if (!full.StartsWith(ProjectRoot + "/", StringComparison.OrdinalIgnoreCase)) return null;
            return full.Substring(ProjectRoot.Length + 1);
        }

        private static bool InsideProject(string folder)
        {
            return !string.IsNullOrEmpty(folder) && !Path.IsPathRooted(folder) && Relative(folder) != null;
        }

        private static bool IsFixedTarget(string folder)
        {
            foreach (Target target in TARGETS) if (string.Equals(target.folder, folder, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static void ForgetOther(string folder)
        {
            List<string> all = ReadOthers();
            if (all.Remove(folder)) WriteOthers(all);
        }

        private static List<string> ReadOthers()
        {
            if (othersForTests != null) return new List<string>(othersForTests);
            var list = new List<string>();
            string value = EditorUserSettings.GetConfigValue(OTHERS_KEY);
            if (string.IsNullOrEmpty(value)) return list;
            foreach (string line in value.Split('\n')) if (line.Trim().Length > 0) list.Add(line.Trim());
            return list;
        }

        private static void WriteOthers(List<string> folders)
        {
            if (othersForTests != null) { othersForTests = new List<string>(folders); return; }
            EditorUserSettings.SetConfigValue(OTHERS_KEY, string.Join("\n", folders.ToArray()));
        }
    }
}
#endif
