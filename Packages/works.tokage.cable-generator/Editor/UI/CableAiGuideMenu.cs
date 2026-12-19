#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 「AI 用ガイド」の一覧（ウィンドウの最初の画面の行と、メインメニューの Tools > TokageWorks > AI Guide）。
    /// どちらも同じ操作（CableAiGuide）を呼ぶ。入っている所にはチェックが付き、クリックで入れる・外すが切り替わる
    /// </summary>
    internal static class CableAiGuideMenu
    {
        private const string MENU = "Tools/TokageWorks/AI Guide/";
        private const string MENU_CLAUDE = MENU + "Claude Code";
        private const string MENU_AGENTS = MENU + "Codex, Antigravity, Cursor";
        private const string MENU_OTHER = MENU + "Other Folder...";
        private const string MENU_COPY = MENU + "Copy Prompt for AI";

        /// <summary>
        /// エディターを開いたとき、もう入れてあるファイルを、いまのパッケージの場所に合わせ直す
        /// （パッケージの入れ方を変えると、本文の場所が変わる）。入れていなければ何もしない
        /// </summary>
        [InitializeOnLoadMethod]
        private static void RefreshOnLoad()
        {
            EditorApplication.delayCall += () => CableAiGuide.RefreshInstalled();
        }

        [MenuItem(MENU_CLAUDE, false, 140)]
        private static void MenuClaude() { Toggle(CableAiGuide.TARGETS[0].folder); }
        [MenuItem(MENU_CLAUDE, true)]
        private static bool MenuClaudeCheck() { Menu.SetChecked(MENU_CLAUDE, CableAiGuide.IsInstalled(CableAiGuide.TARGETS[0].folder)); return true; }

        [MenuItem(MENU_AGENTS, false, 141)]
        private static void MenuAgents() { Toggle(CableAiGuide.TARGETS[1].folder); }
        [MenuItem(MENU_AGENTS, true)]
        private static bool MenuAgentsCheck() { Menu.SetChecked(MENU_AGENTS, CableAiGuide.IsInstalled(CableAiGuide.TARGETS[1].folder)); return true; }

        [MenuItem(MENU_OTHER, false, 142)]
        private static void MenuOther() { PickOther(); }

        [MenuItem(MENU_COPY, false, 160)]
        private static void MenuCopy() { CopyPrompt(); }

        /// <summary>ウィンドウの行のボタンから出す一覧</summary>
        internal static void DropDown(Rect button, Action changed)
        {
            var menu = new GenericMenu();
            menu.AddDisabledItem(new GUIContent(L.T("このプロジェクトに入れる先（クリックで入れる・外す）")));
            foreach (CableAiGuide.Target target in CableAiGuide.TARGETS)
            {
                string folder = target.folder;
                menu.AddItem(new GUIContent(L.T(target.label)), CableAiGuide.IsInstalled(folder), () => { Toggle(folder); changed?.Invoke(); });
            }
            foreach (string other in CableAiGuide.Others())
            {
                string folder = other;
                // メニューでは「/」が下の階層になるので、全角にして出す
                menu.AddItem(new GUIContent(folder.Replace("/", "\uFF0F")), true, () => { Toggle(folder); changed?.Invoke(); });
            }
            menu.AddItem(new GUIContent(L.T("そのほかの場所…")), false, () => { PickOther(); changed?.Invoke(); });
            menu.AddSeparator("");
            menu.AddItem(new GUIContent(L.T("AI に渡す文をコピー")), false, CopyPrompt);
            menu.DropDown(button);
        }

        /// <summary>入っていれば外し、入っていなければ、書く場所を見せてから入れる</summary>
        internal static void Toggle(string folder)
        {
            if (CableAiGuide.IsInstalled(folder))
            {
                Report(CableAiGuide.Uninstall(folder), folder);
                return;
            }
            if (!EditorUtility.DisplayDialog(L.T("AI 用ガイドを入れる"),
                L.F("このプロジェクトに、次のファイルを作ります。\n\n{0}\n\n中身は、AI 向けのガイドの場所を書いた短いファイルです（本文はパッケージの中にあり、更新しても古くなりません）。\n外すときは、同じ一覧でもう一度クリックします。", CableAiGuide.FileIn(folder)),
                L.T("入れる"), L.T("やめる"))) return;
            Report(CableAiGuide.Install(folder), folder);
        }

        private static void PickOther()
        {
            string picked = EditorUtility.OpenFolderPanel(L.T("AI がスキルを読むフォルダを選ぶ（プロジェクトの中）"), CableAiGuide.ProjectRoot, "");
            if (string.IsNullOrEmpty(picked)) return;
            string folder = CableAiGuide.Relative(picked);
            if (folder == null)
            {
                Report(CableAiGuide.Result.OutsideProject, picked);
                return;
            }
            if (CableAiGuide.IsInstalled(folder)) { Report(CableAiGuide.Result.Installed, folder); return; }
            if (!EditorUtility.DisplayDialog(L.T("AI 用ガイドを入れる"),
                L.F("このプロジェクトに、次のファイルを作ります。\n\n{0}\n\n中身は、AI 向けのガイドの場所を書いた短いファイルです（本文はパッケージの中にあり、更新しても古くなりません）。\n外すときは、同じ一覧でもう一度クリックします。", CableAiGuide.FileIn(folder)),
                L.T("入れる"), L.T("やめる"))) return;
            Report(CableAiGuide.InstallOther(picked, out folder), folder);
        }

        private static void CopyPrompt()
        {
            string prompt = CableAiGuide.Prompt();
            if (prompt == null) { Report(CableAiGuide.Result.NoGuide, null); return; }
            EditorGUIUtility.systemCopyBuffer = prompt;
            Debug.Log(L.F("AI に渡す文をコピーしました：{0}", prompt));
        }

        /// <summary>結果を知らせる。うまくいったときはログ、できなかったときは理由をダイアログで出す</summary>
        private static void Report(CableAiGuide.Result result, string folder)
        {
            switch (result)
            {
                case CableAiGuide.Result.Installed:
                    Debug.Log(L.F("AI 用ガイドを入れました：{0}", CableAiGuide.FileIn(folder)));
                    break;
                case CableAiGuide.Result.Removed:
                    Debug.Log(L.F("AI 用ガイドを外しました：{0}", CableAiGuide.FileIn(folder)));
                    break;
                case CableAiGuide.Result.NotOurs:
                    EditorUtility.DisplayDialog(L.T("AI 用ガイド"), L.F("{0} は、このツールが作ったファイルではないので、そのままにしました。", CableAiGuide.FileIn(folder)), L.T("OK"));
                    break;
                case CableAiGuide.Result.OutsideProject:
                    EditorUtility.DisplayDialog(L.T("AI 用ガイド"), L.T("プロジェクトのフォルダの中を選んでください（ほかのプロジェクトや PC 全体には入れません）。"), L.T("OK"));
                    break;
                case CableAiGuide.Result.NoGuide:
                    EditorUtility.DisplayDialog(L.T("AI 用ガイド"), L.T("パッケージの中に AI 向けのガイド（AI/SKILL.md）が見つかりません。"), L.T("OK"));
                    break;
                default:
                    EditorUtility.DisplayDialog(L.T("AI 用ガイド"), L.T("できませんでした。理由は Console に出ています。"), L.T("OK"));
                    break;
            }
        }
    }
}
#endif
