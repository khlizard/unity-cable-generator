#if UNITY_EDITOR
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 紹介動画の演出。カットごとに、本物のマウスカーソルを動かしてケーブル生成ツールを操作する。
    /// 録画は tools/record-demo.ps1 が行い、このクラスとは Temp フォルダの合図のファイルでやり取りする。
    ///
    /// 仕組み：カーソルを動かす処理は別のスレッドで進める（メニューやダイアログが開いている間、Unity の本体は止まるため）。
    /// Unity の API を呼ぶ所だけ、本体のスレッドに頼む。
    /// 止め方：Esc を押すか、マウスを動かす。
    /// </summary>
    [InitializeOnLoad]
    public static class DemoDirector
    {
        public const int CUT_COUNT = 12;

        // 録画する範囲（主画面の左上から）。tools/record-demo.ps1 と同じ値にする
        private const int FRAME_X = 0;
        private const int FRAME_Y = 0;
        private const int FRAME_WIDTH = 1920;
        private const int FRAME_HEIGHT = 1080;
        // Windows の窓は、見えない枠のぶんだけ外へ広げておくと、見える部分が範囲にぴったり合う
        private const int WINDOW_BORDER = 7;

        // ケーブル生成ウィンドウを置く場所（録画する範囲の中、右寄り）
        private static readonly Rect TOOL_WINDOW = new Rect(1456f, 120f, 440f, 900f);

        // 合図のファイル（プロジェクトの Temp フォルダ）
        private const string FILE_ALIVE = "Temp/demo-alive.txt";
        private const string FILE_CUT = "Temp/demo-cut.txt";
        private const string FILE_READY = "Temp/demo-ready.txt";
        private const string FILE_GO = "Temp/demo-go.txt";
        private const string FILE_DONE = "Temp/demo-done.txt";

        // ---------- 視点 ----------

        private struct View
        {
            public Vector3 pivot;
            public Vector3 euler;
            public float size;
            public View(float px, float py, float pz, float pitch, float yaw, float size)
            {
                pivot = new Vector3(px, py, pz);
                euler = new Vector3(pitch, yaw, 0f);
                this.size = size;
            }
        }

        // 机の背面側から見る。ツールのウィンドウが右に重なるので、机を左へ寄せて映す
        private static readonly View VIEW_MAIN = new View(-0.20f, 0.68f, 0.15f, 24f, 198f, 0.74f);
        // 床の電源タップまで入る広さ
        private static readonly View VIEW_POWER = new View(-0.22f, 0.40f, 0.45f, 27f, 200f, 0.98f);
        private static readonly View VIEW_WIDE_START = new View(-0.05f, 0.60f, 0.10f, 16f, 160f, 1.75f);
        private static readonly View VIEW_WIDE_END = new View(-0.05f, 0.55f, 0.20f, 22f, 188f, 1.35f);
        private static readonly View VIEW_CLOSE_START = new View(-0.36f, 0.78f, 0.22f, 14f, 212f, 0.26f);
        private static readonly View VIEW_CLOSE_END = new View(-0.30f, 0.76f, 0.24f, 20f, 196f, 0.34f);
        // スピーカーと床まで入る広さ（カット 11）
        private static readonly View VIEW_MANY = new View(0.10f, 0.36f, 0.45f, 27f, 196f, 1.22f);
        private static readonly View VIEW_MANY_END = new View(0.12f, 0.34f, 0.50f, 30f, 184f, 1.12f);
        private static readonly View VIEW_FINAL = new View(0.05f, 0.45f, 0.35f, 24f, 192f, 1.00f);
        // 照明スタンドの全体と、床の電源タップ（カット 12）
        private static readonly View VIEW_STAND = new View(1.00f, 0.85f, 0.60f, 18f, 200f, 1.15f);
        // 支柱から脚へ移る所に寄る
        private static readonly View VIEW_STAND_CLOSE = new View(1.50f, 0.50f, 0.62f, 16f, 208f, 0.50f);
        private static readonly View VIEW_STAND_END = new View(1.20f, 0.85f, 0.60f, 14f, 196f, 1.05f);

        // ---------- クリックする場所（ワールド座標） ----------

        private static readonly Vector3 POINT_PLAYER_OUT = new Vector3(0.46f, 0.805f, 0.13f);
        private static readonly Vector3 POINT_MIXER_IN = new Vector3(-0.44f, 0.795f, 0.13f);
        private static readonly Vector3 POINT_MIXER_POWER = new Vector3(-0.26f, 0.785f, 0.13f);
        private static readonly Vector3 POINT_STRIP = new Vector3(0.34f, 0.04f, 0.95f);

        private const string TYPE_RCA = "RCA ケーブル";
        private const string TYPE_POWER = "機材の電源ケーブル";

        // ---------- 状態 ----------

        private static readonly ConcurrentQueue<Action> mainQueue = new ConcurrentQueue<Action>();
        private static readonly List<Action<SceneView>> sceneJobs = new List<Action<SceneView>>();
        private static Thread worker;
        private static volatile bool running;
        private static volatile bool fast;
        // 間とカーソルの速さに掛ける倍率（小さいほど速い）
        private static volatile float tempo = 1f;
        private static volatile bool cursorKnown;
        private static int cursorX;
        private static int cursorY;
        private static IntPtr mainWindow;
        private static float pixelsPerPoint = 1f;

        private class AbortException : Exception
        {
            public AbortException(string message) : base(message) { }
        }

        static DemoDirector()
        {
            EditorApplication.update += Poll;
            SceneView.duringSceneGui += OnSceneGui;
        }

        // ---------- 入口 ----------

        [MenuItem("Tools/TokageWorks/Demo/カットを試す/1 全景")] private static void Menu1() { Begin(1, false); }
        [MenuItem("Tools/TokageWorks/Demo/カットを試す/2 メニューから開く")] private static void Menu2() { Begin(2, false); }
        [MenuItem("Tools/TokageWorks/Demo/カットを試す/3 種類を選ぶ")] private static void Menu3() { Begin(3, false); }
        [MenuItem("Tools/TokageWorks/Demo/カットを試す/4 両端をクリック")] private static void Menu4() { Begin(4, false); }
        [MenuItem("Tools/TokageWorks/Demo/カットを試す/5 置き方")] private static void Menu5() { Begin(5, false); }
        [MenuItem("Tools/TokageWorks/Demo/カットを試す/6 なじませる")] private static void Menu6() { Begin(6, false); }
        [MenuItem("Tools/TokageWorks/Demo/カットを試す/7 保存")] private static void Menu7() { Begin(7, false); }
        [MenuItem("Tools/TokageWorks/Demo/カットを試す/8 電源ケーブル")] private static void Menu8() { Begin(8, false); }
        [MenuItem("Tools/TokageWorks/Demo/カットを試す/9 機材を動かして合わせ直す")] private static void Menu9() { Begin(9, false); }
        [MenuItem("Tools/TokageWorks/Demo/カットを試す/10 仕上がり")] private static void Menu10() { Begin(10, false); }
        [MenuItem("Tools/TokageWorks/Demo/カットを試す/11 次々に作る")] private static void Menu11() { Begin(11, false); }
        [MenuItem("Tools/TokageWorks/Demo/カットを試す/12 棒に巻きつける")] private static void Menu12() { Begin(12, false); }

        private static double nextPoll;

        private static void Poll()
        {
            Action job;
            while (mainQueue.TryDequeue(out job)) job();

            if (EditorApplication.timeSinceStartup < nextPoll) return;
            nextPoll = EditorApplication.timeSinceStartup + 0.25;
            try
            {
                if (!Directory.Exists("Temp")) return;
                // 録画スクリプトが、Unity の準備ができたかを知るための印
                File.WriteAllText(FILE_ALIVE, System.Diagnostics.Process.GetCurrentProcess().Id.ToString());
                if (running || !File.Exists(FILE_CUT)) return;
                // スクリプトを直したあとなら、先にコンパイルを済ませる（操作の途中で始まると、演出が止まるため）。
                // 合図のファイルは残しておき、コンパイルが終わってから読み直す
                AssetDatabase.Refresh();
                if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                string text = File.ReadAllText(FILE_CUT).Trim();
                File.Delete(FILE_CUT);
                int cut;
                if (text == "build")
                {
                    File.Delete(FILE_DONE);
                    DemoSceneBuilder.Build();
                    File.WriteAllText(FILE_DONE, "ok");
                }
                else if (int.TryParse(text, out cut)) Begin(cut, true);
                else File.WriteAllText(FILE_DONE, "error: カットの番号が読めません: " + text);
            }
            catch (IOException)
            {
                // 録画スクリプトが書いている途中。次の回で読む
            }
        }

        private static void Begin(int cut, bool recorded)
        {
            if (running)
            {
                Debug.LogWarning("デモは実行中です。");
                return;
            }
            if (cut < 1 || cut > CUT_COUNT)
            {
                if (recorded) File.WriteAllText(FILE_DONE, "error: カットは 1〜" + CUT_COUNT + " です: " + cut);
                return;
            }
            running = true;
            mainWindow = FindMainWindow();
            pixelsPerPoint = EditorGUIUtility.pixelsPerPoint;
            File.Delete(FILE_READY);
            File.Delete(FILE_GO);
            File.Delete(FILE_DONE);
            worker = new Thread(() => Run(cut, recorded)) { IsBackground = true, Name = "CableDemo" };
            worker.Start();
        }

        private static void Run(int cut, bool recorded)
        {
            string result = "ok";
            try
            {
                cursorKnown = false;
                tempo = 1f;
                // 手を離してもらうための猶予（メニューから試すときだけ。録画のときは、録画スクリプトが待つ）
                if (!recorded) Wait(3f);
                Main(PrepareEditor);
                Activate();
                Sleep(600);
                Main(PrepareView);
                Sleep(300);

                fast = true;
                Prepare(cut);
                fast = false;

                if (recorded)
                {
                    File.WriteAllText(FILE_READY, cut.ToString());
                    WaitForFile(FILE_GO, 30f);
                }
                Wait(0.8f);
                Perform(cut);
                Wait(1.2f);
            }
            catch (AbortException e)
            {
                result = "aborted: " + e.Message;
            }
            catch (Exception e)
            {
                result = "error: " + e.Message;
                Debug.LogException(e);
            }
            finally
            {
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                fast = false;
                running = false;
                mainQueue.Enqueue(() => CableGuiProbe.Enabled = false);
                try { File.WriteAllText(FILE_DONE, result); } catch (IOException) { }
                string message = "デモ カット " + cut + ": " + result;
                mainQueue.Enqueue(() => Debug.Log(message));
            }
        }

        // ---------- カット ----------

        /// <summary>そのカットが始まる時点の状態を、早回しで作る（録画はまだ始まっていない）</summary>
        private static void Prepare(int cut)
        {
            switch (cut)
            {
                case 1:
                    Main(() => SetView(VIEW_WIDE_START));
                    Park(520, 940);
                    break;
                case 2:
                    // 一度開いて場所を覚えさせてから閉じる（メニューから開いたとき、同じ場所に出るように）
                    OpenWindow();
                    Main(() =>
                    {
                        CableGeneratorWindow window = FindWindow();
                        if (window != null) window.Close();
                    });
                    Sleep(300);
                    Park(760, 560);
                    break;
                case 3:
                    OpenWindow();
                    ClickButton("new");
                    Park(1300, 520);
                    break;
                case 4:
                    OpenWindow();
                    ClickButton("new");
                    PickType(TYPE_RCA);
                    Park(1300, 520);
                    break;
                case 5:
                    PrepareRcaCable();
                    Park(1300, 620);
                    break;
                case 6:
                    PrepareRcaCable();
                    ClickButton("style:casual");
                    Park(1300, 700);
                    break;
                case 7:
                    PrepareRcaCable();
                    ClickButton("style:casual");
                    Simulate();
                    Park(1300, 760);
                    break;
                case 8:
                    Main(() => SetView(VIEW_POWER));
                    Main(() => BuildCables(true, false));
                    OpenWindow();
                    Park(1300, 400);
                    break;
                case 9:
                    Main(() => SetView(VIEW_POWER));
                    Main(() => BuildCables(true, true));
                    OpenWindow();
                    Park(900, 760);
                    break;
                case 10:
                    Main(() => BuildCables(true, true));
                    Main(() => SetView(VIEW_CLOSE_START));
                    Park(520, 940);
                    break;
                case 11:
                    Main(() => SetView(VIEW_MANY));
                    OpenWindow();
                    Park(1300, 300);
                    break;
                case 12:
                    Main(() =>
                    {
                        ShowStand();
                        SetView(VIEW_STAND);
                    });
                    OpenWindow();
                    Park(1300, 300);
                    break;
            }
            Sleep(400);
        }

        private static void PrepareRcaCable()
        {
            OpenWindow();
            ClickButton("new");
            PickType(TYPE_RCA);
            ClickScene(POINT_PLAYER_OUT);
            ClickScene(POINT_MIXER_IN);
        }

        /// <summary>カットの本番（録画中）</summary>
        private static void Perform(int cut)
        {
            switch (cut)
            {
                case 1:
                    // 全景。ケーブルはまだ無い
                    AnimateView(VIEW_WIDE_START, VIEW_WIDE_END, 4.5f);
                    break;
                case 2:
                    // メニューから開いて、「＋ 新しいケーブルを作る」を押す
                    OpenFromMenu();
                    Wait(1.0f);
                    ClickButton("new");
                    Wait(1.2f);
                    break;
                case 3:
                    // 種類を選ぶ
                    PickType(TYPE_RCA);
                    Wait(1.5f);
                    break;
                case 4:
                    // 機材の背面を 2 回クリックする
                    ClickScene(POINT_PLAYER_OUT);
                    Wait(0.7f);
                    ClickScene(POINT_MIXER_IN);
                    Wait(2.0f);
                    break;
                case 5:
                    // 置き方を順に押し、別の形を 2 回試す
                    ClickButton("style:casual");
                    Wait(1.3f);
                    ClickButton("style:gathered");
                    Wait(1.3f);
                    ClickButton("style:neat");
                    Wait(1.3f);
                    ClickButton("randomize");
                    Wait(1.0f);
                    ClickButton("randomize");
                    Wait(1.3f);
                    break;
                case 6:
                    // なじませる
                    ClickButton("simulate");
                    WaitSimulation();
                    Wait(1.5f);
                    break;
                case 7:
                    // 保存。最初の画面に戻り、一覧に 1 本増える
                    ClickButton("save");
                    Wait(2.5f);
                    break;
                case 8:
                    // 電源ケーブルをもう 1 本（床の電源タップ → 机の上の機材）
                    ClickButton("new");
                    Wait(0.5f);
                    PickType(TYPE_POWER);
                    Wait(0.6f);
                    ClickScene(POINT_STRIP);
                    Wait(0.5f);
                    ClickScene(POINT_MIXER_POWER);
                    Wait(1.0f);
                    ClickButton("simulate");
                    WaitSimulation();
                    Wait(0.8f);
                    ClickButton("save");
                    Wait(2.0f);
                    break;
                case 9:
                    // 機材を動かすと、ケーブルが取り残される。ボタン 1 つで合わせ直す
                    MoveMixer(new Vector3(-0.16f, 0f, 0f));
                    Wait(1.2f);
                    ClickButton("list");
                    Wait(0.8f);
                    ClickButton("align");
                    Wait(1.2f);
                    ClickDialogButton("上書きする");
                    WaitMainIdle(60f);
                    Wait(2.5f);
                    break;
                case 10:
                    // 端子と曲がりに寄り、最後に全景へ引く
                    AnimateView(VIEW_CLOSE_START, VIEW_CLOSE_END, 3.0f);
                    Wait(0.4f);
                    AnimateView(VIEW_CLOSE_END, VIEW_FINAL, 3.0f);
                    Wait(1.0f);
                    break;
                case 11:
                    PerformMany();
                    break;
                case 12:
                    PerformWrap();
                    break;
            }
        }

        /// <summary>
        /// カット 12：照明スタンドの支柱と脚の 2 か所に巻きつけて、床の電源タップから灯体までつなぐ。
        /// 巻きつけは、ボタンを押してから棒を 2 回クリックする（ケーブルが来る側を先に）。
        /// </summary>
        private static void PerformWrap()
        {
            Vector3 stand = DemoSceneBuilder.STAND_POSITION;
            Vector3 hub, foot;
            DemoSceneBuilder.GetStandLeg(out hub, out foot);

            ClickButton("new");
            Wait(0.5f);
            PickType(TYPE_POWER);
            Wait(0.6f);
            ClickScene(POINT_STRIP);
            Wait(0.5f);
            ClickScene(DemoSceneBuilder.STAND_INLET);
            Wait(1.5f);
            // かんたんでは、巻きつけのボタンは「ほかの通し方」の中にたたんである。先に開く
            if (!HasButton("addwrap"))
            {
                ClickButton("otherroutes");
                Wait(0.5f);
            }
            // 支柱：下から上へ
            ClickButton("addwrap");
            Wait(0.4f);
            ClickScene(stand + Vector3.up * 0.58f);
            Wait(0.5f);
            ClickScene(stand + Vector3.up * 1.52f);
            Wait(1.8f);
            // 脚：先から付け根へ
            ClickButton("addwrap");
            Wait(0.4f);
            ClickScene(Vector3.Lerp(hub, foot, 0.80f));
            Wait(0.5f);
            ClickScene(Vector3.Lerp(hub, foot, 0.22f));
            Wait(1.8f);
            // 巻きつけの欄が 2 つ増えて、「なじませる」がウィンドウの下に隠れる。下へ送ってから押す
            ScrollWindow(260f, 0.6f);
            Wait(0.4f);
            ClickButton("simulate");
            WaitSimulation();
            Wait(1.0f);
            ClickButton("save");
            Wait(1.2f);
            // 選択の枠を消して、巻いた所に寄ってから全体へ引く
            Main(() =>
            {
                Selection.activeObject = null;
                SceneView.RepaintAll();
            });
            Park(1300, 980);
            AnimateView(VIEW_STAND, VIEW_STAND_CLOSE, 2.5f);
            Wait(1.5f);
            AnimateView(VIEW_STAND_CLOSE, VIEW_STAND_END, 3.0f);
            Wait(1.5f);
        }

        /// <summary>ケーブル生成ウィンドウの中身を、下へ送る（ホイールを回す代わり）</summary>
        private static void ScrollWindow(float pixels, float seconds)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                CheckAbort();
                float t = fast ? 1f : Mathf.Clamp01((float)watch.Elapsed.TotalSeconds / seconds);
                float y = pixels * t * t * (3f - 2f * t);
                Main(() =>
                {
                    CableGeneratorWindow window = FindWindow();
                    if (window == null) return;
                    window.Session.scroll = new Vector2(0f, y);
                    window.Repaint();
                });
                if (t >= 1f) break;
                Sleep(12);
            }
            Sleep(150);
        }

        /// <summary>照明スタンドを出す（シーンでは非表示にしてある）</summary>
        private static void ShowStand()
        {
            foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (root.name == DemoSceneBuilder.STAND) root.SetActive(true);
            }
            Physics.SyncTransforms();
        }

        /// <summary>
        /// カット 11：いろいろなケーブルを次々に作る（早送りで使う想定）。
        /// まっすぐ沿わせた配線（中間点を固定して、余りを減らす）と、乱れた配線（余りを増やして、無造作・輪にして置く）を混ぜる。
        /// </summary>
        private static void PerformMany()
        {
            tempo = 0.5f;
            var none = new Vector3[0];
            // 机の上：RCA を 2 本
            MakeCable("RCA ケーブル", new Vector3(0.46f, 0.805f, 0.13f), new Vector3(-0.44f, 0.795f, 0.13f), none, -1f, "neat", 0);
            MakeCable("RCA ケーブル", new Vector3(0.43f, 0.805f, 0.13f), new Vector3(-0.41f, 0.795f, 0.13f), none, -1f, "casual", 1);
            // 電源 2 本（床の電源タップ → 机の上の機材）
            MakeCable("機材の電源ケーブル", new Vector3(0.34f, 0.04f, 0.95f), new Vector3(-0.26f, 0.785f, 0.13f), none, -1f, null, 0);
            MakeCable("機材の電源ケーブル", new Vector3(0.41f, 0.04f, 0.95f), new Vector3(0.20f, 0.80f, 0.13f), none, -1f, null, 0);
            // XLR：机の縁に沿わせて、スピーカーへ（中間点を固定して、ピタッと）
            MakeCable("XLR ケーブル", new Vector3(-0.33f, 0.79f, 0.13f), new Vector3(1.25f, 0.18f, -0.03f),
                new[] { new Vector3(-0.33f, 0.74f, 0.31f), new Vector3(0.74f, 0.74f, 0.31f) }, 4f, null, 0);
            // 延長コード：床を直角に這わせる（ピタッと）
            MakeCable("延長コード", new Vector3(1.75f, 0f, 0.45f), new Vector3(0.59f, 0.04f, 0.95f),
                new[] { new Vector3(0.95f, 0f, 0.45f), new Vector3(0.95f, 0f, 0.95f) }, 2f, null, 0, false);
            // 余ったケーブルを、床に輪にして置く
            MakeCable("フォーンケーブル", new Vector3(-0.38f, 0.79f, 0.13f), new Vector3(-0.15f, 0f, 1.15f), none, 130f, "gathered", 0);
            // 太いケーブルを、無造作に
            MakeCable("太い多芯", new Vector3(0.75f, 0f, 1.30f), new Vector3(-0.55f, 0f, 0.75f), none, 60f, "casual", 1);
            tempo = 1f;
            Wait(1.0f);
            // 選択の枠と矢印を消して、出来上がりをゆっくり見せる
            Main(() =>
            {
                Selection.activeObject = null;
                SceneView.RepaintAll();
            });
            Park(1300, 980);
            AnimateView(VIEW_MANY, VIEW_MANY_END, 3.0f);
            Wait(1.5f);
        }

        /// <summary>ケーブルを 1 本、画面の操作で作って保存する</summary>
        /// <param name="waypoints">固定する中間点（始点から終点への順）</param>
        /// <param name="slackPercent">余り（%）。負なら触らない</param>
        /// <param name="style">置き方の id（neat・casual・gathered）。null なら押さない</param>
        /// <param name="settle">false なら「なじませる」を押さない（床をまっすぐ這わせた形を、そのまま残す）</param>
        private static void MakeCable(string type, Vector3 start, Vector3 end, Vector3[] waypoints, float slackPercent, string style, int randomize, bool settle = true)
        {
            ClickButton("new");
            PickType(type);
            ClickScene(start);
            ClickScene(end);
            if (waypoints.Length > 0)
            {
                ClickButton("addpoint");
                foreach (Vector3 point in waypoints) ClickScene(point);
                for (int i = 1; i <= waypoints.Length; i++)
                {
                    Rect pin = ButtonRect("pin:" + i);
                    MoveTo(new Vector2(pin.x + 8f, pin.center.y));
                    Wait(0.15f);
                    Click();
                    Sleep(150);
                }
            }
            if (slackPercent >= 0f) SetSlack(slackPercent);
            if (style != null) ClickButton("style:" + style);
            for (int i = 0; i < randomize; i++) ClickButton("randomize");
            Wait(0.4f);
            if (settle)
            {
                ClickButton("simulate");
                WaitSimulation();
            }
            Wait(0.5f);
            ClickButton("save");
            Wait(0.8f);
        }

        /// <summary>「余り (%)」のスライダーを、目当ての値のあたりでクリックする</summary>
        private static void SetSlack(float percent)
        {
            Rect row = ButtonRect("slack");
            // 行の中の並び：ラベル、スライダー、数値の欄（幅 50 ほど）
            float left = row.x + row.width * 0.312f + 6f;
            float right = row.xMax - 58f - 6f;
            float x = Mathf.Lerp(left, right, Mathf.Clamp01(percent / 200f));
            MoveTo(new Vector2(x, row.center.y));
            Wait(0.2f);
            Click();
            Sleep(200);
        }

        // ---------- 操作の部品 ----------

        /// <summary>メニュー Tools > TokageWorks > Cable Generator を、カーソルでたどって開く</summary>
        private static void OpenFromMenu()
        {
            IntPtr bar = GetMenu(mainWindow);
            Vector2 point = Vector2.zero;
            int index = -1;
            // メニューの名前は、Unity の表示言語で変わる
            bool found = bar != IntPtr.Zero &&
                (FindMenuItem(mainWindow, bar, "Tools", out point, out index) || FindMenuItem(mainWindow, bar, "ツール", out point, out index));
            if (!found)
            {
                // メニューバーを読めない環境では、カーソルを使わずに開く
                OpenWindow();
                return;
            }
            MoveTo(point);
            Wait(0.25f);
            Click();
            Sleep(400);
            IntPtr popupWindow;
            IntPtr popupMenu;
            if (!FindPopupMenu(out popupWindow, out popupMenu))
            {
                // 1 回目のクリックが、窓を選ぶだけで終わることがある
                Click();
                WaitUntil(() => FindPopupMenu(out popupWindow, out popupMenu), 3f, "メニューが開きません。");
            }
            Wait(0.3f);

            IntPtr toolsMenu = GetSubMenu(bar, index);
            float barX = point.x;
            if (!FindMenuItem(IntPtr.Zero, toolsMenu, "TokageWorks", out point, out index)) throw new Exception("メニューに TokageWorks がありません。");
            // 斜めに動くと、隣のメニューに触れて切り替わる。まっすぐ下へ降りてから、横へ動く
            MoveTo(new Vector2(barX, point.y), 0.3f);
            MoveTo(point, 0.3f);
            // 乗せておくと、下の階層が開く。開かなければクリックする
            IntPtr subMenu = GetSubMenu(toolsMenu, index);
            Sleep(700);
            if (!FindMenuItem(IntPtr.Zero, subMenu, "Cable Generator", out point, out index))
            {
                Click();
                Sleep(400);
                if (!FindMenuItem(IntPtr.Zero, subMenu, "Cable Generator", out point, out index)) throw new Exception("メニューに Cable Generator がありません。");
            }
            MoveTo(point);
            Wait(0.25f);
            Click();

            WaitUntil(() => Main(() => FindWindow() != null), 5f, "ウィンドウが開きません。");
            Main(PlaceWindow);
            Sleep(200);
        }

        /// <summary>カーソルを使わずにウィンドウを開く（準備用）</summary>
        private static void OpenWindow()
        {
            Main(() =>
            {
                CableGeneratorWindow.Open();
                PlaceWindow();
            });
            Sleep(300);
        }

        /// <summary>「種類」のドロップダウンを開いて、名前が contains で始まるものを選ぶ</summary>
        private static void PickType(string contains)
        {
            Rect row = ButtonRect("type");
            MoveTo(new Vector2(row.xMax - 70f, row.center.y));
            Wait(0.3f);
            Click();
            // ドロップダウンは Windows のメニューで、開いている間は Unity の本体が止まる
            IntPtr menu = IntPtr.Zero;
            IntPtr popup = IntPtr.Zero;
            WaitUntil(() => FindPopupMenu(out popup, out menu), 3f, "種類の一覧が開きません。");
            Wait(0.5f);
            Vector2 point;
            int index;
            // 種類は分類（音響・映像・PC・電源・その他）のサブメニューに分かれている。先に分類を開く
            IntPtr sub;
            int parentIndex;
            int subIndex;
            if (FindInSubMenus(menu, contains, out sub, out parentIndex, out subIndex))
            {
                Vector2 parentPoint;
                if (!MenuItemCenter(menu, parentIndex, out parentPoint)) throw new Exception("種類の一覧の分類の位置が取れません。");
                MoveTo(parentPoint);
                Wait(0.3f);
                Click();
                Vector2 subPoint = Vector2.zero;
                WaitUntil(() => MenuItemCenter(sub, subIndex, out subPoint), 3f, "種類の分類が開きません。");
                Wait(0.3f);
                MoveTo(subPoint);
                Wait(0.35f);
                Click();
                Sleep(300);
                return;
            }
            if (!FindMenuItem(IntPtr.Zero, menu, contains, out point, out index))
            {
                // 一覧の外をクリックして閉じる
                MoveTo(new Vector2(FRAME_X + 900, FRAME_Y + 600));
                Click();
                throw new Exception("種類の一覧に「" + contains + "」がありません。");
            }
            MoveTo(point);
            Wait(0.35f);
            Click();
            Sleep(300);
        }

        private static void ClickButton(string key)
        {
            Rect rect = ButtonRect(key);
            MoveTo(rect.center);
            Wait(0.15f);
            Click();
            if (fast)
            {
                Sleep(150);
                return;
            }
            // ボタンの上に止めたままだと説明の吹き出しが出るので、すぐにウィンドウの左へよける
            MoveTo(new Vector2(TOOL_WINDOW.x - 90f, rect.center.y + 30f), 0.3f);
        }

        /// <summary>ウィンドウのボタンが、画面のどこにあるか（画素）。描かれるまで待つ</summary>
        /// <summary>その印のボタンが、いまウィンドウに出ているか</summary>
        private static bool HasButton(string key)
        {
            Main(() =>
            {
                CableGuiProbe.Enabled = true;
                CableGuiProbe.Clear();
                CableGeneratorWindow window = FindWindow();
                if (window != null) window.Repaint();
            });
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.Elapsed.TotalSeconds < 1.5)
            {
                Rect rect = default(Rect);
                bool found = Main(() =>
                {
                    CableGeneratorWindow window = FindWindow();
                    if (window != null) window.Repaint();
                    return CableGuiProbe.TryGet(key, out rect);
                });
                if (found) return true;
                Thread.Sleep(100);
            }
            return false;
        }

        private static Rect ButtonRect(string key)
        {
            Main(() =>
            {
                CableGuiProbe.Enabled = true;
                CableGuiProbe.Clear();
                CableGeneratorWindow window = FindWindow();
                if (window != null) window.Repaint();
            });
            Rect rect = default(Rect);
            WaitUntil(() => Main(() =>
            {
                CableGeneratorWindow window = FindWindow();
                if (window != null) window.Repaint();
                return CableGuiProbe.TryGet(key, out rect);
            }), 6f, "ボタンが見つかりません: " + key);
            return new Rect(rect.x * pixelsPerPoint, rect.y * pixelsPerPoint, rect.width * pixelsPerPoint, rect.height * pixelsPerPoint);
        }

        private static void ClickScene(Vector3 world)
        {
            Vector2 point = ScenePoint(world);
            MoveTo(point);
            Wait(0.35f);
            Click();
            Sleep(250);
        }

        /// <summary>「なじませる」を押して、終わるまで待つ（準備用）</summary>
        private static void Simulate()
        {
            ClickButton("simulate");
            WaitSimulation();
        }

        private static void WaitSimulation()
        {
            Sleep(300);
            WaitUntil(() => Main(() => !IsSimulating()), 60f, "なじませるのが終わりません。");
        }

        /// <summary>ミキサーを選び、移動の矢印をつかんで動かす</summary>
        private static void MoveMixer(Vector3 delta)
        {
            Vector3 center = Main(() => GameObject.Find(DemoSceneBuilder.MIXER).transform.position);
            // 機材をクリックして選ぶ（飾りの子が選ばれることがあるので、選択は本体に直す）
            MoveTo(ScenePoint(center + new Vector3(0.08f, 0.05f, 0.05f)));
            Wait(0.3f);
            Click();
            Main(() =>
            {
                Selection.activeGameObject = GameObject.Find(DemoSceneBuilder.MIXER);
                Tools.current = Tool.Move;
                Tools.pivotMode = PivotMode.Pivot;
                Tools.pivotRotation = PivotRotation.Global;
                SceneView.RepaintAll();
            });
            Wait(0.8f);

            // X の矢印（赤）の中ほどをつかむ
            float handleSize = InScene(view => HandleUtility.GetHandleSize(center));
            Vector3 grab = center + Vector3.right * handleSize * 0.75f;
            Vector2 from = ScenePoint(grab);
            Vector2 to = ScenePoint(grab + delta);
            MoveTo(from);
            Wait(0.4f);
            CheckAbort();
            mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
            Sleep(150);
            try
            {
                MoveTo(to, 1.4f);
                Sleep(200);
            }
            finally
            {
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
            }
            Sleep(200);
        }

        /// <summary>確認のダイアログのボタンを押す</summary>
        private static void ClickDialogButton(string label)
        {
            RECT found = default(RECT);
            bool ok = false;
            WaitUntil(() =>
            {
                ok = FindDialogButton(label, out found);
                return ok;
            }, 4f, "ダイアログのボタンが見つかりません: " + label);
            MoveTo(new Vector2((found.left + found.right) * 0.5f, (found.top + found.bottom) * 0.5f));
            Wait(0.4f);
            Click();
        }

        // ---------- 準備（Unity の本体のスレッドで動く） ----------

        private static void PrepareEditor()
        {
            // 窓を、録画する範囲に合わせる
            ShowWindow(mainWindow, SW_RESTORE);
            SetWindowPos(mainWindow, IntPtr.Zero, FRAME_X - WINDOW_BORDER, FRAME_Y,
                FRAME_WIDTH + WINDOW_BORDER * 2, FRAME_HEIGHT + WINDOW_BORDER, SWP_NOZORDER);

            foreach (CableGeneratorWindow window in Resources.FindObjectsOfTypeAll<CableGeneratorWindow>()) window.Close();

            // 前の回に保存したケーブルと、その控えを消す（名前と一覧を毎回同じにする）
            EditorSceneManager.OpenScene(DemoSceneBuilder.SCENE_PATH, OpenSceneMode.Single);
            if (AssetDatabase.IsValidFolder(CableAssetBaker.DEFAULT_FOLDER)) AssetDatabase.DeleteAsset(CableAssetBaker.DEFAULT_FOLDER);
            if (Directory.Exists(CableBackup.RootFolder)) Directory.Delete(CableBackup.RootFolder, true);

            // 前の回のエラーが、画面の左下に映らないようにする
            Type logEntries = Type.GetType("UnityEditor.LogEntries, UnityEditor");
            MethodInfo clear = logEntries != null ? logEntries.GetMethod("Clear", BindingFlags.Static | BindingFlags.Public) : null;
            if (clear != null) clear.Invoke(null, null);

            Selection.activeObject = null;
            Tools.current = Tool.Move;
            CableMaterialLibrary.Selected = CableMaterialKind.Auto;
            CableGuiProbe.Enabled = true;
            CableGuiProbe.Clear();
        }

        private static void PrepareView()
        {
            SceneView view = GetSceneView();
            view.Focus();
            if (!view.maximized) view.maximized = true;
            view.in2DMode = false;
            view.orthographic = false;
            view.sceneLighting = true;
            view.drawGizmos = true;
            view.showGrid = false;
            SetView(VIEW_MAIN);
        }

        private static SceneView GetSceneView()
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) view = EditorWindow.GetWindow<SceneView>();
            return view;
        }

        private static void SetView(View v)
        {
            SceneView view = GetSceneView();
            view.LookAtDirect(v.pivot, Quaternion.Euler(v.euler), v.size);
            view.Repaint();
        }

        private static CableGeneratorWindow FindWindow()
        {
            CableGeneratorWindow[] windows = Resources.FindObjectsOfTypeAll<CableGeneratorWindow>();
            return windows.Length > 0 ? windows[0] : null;
        }

        private static void PlaceWindow()
        {
            CableGeneratorWindow window = FindWindow();
            if (window == null) return;
            window.position = new Rect(TOOL_WINDOW.x / pixelsPerPoint, TOOL_WINDOW.y / pixelsPerPoint,
                TOOL_WINDOW.width / pixelsPerPoint, TOOL_WINDOW.height / pixelsPerPoint);
            window.Repaint();
        }

        private static bool IsSimulating()
        {
            CableGeneratorWindow window = FindWindow();
            if (window == null) return false;
            CableSimulationRunner runner = window.Session != null ? window.Session.runner : null;
            return runner != null && runner.IsRunning;
        }

        /// <summary>保存済みのケーブルを、つなぐ先を指定して作っておく（カット 8〜10 の始まりの状態）</summary>
        private static void BuildCables(bool rca, bool power)
        {
            var list = new List<CableConnection>();
            if (rca)
            {
                list.Add(new CableConnection
                {
                    name = "Cable",
                    fromPath = DemoSceneBuilder.PLAYER + "/" + DemoSceneBuilder.PORT_PLAYER_OUT,
                    toPath = DemoSceneBuilder.MIXER + "/" + DemoSceneBuilder.PORT_MIXER_IN,
                    preset = TYPE_RCA,
                    slack = 0.35f,
                    seed = 4,
                });
            }
            if (power)
            {
                list.Add(new CableConnection
                {
                    name = "Cable_Power",
                    fromPath = DemoSceneBuilder.STRIP + "/" + DemoSceneBuilder.PORT_STRIP,
                    toPath = DemoSceneBuilder.MIXER + "/" + DemoSceneBuilder.PORT_MIXER_POWER,
                    preset = TYPE_POWER,
                    slack = 0.25f,
                    seed = 7,
                });
            }
            CableAutoRouter.Report made = CableAutoRouter.ConnectAllReport(list.ToArray(), CableAssetBaker.DEFAULT_FOLDER, null, true);
            if (made.AnyFailed) throw new Exception("ケーブルを用意できません: " + made.text);
            Selection.activeObject = null;
        }

        // ---------- Scene ビューの中で計算する ----------

        private static void OnSceneGui(SceneView view)
        {
            // 描画（Repaint）の最中は、座標の原点がウィンドウとずれる。クリックを受け取るときと同じ並びの Layout で計算する
            if (Event.current.type != EventType.Layout) return;
            Action<SceneView>[] jobs;
            lock (sceneJobs)
            {
                if (sceneJobs.Count == 0) return;
                jobs = sceneJobs.ToArray();
                sceneJobs.Clear();
            }
            foreach (Action<SceneView> job in jobs) job(view);
        }

        /// <summary>Scene ビューを描いている最中に func を呼んで、結果を返す（座標の変換は、その最中でないと正しくない）</summary>
        private static T InScene<T>(Func<SceneView, T> func)
        {
            T result = default(T);
            Exception error = null;
            var done = new ManualResetEventSlim(false);
            lock (sceneJobs)
            {
                sceneJobs.Add(view =>
                {
                    try { result = func(view); }
                    catch (Exception e) { error = e; }
                    done.Set();
                });
            }
            float waited = 0f;
            while (!done.Wait(50))
            {
                CheckAbort();
                mainQueue.Enqueue(() => GetSceneView().Repaint());
                waited += 0.05f;
                if (waited > 8f) throw new Exception("Scene ビューが描かれません。");
            }
            if (error != null) throw error;
            return result;
        }

        /// <summary>ワールド座標が、画面のどこに映っているか（画素）</summary>
        private static Vector2 ScenePoint(Vector3 world)
        {
            Vector2 point = InScene(view => GUIUtility.GUIToScreenPoint(HandleUtility.WorldToGUIPoint(world)));
            return point * pixelsPerPoint;
        }

        private static void AnimateView(View from, View to, float seconds)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                CheckAbort();
                float t = Mathf.Clamp01((float)watch.Elapsed.TotalSeconds / seconds);
                float eased = t * t * (3f - 2f * t);
                var v = new View
                {
                    pivot = Vector3.Lerp(from.pivot, to.pivot, eased),
                    euler = Vector3.Lerp(from.euler, to.euler, eased),
                    size = Mathf.Lerp(from.size, to.size, eased),
                };
                Main(() => SetView(v));
                if (t >= 1f) break;
                Sleep(12);
            }
        }

        // ---------- スレッドの間のやり取り ----------

        private static void Main(Action action)
        {
            Main(() =>
            {
                action();
                return true;
            });
        }

        /// <summary>Unity の本体のスレッドで func を呼び、終わるまで待つ</summary>
        private static T Main<T>(Func<T> func)
        {
            T result = default(T);
            Exception error = null;
            var done = new ManualResetEventSlim(false);
            mainQueue.Enqueue(() =>
            {
                try { result = func(); }
                catch (Exception e) { error = e; }
                done.Set();
            });
            float waited = 0f;
            while (!done.Wait(50))
            {
                CheckAbort();
                waited += 0.05f;
                if (waited > 90f) throw new Exception("Unity が応答しません。");
            }
            if (error != null) throw error;
            return result;
        }

        /// <summary>Unity の本体が、たまった仕事を片づけるまで待つ（ダイアログのあとの長い処理など）</summary>
        private static void WaitMainIdle(float timeout)
        {
            Sleep(300);
            var done = new ManualResetEventSlim(false);
            mainQueue.Enqueue(done.Set);
            float waited = 0f;
            while (!done.Wait(50))
            {
                // 処理の最中はカーソルを動かさないので、Esc だけを見る
                if ((GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0) throw new AbortException("Esc が押されました。");
                waited += 0.05f;
                if (waited > timeout) throw new Exception("処理が終わりません。");
            }
        }

        private static void WaitUntil(Func<bool> condition, float timeout, string error)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!condition())
            {
                if (watch.Elapsed.TotalSeconds > timeout) throw new Exception(error);
                CheckAbort();
                Thread.Sleep(50);
            }
        }

        private static void WaitForFile(string path, float timeout)
        {
            WaitUntil(() => File.Exists(path), timeout, "録画の開始の合図が来ません。");
        }

        /// <summary>見せるための間。準備（早回し）のときは待たない</summary>
        private static void Wait(float seconds)
        {
            if (fast) seconds = Mathf.Min(seconds, 0.05f);
            else seconds *= tempo;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.Elapsed.TotalSeconds < seconds)
            {
                CheckAbort();
                Thread.Sleep(20);
            }
        }

        /// <summary>処理が進むのを待つための間（早回しでも待つ）</summary>
        private static void Sleep(int milliseconds)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < milliseconds)
            {
                CheckAbort();
                Thread.Sleep(10);
            }
        }

        // ---------- カーソル ----------

        /// <summary>カーソルが置いた位置からこれより離れたら、人が動かしたとみなす（画素）</summary>
        private const int ABORT_DISTANCE = 80;

        /// <summary>Esc が押されたか、誰かがマウスを動かしたら、そこでやめる</summary>
        private static void CheckAbort()
        {
            if ((GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0) throw new AbortException("Esc が押されました。");
            if (!cursorKnown) return;
            POINT now;
            if (!GetCursorPos(out now)) return;
            int dx = now.x - cursorX;
            int dy = now.y - cursorY;
            if (Mathf.Abs(dx) > ABORT_DISTANCE || Mathf.Abs(dy) > ABORT_DISTANCE) throw new AbortException("マウスが動かされました。（ずれ " + dx + ", " + dy + "）");
            // 小さなずれ（マウスのセンサーの揺れなど）は、置いた位置へ戻して続ける。人が動かせば、すぐに上の距離を越える
            if (dx != 0 || dy != 0) SetCursorPos(cursorX, cursorY);
        }

        private static void SetCursor(int x, int y)
        {
            SetCursorPos(x, y);
            cursorX = x;
            cursorY = y;
            cursorKnown = true;
        }

        /// <summary>カーソルを、見せずに置く（準備用）</summary>
        private static void Park(int x, int y)
        {
            CheckAbort();
            SetCursor(FRAME_X + x, FRAME_Y + y);
            Sleep(50);
        }

        private static void MoveTo(Vector2 target, float seconds = 0f)
        {
            int tx = Mathf.RoundToInt(target.x);
            int ty = Mathf.RoundToInt(target.y);
            CheckAbort();
            if (fast)
            {
                SetCursor(tx, ty);
                Sleep(60);
                return;
            }
            POINT start;
            GetCursorPos(out start);
            float distance = Vector2.Distance(new Vector2(start.x, start.y), new Vector2(tx, ty));
            if (seconds <= 0f) seconds = Mathf.Clamp(distance / 1000f, 0.35f, 1.1f);
            seconds = Mathf.Max(seconds * tempo, 0.12f);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                CheckAbort();
                float t = Mathf.Clamp01((float)watch.Elapsed.TotalSeconds / seconds);
                float eased = t * t * (3f - 2f * t);
                SetCursor(Mathf.RoundToInt(Mathf.Lerp(start.x, tx, eased)), Mathf.RoundToInt(Mathf.Lerp(start.y, ty, eased)));
                if (t >= 1f) break;
                Thread.Sleep(8);
            }
        }

        private static void Click()
        {
            CheckAbort();
            CheckTarget();
            mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
            Thread.Sleep(fast ? 40 : 80);
            mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
            Thread.Sleep(fast ? 80 : 120);
        }

        /// <summary>カーソルの下が Unity の窓でなければ、やめる（重なってきたほかのアプリを、クリックしてしまわないため）</summary>
        private static void CheckTarget()
        {
            POINT now;
            if (!GetCursorPos(out now)) return;
            uint pid;
            GetWindowThreadProcessId(WindowFromPoint(now), out pid);
            if (pid != (uint)System.Diagnostics.Process.GetCurrentProcess().Id)
            {
                throw new AbortException("ほかのアプリの窓が重なりました。");
            }
        }

        /// <summary>Unity の窓を前面に出す。出せなければやめる（ほかの窓をクリックしてしまわないため）</summary>
        private static void Activate()
        {
            for (int i = 0; i < 3 && !IsOursInFront(); i++)
            {
                // キーは押さない（ほかのアプリのショートカットが動いてしまうため）
                SetForegroundWindow(mainWindow);
                Thread.Sleep(300);
            }
            if (!IsOursInFront())
            {
                // それでも出せないときは、いちばん手前に並べ替えてから、タイトルバーをクリックする
                SetWindowPos(mainWindow, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
                Thread.Sleep(200);
                SetCursor(FRAME_X + 640, FRAME_Y + 14);
                Thread.Sleep(100);
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                Thread.Sleep(60);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                Thread.Sleep(300);
                SetWindowPos(mainWindow, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
            }
            if (!IsOursInFront()) throw new AbortException("Unity の窓を前面に出せません。");
        }

        /// <summary>前面にあるのが、この Unity の窓（本体か、浮いているウィンドウ）か</summary>
        private static bool IsOursInFront()
        {
            uint pid;
            GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            return pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        }

        /// <summary>Unity の本体の窓（メニューバーのある窓）を探す。浮いているウィンドウと取り違えないため</summary>
        private static IntPtr FindMainWindow()
        {
            IntPtr found = IntPtr.Zero;
            uint self = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            EnumWindows((handle, param) =>
            {
                uint pid;
                GetWindowThreadProcessId(handle, out pid);
                if (pid != self || !IsWindowVisible(handle) || GetMenu(handle) == IntPtr.Zero) return true;
                found = handle;
                return false;
            }, IntPtr.Zero);
            return found != IntPtr.Zero ? found : System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
        }

        // ---------- Windows のメニューとダイアログ ----------

        private static bool FindMenuItem(IntPtr owner, IntPtr menu, string contains, out Vector2 center, out int index)
        {
            center = Vector2.zero;
            index = -1;
            if (menu == IntPtr.Zero) return false;
            int count = GetMenuItemCount(menu);
            var text = new StringBuilder(256);
            for (int i = 0; i < count; i++)
            {
                text.Length = 0;
                GetMenuString(menu, (uint)i, text, text.Capacity, MF_BYPOSITION);
                if (text.ToString().Replace("&", "").IndexOf(contains, StringComparison.Ordinal) < 0) continue;
                RECT rect;
                // 開いた直後は、まだ位置が取れないことがある
                for (int retry = 0; retry < 20; retry++)
                {
                    if (GetMenuItemRect(owner, menu, (uint)i, out rect) && rect.right > rect.left)
                    {
                        center = new Vector2((rect.left + rect.right) * 0.5f, (rect.top + rect.bottom) * 0.5f);
                        index = i;
                        return true;
                    }
                    Thread.Sleep(50);
                }
                return false;
            }
            return false;
        }

        /// <summary>メニューのサブメニューの中から、名前に contains を含む項目を探す（サブメニューは開いていなくてよい）</summary>
        private static bool FindInSubMenus(IntPtr menu, string contains, out IntPtr sub, out int parentIndex, out int subIndex)
        {
            sub = IntPtr.Zero;
            parentIndex = -1;
            subIndex = -1;
            if (menu == IntPtr.Zero) return false;
            var text = new StringBuilder(256);
            int count = GetMenuItemCount(menu);
            for (int i = 0; i < count; i++)
            {
                IntPtr child = GetSubMenu(menu, i);
                if (child == IntPtr.Zero) continue;
                int childCount = GetMenuItemCount(child);
                for (int k = 0; k < childCount; k++)
                {
                    text.Length = 0;
                    GetMenuString(child, (uint)k, text, text.Capacity, MF_BYPOSITION);
                    if (text.ToString().Replace("&", "").IndexOf(contains, StringComparison.Ordinal) < 0) continue;
                    sub = child;
                    parentIndex = i;
                    subIndex = k;
                    return true;
                }
            }
            return false;
        }

        /// <summary>開いているメニューの項目の真ん中（画面の座標）。まだ開いていなければ false</summary>
        private static bool MenuItemCenter(IntPtr menu, int index, out Vector2 center)
        {
            center = Vector2.zero;
            RECT rect;
            if (!GetMenuItemRect(IntPtr.Zero, menu, (uint)index, out rect) || rect.right <= rect.left) return false;
            center = new Vector2((rect.left + rect.right) * 0.5f, (rect.top + rect.bottom) * 0.5f);
            return true;
        }

        /// <summary>開いているポップアップメニュー（このプロセスのもの）を探す</summary>
        private static bool FindPopupMenu(out IntPtr window, out IntPtr menu)
        {
            IntPtr foundWindow = IntPtr.Zero;
            IntPtr foundMenu = IntPtr.Zero;
            uint self = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            var name = new StringBuilder(64);
            EnumWindows((handle, param) =>
            {
                uint pid;
                GetWindowThreadProcessId(handle, out pid);
                if (pid != self || !IsWindowVisible(handle)) return true;
                name.Length = 0;
                GetClassName(handle, name, name.Capacity);
                if (name.ToString() != "#32768") return true;
                IntPtr h = SendMessage(handle, MN_GETHMENU, IntPtr.Zero, IntPtr.Zero);
                if (h == IntPtr.Zero) return true;
                foundWindow = handle;
                foundMenu = h;
                return false;
            }, IntPtr.Zero);
            window = foundWindow;
            menu = foundMenu;
            return foundMenu != IntPtr.Zero;
        }

        private static bool FindDialogButton(string label, out RECT rect)
        {
            RECT found = default(RECT);
            bool ok = false;
            uint self = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            var text = new StringBuilder(256);
            EnumWindows((handle, param) =>
            {
                uint pid;
                GetWindowThreadProcessId(handle, out pid);
                if (pid != self || !IsWindowVisible(handle) || handle == mainWindow) return true;
                EnumChildWindows(handle, (child, p) =>
                {
                    text.Length = 0;
                    GetWindowText(child, text, text.Capacity);
                    if (text.ToString().Replace("&", "") != label) return true;
                    ok = GetWindowRect(child, out found);
                    return !ok;
                }, IntPtr.Zero);
                return !ok;
            }, IntPtr.Zero);
            rect = found;
            return ok;
        }

        // ---------- Win32 ----------

        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const int VK_ESCAPE = 0x1B;
        private const uint MF_BYPOSITION = 0x0400;
        private const uint MN_GETHMENU = 0x01E1;
        private const int SW_RESTORE = 9;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        private delegate bool EnumWindowsProc(IntPtr handle, IntPtr param);

        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
        [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT point);
        [DllImport("user32.dll")] private static extern IntPtr GetMenu(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetSubMenu(IntPtr menu, int position);
        [DllImport("user32.dll")] private static extern int GetMenuItemCount(IntPtr menu);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetMenuString(IntPtr menu, uint item, StringBuilder text, int max, uint flags);
        [DllImport("user32.dll")] private static extern bool GetMenuItemRect(IntPtr window, IntPtr menu, uint item, out RECT rect);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr param);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr param);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int max);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RECT rect);
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    }
}
#endif
