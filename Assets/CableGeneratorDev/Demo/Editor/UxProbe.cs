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
    /// 使いやすさを確かめるための、外からの操作の受け口。
    /// 画面写真（Scene ビューとケーブル生成ウィンドウを 1 枚に並べたもの）を返し、その画像の座標でクリックなどを受け取る。
    /// 本物のマウスカーソルは動かさず、キーも押さない。Unity の中でイベントを送るだけなので、窓が背面にあっても動く。
    /// 命令は tools/ux-probe.ps1 が Temp/ux-cmd.json に書き、結果を Temp/ux-result.json で返す。
    ///
    /// 仕組み：命令は別のスレッドで受ける。ドロップダウンやダイアログが開いている間は Unity の本体が止まるので、
    /// そのスレッドが Windows のメニューとダイアログを読んで、文字で返す。
    /// </summary>
    [InitializeOnLoad]
    public static class UxProbe
    {
        private const string FILE_RESULT = "Temp/ux-result.json";
        private const string FILE_LOG = "Temp/ux-log.jsonl";
        private const string FOLDER_SHOTS = "Temp/ux-shots";

        // 1 回の課題で使える操作の数（shot は数えない）
        private const int STEP_LIMIT = 60;
        // 画像の中の、Scene ビューとウィンドウのあいだのすきま（画素）
        private const int GAP = 8;
        // Unity の本体の窓の大きさ。画像の幅が 2000 画素を超えると、見る側で縮小されて座標がずれる
        private const int MAIN_WIDTH = 1440;
        private const int MAIN_HEIGHT = 960;
        private static readonly Rect TOOL_WINDOW = new Rect(1500f, 60f, 440f, 900f);
        // カスタマイズのウィンドウを使う課題では、ツールの窓が 2 つ並ぶ。画像の幅を 2000 画素未満に保つため、本体の窓を狭くする
        private const int MAIN_WIDTH_NARROW = 1000;
        private const int FIRST_CUSTOMIZE_TASK = 12;
        private const int LAST_CUSTOMIZE_TASK = 14;
        // 窓を出す画面の左上（画素）。2 枚目のモニターに出すときは、Unity を起動する前に環境変数 UX_ORIGIN_X・UX_ORIGIN_Y で決める
        private static int OriginX => ReadInt("UX_ORIGIN_X");
        private static int OriginY => ReadInt("UX_ORIGIN_Y");

        private static int ReadInt(string variable)
        {
            int value;
            return int.TryParse(Environment.GetEnvironmentVariable(variable), out value) ? value : 0;
        }

        private static int MainWidth => task >= FIRST_CUSTOMIZE_TASK && task <= LAST_CUSTOMIZE_TASK ? MAIN_WIDTH_NARROW : MAIN_WIDTH;

        [Serializable]
        private class Command
        {
            public string id;
            public string cmd;
            public string[] args;
        }

        [Serializable]
        private class Result
        {
            public string id;
            public bool ok = true;
            public string message = "";
            public string image = "";
            public string[] menu;
            public string dialog = "";
            public string[] buttons;
            public int stepsLeft;
        }

        [Serializable]
        private class LogLine
        {
            public string time;
            public string run;
            public int task;
            public int step;
            public string cmd;
            public string[] args;
            public bool ok;
            public string message;
            public string image;
            public string[] menu;
            public string dialog;
        }

        private class DialogInfo
        {
            public IntPtr window;
            public string title = "";
            public string text = "";
            public List<string> labels = new List<string>();
            public List<IntPtr> buttons = new List<IntPtr>();
        }

        private static readonly ConcurrentQueue<Action> mainQueue = new ConcurrentQueue<Action>();
        private static Thread worker;
        private static IntPtr mainWindow;
        private static float pixelsPerPoint = 1f;

        // 直前の画像の中での、Scene ビューとウィンドウの位置（画素）
        private static Rect sceneRegion;
        // ツールの窓（ケーブル生成、カスタマイズ）と、画像の中でのその位置
        private static readonly List<EditorWindow> toolWindows = new List<EditorWindow>();
        private static readonly List<Rect> toolRegions = new List<Rect>();
        // 最後にクリックした位置（画像の座標）。次の画像に印を付ける
        private static Vector2 lastClick = new Vector2(-1f, -1f);
        // 最後にクリックした窓（文字を送る先）
        private static EditorWindow lastTarget;
        // ドロップダウンを開いたクリック（select で同じ所をもう一度押す）
        private static Vector2 menuClick = new Vector2(-1f, -1f);
        // 本体のスレッドに頼んだまま、ダイアログで止まっている仕事
        private static ManualResetEventSlim pendingMain;

        private static string run = "";
        private static int task;
        private static int steps;
        private static int shotIndex;

        // スクリプトを読み込み直しても、前の世代のスレッドは自動では止まらない（残ると、命令を横取りして応答が返らなくなる）。
        // 読み込み直す前に、自分で止める
        private static volatile bool stopping;
        // 万一残っても横取りされないよう、命令のファイル名に世代の印を入れる（印は Temp/ux-alive.txt に書く）
        private static readonly string generation = Guid.NewGuid().ToString("N").Substring(0, 6);
        private static readonly string FILE_COMMAND = "Temp/ux-in-" + generation + ".json";

        static UxProbe()
        {
            AssemblyReloadEvents.beforeAssemblyReload += () =>
            {
                stopping = true;
                if (worker != null) worker.Join(1000);
            };
            EditorApplication.update += Pump;
            worker = new Thread(Loop) { IsBackground = true, Name = "CableUxProbe" };
            worker.Start();
        }

        private static double nextBeat;

        private static void Pump()
        {
            // 外から、受け口が生きているかを見るための印
            if (EditorApplication.timeSinceStartup >= nextBeat)
            {
                nextBeat = EditorApplication.timeSinceStartup + 1.0;
                try { File.WriteAllText("Temp/ux-alive.txt", generation + " main queue=" + mainQueue.Count + " " + DateTime.Now.ToString("HH:mm:ss")); }
                catch (IOException) { }
            }
            Action job;
            while (mainQueue.TryDequeue(out job)) job();
        }

        // ---------- 命令を受ける（別のスレッド） ----------

        private static void Loop()
        {
            while (true)
            {
                Thread.Sleep(80);
                if (stopping) return;
                try
                {
                    File.WriteAllText("Temp/ux-worker.txt", generation + " worker " + DateTime.Now.ToString("HH:mm:ss"));
                    if (!File.Exists(FILE_COMMAND)) continue;
                    string text = File.ReadAllText(FILE_COMMAND, Encoding.UTF8);
                    File.Delete(FILE_COMMAND);
                    Command command = JsonUtility.FromJson<Command>(text);
                    if (command == null || string.IsNullOrEmpty(command.cmd)) continue;
                    if (command.args == null) command.args = new string[0];
                    Result result;
                    try
                    {
                        result = Handle(command);
                    }
                    catch (Exception e)
                    {
                        result = new Result { ok = false, message = "エラー: " + e.Message };
                    }
                    result.id = command.id;
                    result.stepsLeft = Mathf.Max(0, STEP_LIMIT - steps);
                    WriteLog(command, result);
                    string temp = FILE_RESULT + ".tmp";
                    File.WriteAllText(temp, JsonUtility.ToJson(result), new UTF8Encoding(false));
                    if (File.Exists(FILE_RESULT)) File.Delete(FILE_RESULT);
                    File.Move(temp, FILE_RESULT);
                }
                catch (ThreadAbortException)
                {
                    return;
                }
                catch (IOException)
                {
                    // 書いている途中。次の回で読む
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }

        private static void WriteLog(Command command, Result result)
        {
            var line = new LogLine
            {
                time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                run = run,
                task = task,
                step = steps,
                cmd = command.cmd,
                args = command.args,
                ok = result.ok,
                message = result.message,
                image = result.image,
                menu = result.menu,
                dialog = result.dialog,
            };
            File.AppendAllText(FILE_LOG, JsonUtility.ToJson(line) + "\n", new UTF8Encoding(false));
        }

        private static Result Handle(Command command)
        {
            string cmd = command.cmd;
            string[] a = command.args;

            // 進行役だけが使う命令
            if (cmd == "reset")
            {
                task = a.Length > 0 ? int.Parse(a[0]) : 1;
                run = a.Length > 1 ? a[1] : "";
                steps = 0;
                CloseDialogs();
                RunMain(() => ResetTask(task), false);
                Thread.Sleep(500);
                return Shot(new Result { message = "課題 " + task + " の始まりの状態にしました。" });
            }
            if (cmd == "status") return new Result { message = RunMainValue(Status) };
            // 画面の言語を変える（保存はしない）。pseudo は、全部の文を 【 】 で囲む確認用の言語。引数なしで元に戻す
            if (cmd == "lang")
            {
                string language = a.Length > 0 ? a[0] : null;
                RunMain(() => L.SetOverride(language), false);
                return new Result { message = "言語を " + (language ?? "設定どおり") + " にしました。reset で窓を開き直すと、全部の文に反映されます。" };
            }
            // スクリプトを書き換えたあと、Unity を前面に出さずに読み直させる（Unity は、前面に来るまでファイルの変更を見ない）
            if (cmd == "refresh")
            {
                RunMain(() => AssetDatabase.Refresh(), true);
                return new Result { message = "読み直しを始めました。スクリプトが変わっていれば、コンパイルのあと受け口が入れ替わります。" };
            }
            // マニュアル用の写真を撮るとき：直前のクリックの赤い十字を消して撮る
            if (cmd == "nomark")
            {
                lastClick = new Vector2(-1f, -1f);
                return Shot(new Result { message = "十字を消して撮りました。" });
            }

            // ダイアログが開いている間は、答えるまでほかの操作はできない
            DialogInfo dialog = FindDialog();
            if (cmd == "dialog")
            {
                if (dialog == null) return new Result { ok = false, message = "ダイアログは開いていません。" };
                string label = a.Length > 0 ? a[0] : "";
                int index = dialog.labels.IndexOf(label);
                if (index < 0) return DialogResult(dialog, false, "そのボタンはありません: " + label);
                steps++;
                PostMessage(dialog.buttons[index], BM_CLICK, IntPtr.Zero, IntPtr.Zero);
                ManualResetEventSlim waiting = pendingMain;
                pendingMain = null;
                return WaitMain(waiting, new Result { message = "「" + label + "」を押しました。" });
            }
            if (dialog != null) return DialogResult(dialog, cmd == "shot", "ダイアログが開いています。dialog <ボタンの名前> で答えてください。");

            if (cmd == "shot") return Shot(new Result());

            if (steps >= STEP_LIMIT) return new Result { ok = false, message = "操作の上限（" + STEP_LIMIT + " 回）に達しました。ここまでの結果を報告してください。" };
            steps++;

            switch (cmd)
            {
                case "click":
                {
                    Vector2 point = new Vector2(Number(a, 0), Number(a, 1));
                    menuClick = point;
                    return Act(() => Click(point), -1);
                }
                case "hover":
                {
                    Vector2 point = new Vector2(Number(a, 0), Number(a, 1));
                    return Act(() => Hover(point), -1);
                }
                case "select":
                {
                    if (menuClick.x < 0f) return new Result { ok = false, message = "先に、ドロップダウンを click で開いてください。" };
                    int index = (int)Number(a, 0);
                    // 分類のあるドロップダウンは「select 分類 番号」の 2 段で選ぶ
                    int subIndex = a.Length > 1 ? (int)Number(a, 1) : -1;
                    Vector2 point = menuClick;
                    return Act(() => Click(point), index, subIndex);
                }
                case "drag":
                {
                    Vector2 from = new Vector2(Number(a, 0), Number(a, 1));
                    Vector2 to = new Vector2(Number(a, 2), Number(a, 3));
                    return Act(() => Drag(from, to), -1);
                }
                case "type":
                {
                    string text = a.Length > 0 ? a[0] : "";
                    return Act(() => TypeText(text), -1);
                }
                case "scroll":
                {
                    Vector2 point = new Vector2(Number(a, 0), Number(a, 1));
                    float amount = Number(a, 2);
                    return Act(() => Scroll(point, amount), -1);
                }
                case "view":
                {
                    string kind = a.Length > 0 ? a[0] : "";
                    float x = Number(a, 1);
                    float y = Number(a, 2);
                    return Act(() => MoveView(kind, x, y), -1);
                }
            }
            steps--;
            return new Result { ok = false, message = "分からない命令です: " + cmd };
        }

        private static float Number(string[] args, int index)
        {
            if (index >= args.Length) return 0f;
            float value;
            return float.TryParse(args[index], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value) ? value : 0f;
        }

        /// <summary>操作を 1 つ行い、そのあとの画面を返す。select が 0 以上なら、開いたドロップダウンからその番号を選ぶ</summary>
        private static Result Act(Action action, int select)
        {
            return Act(action, select, -1);
        }

        /// <summary>select が分類（サブメニュー）なら、subSelect の番号をその中から選ぶ。subSelect が負なら、その分類の一覧を返す</summary>
        private static Result Act(Action action, int select, int subSelect)
        {
            var done = new ManualResetEventSlim(false);
            Exception error = null;
            mainQueue.Enqueue(() =>
            {
                try { action(); }
                catch (Exception e) { error = e; }
                done.Set();
            });

            var result = new Result();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            bool menuHandled = false;
            while (!done.Wait(30))
            {
                if (stopping) return new Result { ok = false, message = "Unity がスクリプトを読み込み直しています。少し待ってやり直してください。" };
                IntPtr popup, menu;
                if (!menuHandled && FindPopupMenu(out popup, out menu))
                {
                    menuHandled = true;
                    Thread.Sleep(120);
                    List<int> indices;
                    string[] items = ReadMenu(menu, out indices);
                    IntPtr sub = select >= 0 && select < indices.Count ? GetSubMenu(menu, indices[select]) : IntPtr.Zero;
                    if (sub != IntPtr.Zero)
                    {
                        // 分類を開く（メニューの窓にだけ届く知らせで、OS のキー入力は合成しない）
                        PostMessage(popup, MN_SELECTITEM, new IntPtr(indices[select]), IntPtr.Zero);
                        Thread.Sleep(60);
                        PostMessage(popup, WM_KEYDOWN, new IntPtr(VK_RETURN), IntPtr.Zero);
                        IntPtr subWindow = WaitMenuWindow(sub);
                        string category = items[select].Substring(items[select].IndexOf(' ') + 1).Replace(SUBMENU_MARK, "");
                        List<int> subIndices;
                        string[] subItems = ReadMenu(sub, out subIndices);
                        if (subWindow != IntPtr.Zero && subSelect >= 0 && subSelect < subIndices.Count)
                        {
                            PostMessage(subWindow, MN_SELECTITEM, new IntPtr(subIndices[subSelect]), IntPtr.Zero);
                            Thread.Sleep(60);
                            PostMessage(subWindow, WM_KEYDOWN, new IntPtr(VK_RETURN), IntPtr.Zero);
                            result.message = "「" + category + "」の「" + subItems[subSelect].Substring(subItems[subSelect].IndexOf(' ') + 1) + "」を選びました。";
                        }
                        else
                        {
                            // 分類の中の一覧を返して、メニューは閉じる
                            if (subWindow != IntPtr.Zero) PostMessage(subWindow, WM_KEYDOWN, new IntPtr(VK_ESCAPE), IntPtr.Zero);
                            Thread.Sleep(60);
                            PostMessage(popup, WM_KEYDOWN, new IntPtr(VK_ESCAPE), IntPtr.Zero);
                            result.menu = subItems;
                            result.message = subSelect >= 0
                                ? "その番号はありません。「" + category + "」の一覧から番号を選び直してください（select " + select + " <番号>）。"
                                : "「" + category + "」の一覧です。選ぶには select " + select + " <番号> を使ってください。";
                            if (subSelect >= 0) result.ok = false;
                        }
                    }
                    else if (select >= 0 && select < indices.Count)
                    {
                        // 番号の項目を選ぶ。メニューの窓にだけ届く知らせで、OS のキー入力は合成しない
                        PostMessage(popup, MN_SELECTITEM, new IntPtr(indices[select]), IntPtr.Zero);
                        Thread.Sleep(60);
                        PostMessage(popup, WM_KEYDOWN, new IntPtr(VK_RETURN), IntPtr.Zero);
                        result.message = "「" + items[select].Substring(items[select].IndexOf(' ') + 1) + "」を選びました。";
                    }
                    else
                    {
                        // 一覧を文字で返して、メニューは閉じる（開いたままだと Unity が止まる）
                        PostMessage(popup, WM_KEYDOWN, new IntPtr(VK_ESCAPE), IntPtr.Zero);
                        result.menu = items;
                        result.message = select >= 0
                            ? "その番号はありません。一覧から番号を選び直してください。"
                            : HasSubMenu(items)
                                ? "ドロップダウンです。「" + SUBMENU_MARK.Trim() + "」の付いた項目は分類です。select <分類の番号> で中の一覧が出ます。select <分類の番号> <番号> で選べます。"
                                : "ドロップダウンです。選ぶには select <番号> を使ってください。";
                        if (select >= 0) result.ok = false;
                    }
                    continue;
                }
                DialogInfo dialog = FindDialog();
                if (dialog != null)
                {
                    // 本体はダイアログが閉じるまで止まる。仕事は残したまま、ダイアログの中身を返す
                    pendingMain = done;
                    return DialogResult(dialog, true, "ダイアログが開きました。dialog <ボタンの名前> で答えてください。");
                }
                if (watch.Elapsed.TotalSeconds > 90) return new Result { ok = false, message = "Unity が応答しません。" };
            }
            if (error != null) return new Result { ok = false, message = "エラー: " + error.Message };
            // なじませる計算のように、あとから画面が変わるものを少し待つ
            Thread.Sleep(250);
            RunMain(WaitIdle, true);
            return Shot(result);
        }

        /// <summary>ダイアログのあとに残っていた仕事が終わるのを待って、画面を返す</summary>
        private static Result WaitMain(ManualResetEventSlim waiting, Result result)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                if (waiting == null || waiting.Wait(50))
                {
                    if (FindDialog() == null) break;
                }
                DialogInfo dialog = FindDialog();
                if (dialog != null && watch.Elapsed.TotalSeconds > 0.5)
                {
                    pendingMain = waiting;
                    return DialogResult(dialog, true, result.message + " 続けてダイアログが開きました。dialog <ボタンの名前> で答えてください。");
                }
                if (watch.Elapsed.TotalSeconds > 120) return new Result { ok = false, message = "Unity が応答しません。" };
            }
            Thread.Sleep(300);
            RunMain(WaitIdle, true);
            return Shot(result);
        }

        private static Result DialogResult(DialogInfo dialog, bool ok, string message)
        {
            return new Result
            {
                ok = ok,
                message = message,
                dialog = (dialog.title + "\n" + dialog.text).Trim(),
                buttons = dialog.labels.ToArray(),
            };
        }

        private static Result Shot(Result result)
        {
            string path = null;
            RunMain(() => path = SaveShot(), true);
            result.image = path ?? "";
            if (path == null)
            {
                result.ok = false;
                result.message += " 画面を撮れませんでした。";
            }
            return result;
        }

        private static void RunMain(Action action, bool quiet)
        {
            var done = new ManualResetEventSlim(false);
            Exception error = null;
            mainQueue.Enqueue(() =>
            {
                try { action(); }
                catch (Exception e) { error = e; }
                done.Set();
            });
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!done.Wait(50))
            {
                if (stopping) throw new Exception("Unity がスクリプトを読み込み直しています。少し待ってやり直してください。");
                if (watch.Elapsed.TotalSeconds > 120) throw new Exception("Unity が応答しません。");
            }
            if (error != null)
            {
                if (quiet) Debug.LogException(error);
                else throw error;
            }
        }

        private static string RunMainValue(Func<string> func)
        {
            string value = "";
            RunMain(() => value = func(), false);
            return value;
        }

        // ---------- 画面を撮る（本体のスレッド） ----------

        private static SceneView GetSceneView()
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) view = EditorWindow.GetWindow<SceneView>();
            return view;
        }

        private static CableGeneratorWindow FindTool()
        {
            CableGeneratorWindow[] windows = Resources.FindObjectsOfTypeAll<CableGeneratorWindow>();
            return windows.Length > 0 ? windows[0] : null;
        }

        private static CableCustomizeWindow FindCustomize()
        {
            CableCustomizeWindow[] windows = Resources.FindObjectsOfTypeAll<CableCustomizeWindow>();
            return windows.Length > 0 ? windows[0] : null;
        }

        /// <summary>開いているツールの窓を、画像に並べる順に集める。カスタマイズのウィンドウは、開いた所から決まった位置へ動かす</summary>
        private static List<EditorWindow> FindTools()
        {
            var found = new List<EditorWindow>();
            CableGeneratorWindow tool = FindTool();
            if (tool != null) found.Add(tool);
            CableCustomizeWindow customize = FindCustomize();
            if (customize != null)
            {
                Rect wanted = ToolRect(1);
                if ((customize.position.position - wanted.position).sqrMagnitude > 1f || (customize.position.size - wanted.size).sqrMagnitude > 1f)
                {
                    customize.position = wanted;
                    customize.Repaint();
                }
                found.Add(customize);
            }
            return found;
        }

        /// <summary>index 番目のツールの窓を置く位置（Unity のポイント単位）。本体の窓の右に、左から並べる</summary>
        private static Rect ToolRect(int index)
        {
            float x = OriginX + MainWidth + 60f + index * (TOOL_WINDOW.width + 10f);
            return new Rect(x / pixelsPerPoint, (OriginY + TOOL_WINDOW.y) / pixelsPerPoint, TOOL_WINDOW.width / pixelsPerPoint, TOOL_WINDOW.height / pixelsPerPoint);
        }

        private static Color32[] Grab(EditorWindow window, out int width, out int height)
        {
            const BindingFlags FLAGS = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            object parent = typeof(EditorWindow).GetField("m_Parent", FLAGS).GetValue(window);
            Type type = parent.GetType();
            MethodInfo repaint = type.GetMethod("RepaintImmediately", FLAGS);
            repaint.Invoke(parent, null);
            repaint.Invoke(parent, null);
            Rect rect = (Rect)type.GetProperty("position", FLAGS).GetValue(parent);
            width = Mathf.RoundToInt(rect.width * pixelsPerPoint);
            height = Mathf.RoundToInt(rect.height * pixelsPerPoint);
            var target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            type.GetMethod("GrabPixels", FLAGS).Invoke(parent, new object[] { target, new Rect(0, 0, width, height) });
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;
            Color32[] pixels = texture.GetPixels32();
            UnityEngine.Object.DestroyImmediate(texture);
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
            return pixels;
        }

        /// <summary>Scene ビュー（左）とウィンドウ（右）を 1 枚に並べて保存する。戻り値はファイルの場所</summary>
        private static string SaveShot()
        {
            pixelsPerPoint = EditorGUIUtility.pixelsPerPoint;
            SceneView scene = GetSceneView();
            List<EditorWindow> tools = FindTools();
            int sw, sh;
            Color32[] scenePixels = Grab(scene, out sw, out sh);
            var toolPixels = new List<Color32[]>();
            var toolSizes = new List<Vector2Int>();
            int width = sw;
            int height = sh;
            foreach (EditorWindow tool in tools)
            {
                int tw, th;
                toolPixels.Add(Grab(tool, out tw, out th));
                toolSizes.Add(new Vector2Int(tw, th));
                width += GAP + tw;
                height = Mathf.Max(height, th);
            }
            var canvas = new Color32[width * height];
            var background = new Color32(20, 20, 20, 255);
            for (int i = 0; i < canvas.Length; i++) canvas[i] = background;

            Blit(scenePixels, sw, sh, canvas, width, height, 0);
            sceneRegion = new Rect(0, 0, sw, sh);
            toolWindows.Clear();
            toolRegions.Clear();
            int offset = sw;
            for (int i = 0; i < tools.Count; i++)
            {
                offset += GAP;
                Blit(toolPixels[i], toolSizes[i].x, toolSizes[i].y, canvas, width, height, offset);
                toolWindows.Add(tools[i]);
                toolRegions.Add(new Rect(offset, 0, toolSizes[i].x, toolSizes[i].y));
                offset += toolSizes[i].x;
            }

            if (lastClick.x >= 0f) DrawCross(canvas, width, height, Mathf.RoundToInt(lastClick.x), Mathf.RoundToInt(lastClick.y));

            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.SetPixels32(canvas);
            texture.Apply();
            Directory.CreateDirectory(FOLDER_SHOTS);
            shotIndex++;
            string path = Path.GetFullPath(FOLDER_SHOTS + "/" + (string.IsNullOrEmpty(run) ? "run" : run) + "_t" + task + "_" + shotIndex.ToString("0000") + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            return path.Replace('\\', '/');
        }

        private static void Blit(Color32[] source, int sw, int sh, Color32[] canvas, int width, int height, int offsetX)
        {
            for (int y = 0; y < sh; y++)
            {
                // 取り込んだ画素は上の行から、canvas（Texture2D）は下の行から並ぶ。上端をそろえて置く
                Array.Copy(source, y * sw, canvas, (height - 1 - y) * width + offsetX, sw);
            }
        }

        /// <summary>直前にクリックした所に、赤い十字を描く（x, y は画像の左上から）</summary>
        private static void DrawCross(Color32[] canvas, int width, int height, int x, int y)
        {
            var red = new Color32(255, 40, 40, 255);
            for (int d = -9; d <= 9; d++)
            {
                if (Mathf.Abs(d) < 3) continue;
                Plot(canvas, width, height, x + d, y, red);
                Plot(canvas, width, height, x, y + d, red);
            }
        }

        private static void Plot(Color32[] canvas, int width, int height, int x, int y, Color32 color)
        {
            if (x < 0 || y < 0 || x >= width || y >= height) return;
            canvas[(height - 1 - y) * width + x] = color;
        }

        // ---------- 操作を送る（本体のスレッド） ----------

        /// <summary>画像の座標から、送り先の窓と、その窓の中の位置を求める</summary>
        private static EditorWindow Target(Vector2 point, out Vector2 local)
        {
            for (int i = 0; i < toolRegions.Count; i++)
            {
                if (!toolRegions[i].Contains(point) || toolWindows[i] == null) continue;
                local = (point - toolRegions[i].position) / pixelsPerPoint;
                return toolWindows[i];
            }
            if (sceneRegion.Contains(point))
            {
                local = (point - sceneRegion.position) / pixelsPerPoint;
                return GetSceneView();
            }
            local = Vector2.zero;
            return null;
        }

        private static void Click(Vector2 point)
        {
            Vector2 local;
            EditorWindow window = Target(point, out local);
            if (window == null) throw new Exception("その位置には何もありません（画像の外か、すきま）。");
            lastClick = point;
            lastTarget = window;
            window.SendEvent(new Event { type = EventType.MouseMove, mousePosition = local });
            window.SendEvent(new Event { type = EventType.MouseDown, mousePosition = local, button = 0, clickCount = 1 });
            window.SendEvent(new Event { type = EventType.MouseUp, mousePosition = local, button = 0, clickCount = 1 });
            window.Repaint();
        }

        /// <summary>マウスを乗せるだけ（押さない）。乗せたときだけ出る表示を見るため</summary>
        private static void Hover(Vector2 point)
        {
            Vector2 local;
            EditorWindow window = Target(point, out local);
            if (window == null) throw new Exception("その位置には何もありません（画像の外か、すきま）。");
            window.SendEvent(new Event { type = EventType.MouseMove, mousePosition = local });
            window.Repaint();
        }

        private static void Drag(Vector2 from, Vector2 to)
        {
            Vector2 start;
            EditorWindow window = Target(from, out start);
            if (window == null) throw new Exception("その位置には何もありません（画像の外か、すきま）。");
            Vector2 end = start + (to - from) / pixelsPerPoint;
            lastClick = to;
            lastTarget = window;
            window.SendEvent(new Event { type = EventType.MouseMove, mousePosition = start });
            window.SendEvent(new Event { type = EventType.MouseDown, mousePosition = start, button = 0, clickCount = 1 });
            const int COUNT = 8;
            Vector2 previous = start;
            for (int i = 1; i <= COUNT; i++)
            {
                Vector2 now = Vector2.Lerp(start, end, i / (float)COUNT);
                window.SendEvent(new Event { type = EventType.MouseDrag, mousePosition = now, delta = now - previous, button = 0 });
                previous = now;
            }
            window.SendEvent(new Event { type = EventType.MouseUp, mousePosition = end, button = 0 });
            window.Repaint();
        }

        /// <summary>フォーカスのある欄の中身を、text に置き換える</summary>
        private static void TypeText(string text)
        {
            EditorWindow window = lastTarget;
            if (window == null) throw new Exception("先に、入力する欄を click してください。");
            window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.A, modifiers = EventModifiers.Control });
            window.SendEvent(new Event { type = EventType.ExecuteCommand, commandName = "SelectAll" });
            foreach (char c in text)
            {
                window.SendEvent(new Event { type = EventType.KeyDown, character = c });
            }
            window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Return, character = '\n' });
            window.Repaint();
        }

        private static void Scroll(Vector2 point, float amount)
        {
            Vector2 local;
            EditorWindow window = Target(point, out local);
            if (window == null) throw new Exception("その位置には何もありません（画像の外か、すきま）。");
            window.SendEvent(new Event { type = EventType.ScrollWheel, mousePosition = local, delta = new Vector2(0f, amount) });
            window.Repaint();
        }

        private static void MoveView(string kind, float x, float y)
        {
            SceneView view = GetSceneView();
            Vector3 pivot = view.pivot;
            Quaternion rotation = view.rotation;
            float size = view.size;
            switch (kind)
            {
                case "orbit":
                {
                    Vector3 euler = rotation.eulerAngles;
                    float pitch = euler.x > 180f ? euler.x - 360f : euler.x;
                    pitch = Mathf.Clamp(pitch + y, -89f, 89f);
                    rotation = Quaternion.Euler(pitch, euler.y + x, 0f);
                    break;
                }
                case "zoom":
                    if (x <= 0f) throw new Exception("zoom の倍率は 0 より大きくしてください（2 で 2 倍に寄る）。");
                    size = Mathf.Clamp(size / x, 0.05f, 50f);
                    break;
                case "pan":
                    pivot += rotation * new Vector3(x, y, 0f);
                    break;
                default:
                    throw new Exception("view は orbit・zoom・pan のどれかです。");
            }
            view.LookAtDirect(pivot, rotation, size);
            view.Repaint();
        }

        /// <summary>なじませる計算が動いていれば、終わるまで待つ（本体のスレッドで、計算を進めながら）</summary>
        private static void WaitIdle()
        {
            // 計算は EditorApplication.update で進むので、ここでは待てない。画面を撮る前に描き直すだけにする
            foreach (EditorWindow tool in FindTools()) tool.Repaint();
            GetSceneView().Repaint();
        }

        // ---------- 課題の準備（本体のスレッド） ----------

        private static void ResetTask(int number)
        {
            mainWindow = FindMainWindow();
            pixelsPerPoint = EditorGUIUtility.pixelsPerPoint;
            // 前面には出さない
            ShowWindow(mainWindow, SW_SHOWNOACTIVATE);
            task = number;
            SetWindowPos(mainWindow, IntPtr.Zero, OriginX, OriginY, MainWidth, MAIN_HEIGHT, SWP_NOZORDER | SWP_NOACTIVATE);

            foreach (CableGeneratorWindow window in Resources.FindObjectsOfTypeAll<CableGeneratorWindow>()) window.Close();
            // カスタマイズのウィンドウも閉じ、覚えているタブと「合う端子」、前の課題で登録した端子を消す
            foreach (CableCustomizeWindow window in Resources.FindObjectsOfTypeAll<CableCustomizeWindow>()) window.Close();
            EditorPrefs.DeleteKey("TokageWorks.CableCustomize.Tab");
            EditorPrefs.DeleteKey("TokageWorks.CableCustomize.Tag");
            if (AssetDatabase.IsValidFolder(CablePaths.CustomConnectorFolder)) AssetDatabase.DeleteAsset(CablePaths.CustomConnectorFolder);
            // 前の課題で「詳細」にしたままにならないよう、「かんたん」から始める
            EditorPrefs.SetBool("TokageWorks.CableGenerator.Detailed", false);
            // 前の課題で変えた留め具と間隔も、はじめの値に戻す
            EditorPrefs.DeleteKey("TokageWorks.CableGenerator.FastenType");
            EditorPrefs.DeleteKey("TokageWorks.CableGenerator.FastenInterval");
            EditorSceneManager.OpenScene(DemoSceneBuilder.SCENE_PATH, OpenSceneMode.Single);
            if (AssetDatabase.IsValidFolder(CableAssetBaker.DEFAULT_FOLDER)) AssetDatabase.DeleteAsset(CableAssetBaker.DEFAULT_FOLDER);
            if (Directory.Exists(CableBackup.RootFolder)) Directory.Delete(CableBackup.RootFolder, true);
            Selection.activeObject = null;
            Tools.current = Tool.Move;
            CableMaterialLibrary.Selected = CableMaterialKind.Auto;
            lastClick = new Vector2(-1f, -1f);
            menuClick = new Vector2(-1f, -1f);
            lastTarget = null;

            SceneView view = GetSceneView();
            if (!view.maximized) view.maximized = true;
            view.in2DMode = false;
            view.orthographic = false;
            view.sceneLighting = true;
            view.drawGizmos = true;
            view.showGrid = false;

            foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (root.name == DemoSceneBuilder.STAND) root.SetActive(number == 2 || number == 9);
            }
            // 見本の機材のつなぐ先に、合う端子を書く（違う端子をつないだときの知らせを試す）。シーンは保存しないので、開き直すと戻る。
            // つないだケーブルを先に作る課題（3・10・18）では、ケーブルが名前で覚えているので変えない
            if (number != 3 && number != 10 && number != 13 && number != 18)
            {
                foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                {
                    foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (!t.name.StartsWith("Port_") || t.name.Contains("[")) continue;
                        if (t.name.Contains("RCA")) t.name += " [RCA]";
                        else if (t.name.Contains("Power_Inlet")) t.name += " [IEC C13]";
                        else if (t.name.Contains("Strip_Outlet")) t.name += " [電源プラグ]";
                    }
                }
            }
            Physics.SyncTransforms();

            switch (number)
            {
                case 8:
                    // 床の電源タップと、机の上のミキサーの背面が両方見える所から
                    view.LookAtDirect(new Vector3(0.00f, 0.45f, 0.55f), Quaternion.Euler(22f, 200f, 0f), 1.30f);
                    break;
                case 2:
                case 9:
                    view.LookAtDirect(new Vector3(1.10f, 0.85f, 0.60f), Quaternion.Euler(18f, 200f, 0f), 1.25f);
                    break;
                case 4:
                    // 白い DJ コントローラーに見立てて、ミキサーの本体を白くする（シーンは保存しないので、開き直すと戻る）
                    var whiteMaterial = AssetDatabase.LoadAssetAtPath<Material>(DemoSceneBuilder.FOLDER + "/Materials/Demo_White.mat");
                    GameObject whiteMixer = GameObject.Find(DemoSceneBuilder.MIXER);
                    if (whiteMaterial != null && whiteMixer != null) whiteMixer.GetComponent<MeshRenderer>().sharedMaterial = whiteMaterial;
                    view.LookAtDirect(new Vector3(-0.10f, 0.70f, 0.20f), Quaternion.Euler(24f, 198f, 0f), 0.80f);
                    break;
                case 5:
                    // ミキサーの背面の電源の差し込み口に寄る
                    view.LookAtDirect(new Vector3(-0.26f, 0.78f, 0.13f), Quaternion.Euler(20f, 200f, 0f), 0.55f);
                    break;
                case 10:
                    // 電源タップからミキサーへの電源ケーブルなどがある所に、もう 1 本を沿わせる
                    BuildCables();
                    view.LookAtDirect(new Vector3(0.00f, 0.45f, 0.55f), Quaternion.Euler(22f, 200f, 0f), 1.30f);
                    break;
                case 3:
                    BuildCables();
                    GameObject mixer = GameObject.Find(DemoSceneBuilder.MIXER);
                    mixer.transform.position += new Vector3(-0.16f, 0f, 0f);
                    Physics.SyncTransforms();
                    view.LookAtDirect(new Vector3(-0.22f, 0.40f, 0.45f), Quaternion.Euler(27f, 200f, 0f), 0.98f);
                    break;
                case 12:
                    // つなぐ先の無い機材（スピーカー）に、つなぐ先を作ってつなぐ：机の上のミキサーと、床のスピーカーが両方見える所から
                    view.LookAtDirect(new Vector3(0.55f, 0.50f, 0.10f), Quaternion.Euler(24f, 200f, 0f), 1.55f);
                    break;
                case 13:
                    // スピーカーのつなぐ先に、ケーブルをつないだあとで名前と合う端子を付ける
                    BuildSpeakerCable();
                    view.LookAtDirect(new Vector3(0.55f, 0.50f, 0.10f), Quaternion.Euler(24f, 200f, 0f), 1.55f);
                    break;
                case 14:
                    // 登録した端子のタブを、進行役が目で確かめる（メッシュを入れた定義を用意して開く）
                    BuildSampleConnector();
                    view.LookAtDirect(new Vector3(0.55f, 0.50f, 0.10f), Quaternion.Euler(24f, 200f, 0f), 1.55f);
                    break;
                case 15:
                    // 机の脚を伝って上がり、天板の出っ張りを回り込んで机の上へ：床の電源タップ、左手前の脚、机の上の機材が見える所から
                    view.LookAtDirect(new Vector3(-0.35f, 0.42f, 0.50f), Quaternion.Euler(18f, 135f, 0f), 1.05f);
                    break;
                case 16:
                    // 束ねて留める：机の脚から天板へ留めたケーブルを 1 本用意しておき、その横にもう 1 本を束ねる
                    BuildDeskCable();
                    view.LookAtDirect(new Vector3(-0.35f, 0.42f, 0.50f), Quaternion.Euler(18f, 135f, 0f), 1.05f);
                    break;
                case 17:
                    // Collider の無い机と機材（VRChat では、乗り上げないよう細かい物に Collider を付けないことが多い）。床と壁だけに Collider がある
                    foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                    {
                        if (root.name != "Desk" && root.name != DemoSceneBuilder.MIXER && root.name != DemoSceneBuilder.PLAYER) continue;
                        foreach (Collider collider in root.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(collider);
                    }
                    Physics.SyncTransforms();
                    view.LookAtDirect(new Vector3(0.00f, 0.68f, 0.15f), Quaternion.Euler(24f, 198f, 0f), 0.80f);
                    break;
                case 18:
                    // つないだ端を、隣の差し込み口へつなぎ替える（端を動かしても、つなぐ先の位置が変わらないことを status の customPort で見る）
                    BuildCables();
                    view.LookAtDirect(new Vector3(-0.20f, 0.74f, 0.20f), Quaternion.Euler(22f, 195f, 0f), 0.55f);
                    break;
                case 11:
                    // 壁に沿ってケーブルを這わせる：床と、奥の壁の広い所が見える所から
                    view.LookAtDirect(new Vector3(2.40f, 0.75f, -1.10f), Quaternion.Euler(18f, 190f, 0f), 1.90f);
                    break;
                default:
                    view.LookAtDirect(new Vector3(0.00f, 0.68f, 0.15f), Quaternion.Euler(24f, 198f, 0f), 0.80f);
                    break;
            }

            // ウィンドウは開いた状態から始める（メニューは外から操作できないため）
            CableGeneratorWindow.Open();
            CableGeneratorWindow tool = FindTool();
            if (tool != null)
            {
                tool.position = ToolRect(0);
                tool.Repaint();
            }
            if (number == 14) CableCustomizeWindow.OpenConnectors(CableCustomizeWindow.FindDefinitions().Count > 0 ? CableCustomizeWindow.FindDefinitions()[0] : null);
            view.Repaint();
        }

        /// <summary>床の電源タップから机の脚を伝い、天板の縁を回り込んでミキサーの電源へ行くケーブルを、留めて保存しておく（課題 16）</summary>
        private static void BuildDeskCable()
        {
            var data = ScriptableObject.CreateInstance<CableData>();
            CablePresets.Find("機材の電源ケーブル").Apply(data.settings);
            data.settings.color = CableColor.Gray;
            data.settings.seed = 3;
            data.settings.environmentCollision = true;
            data.settings.useFloorPlane = false;
            data.EnsureEndpoints(new Vector3(0.34f, 0.04f, 0.95f), new Vector3(-0.26f, 0.785f, 0.13f));
            data.controlPoints[0].useDirection = true;
            data.controlPoints[0].direction = Vector3.up;
            data.controlPoints[1].useDirection = true;
            data.controlPoints[1].direction = Vector3.forward;
            data.autoLength = true;
            data.lengthSlack = 0.05f;
            const float x = -0.741f;
            var pins = new[]
            {
                CableFasten.Create(new Vector3(x, 0.105f, 0.315f), Vector3.forward, data.settings.Radius, CableFastenerType.Clip),
                CableFasten.Create(new Vector3(x, 0.60f, 0.315f), Vector3.forward, data.settings.Radius, CableFastenerType.Clip),
                CableFasten.Create(new Vector3(x, 0.718f, 0.35f), Vector3.forward, data.settings.Radius, CableFastenerType.Clip),
                CableFasten.Create(new Vector3(x, 0.74f, 0.25f), Vector3.up, data.settings.Radius, CableFastenerType.Tape),
            };
            data.controlPoints.InsertRange(1, pins);
            data.ApplyAutoLength();
            string message;
            if (!CablePipeline.Generate(data, out message)) throw new Exception("机のケーブルを用意できません: " + message);
            CablePipeline.SimulateBlocking(data);
            CableData asset;
            if (CableAssetBaker.BakeNew(data, CableAssetBaker.DEFAULT_FOLDER, "Cable_Power", out asset) == null) throw new Exception("机のケーブルを保存できません。");
            UnityEngine.Object.DestroyImmediate(data);
            Selection.activeObject = null;
        }

        /// <summary>スピーカーの背面につなぐ先を作り、ミキサーからフォーンのケーブルをつないでおく（課題 13）</summary>
        private static void BuildSpeakerCable()
        {
            GameObject speaker = GameObject.Find("Speaker");
            if (speaker == null) throw new Exception("スピーカーがありません。");
            Bounds bounds = speaker.GetComponent<Renderer>().bounds;
            // カメラのある側（+Z）の面の、上のほう
            Vector3 point = new Vector3(bounds.center.x, bounds.center.y + bounds.extents.y * 0.4f, bounds.max.z);
            Transform port = CablePort.Create(speaker.transform, point, Vector3.forward, CableConnectorType.None);
            var list = new[]
            {
                new CableConnection
                {
                    name = "Cable_Speaker",
                    fromPath = DemoSceneBuilder.MIXER + "/" + DemoSceneBuilder.PORT_MIXER_IN,
                    toPath = CableAutoRouter.GetPath(port),
                    preset = "フォーンケーブル",
                    slack = 0.25f,
                    seed = 5,
                },
            };
            CableAutoRouter.Report made = CableAutoRouter.ConnectAllReport(list, CableAssetBaker.DEFAULT_FOLDER, null, true);
            if (made.AnyFailed) throw new Exception("ケーブルを用意できません: " + made.text);
            Selection.activeObject = null;
        }

        /// <summary>メッシュを入れた端子の定義を 1 つ作っておく（課題 14）</summary>
        private static void BuildSampleConnector()
        {
            CableConnectorDefinition definition = CableCustomizeWindow.CreateDefinition();
            definition.displayName = "見本の端子";
            definition.mesh = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            definition.meshScale = 0.02f;
            definition.forwardAxis = CableConnectorAxis.PlusY;
            definition.upAxis = CableConnectorAxis.PlusZ;
            definition.cableEntry = new Vector3(0f, -1f, 0f);
            definition.seatLength = 30f;
            EditorUtility.SetDirty(definition);
            AssetDatabase.SaveAssets();
        }

        /// <summary>つなぐ先を指定した RCA ケーブルと電源ケーブルを作っておく（課題 3）</summary>
        private static void BuildCables()
        {
            var list = new[]
            {
                new CableConnection
                {
                    name = "Cable",
                    fromPath = DemoSceneBuilder.PLAYER + "/" + DemoSceneBuilder.PORT_PLAYER_OUT,
                    toPath = DemoSceneBuilder.MIXER + "/" + DemoSceneBuilder.PORT_MIXER_IN,
                    preset = "RCA ケーブル",
                    slack = 0.35f,
                    seed = 4,
                },
                new CableConnection
                {
                    name = "Cable_Power",
                    fromPath = DemoSceneBuilder.STRIP + "/" + DemoSceneBuilder.PORT_STRIP,
                    toPath = DemoSceneBuilder.MIXER + "/" + DemoSceneBuilder.PORT_MIXER_POWER,
                    preset = "機材の電源ケーブル",
                    slack = 0.25f,
                    seed = 7,
                },
            };
            CableAutoRouter.Report made = CableAutoRouter.ConnectAllReport(list, CableAssetBaker.DEFAULT_FOLDER, null, true);
            if (made.AnyFailed) throw new Exception("ケーブルを用意できません: " + made.text);
            Selection.activeObject = null;
        }

        /// <summary>成否の判定に使う、今の状態（保存済みのケーブルと、作りかけのケーブル）</summary>
        /// <summary>留める点の数と、壁（面の法線が横向き）に留めた数、いちばん低い所の高さ</summary>
        private static string DescribeFasteners(CableData data, Matrix4x4 m)
        {
            int total = 0, onWall = 0, clips = 0;
            foreach (CableControlPoint cp in data.controlPoints)
            {
                if (!CableFasten.IsValid(cp)) continue;
                total++;
                if (cp.fastener == CableFastenerType.Clip) clips++;
                if (Mathf.Abs(m.MultiplyVector(CableFasten.Normal(cp)).normalized.y) < 0.5f) onWall++;
            }
            // 机に這わせる課題の判定用に、留めた位置と面の向きも並べる
            var pins = new StringBuilder();
            foreach (CableControlPoint cp in data.controlPoints)
            {
                if (!CableFasten.IsValid(cp)) continue;
                pins.Append(" [" + (cp.fastener == CableFastenerType.Clip ? "clip " : "tape ") + m.MultiplyPoint3x4(cp.surfacePoint).ToString("F3") +
                    " n=" + m.MultiplyVector(CableFasten.Normal(cp)).normalized.ToString("F1") + "]");
            }
            return total + "(wall=" + onWall + ",clip=" + clips + ")" + pins;
        }

        /// <summary>保存したケーブルの、いちばん低い所の高さ（机をすり抜けて床に落ちていないかを見る）</summary>
        private static float LowestY(CableData data, Matrix4x4 m)
        {
            float lowest = float.PositiveInfinity;
            if (data.positions != null) foreach (Vector3 p in data.positions) lowest = Mathf.Min(lowest, m.MultiplyPoint3x4(p).y);
            return lowest;
        }

        private static string Status()
        {
            var text = new StringBuilder();
            text.AppendLine("run=" + run + " task=" + task + " steps=" + steps);
            foreach (string name in new[] { DemoSceneBuilder.PORT_PLAYER_OUT, DemoSceneBuilder.PORT_MIXER_IN, DemoSceneBuilder.PORT_MIXER_POWER, DemoSceneBuilder.PORT_STRIP })
            {
                GameObject port = GameObject.Find(name) ?? GameObject.Find(name + " [RCA]") ?? GameObject.Find(name + " [IEC C13]") ?? GameObject.Find(name + " [電源プラグ]");
                if (port != null) text.AppendLine("port " + name + " " + port.transform.position.ToString("F3"));
            }
            text.AppendLine("inlet " + DemoSceneBuilder.STAND_INLET.ToString("F3"));

            int count = 0;
            foreach (MeshFilter filter in UnityEngine.Object.FindObjectsOfType<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                string path = AssetDatabase.GetAssetPath(filter.sharedMesh);
                if (string.IsNullOrEmpty(path)) continue;
                var data = AssetDatabase.LoadAssetAtPath<CableData>(path);
                if (data == null || data.controlPoints.Count < 2) continue;
                count++;
                Matrix4x4 m = filter.transform.localToWorldMatrix;
                int wraps = 0;
                foreach (CableControlPoint cp in data.controlPoints) if (cp.wrap) wraps++;
                CableSettings cs = data.settings;
                text.AppendLine("saved " + filter.name + " type-diameter=" + data.settings.diameter.ToString("F4") +
                    " color=" + cs.color + " coil=" + cs.coil + (cs.coil ? " coilWire=" + cs.coilWireDiameter.ToString("F4") : "") +
                    " startEnd=" + DescribeEnd(cs, data.controlPoints[0], true, m) +
                    " endEnd=" + DescribeEnd(cs, data.controlPoints[data.controlPoints.Count - 1], false, m) +
                    " start=" + m.MultiplyPoint3x4(data.controlPoints[0].position).ToString("F3") +
                    " end=" + m.MultiplyPoint3x4(data.controlPoints[data.controlPoints.Count - 1].position).ToString("F3") +
                    " points=" + data.controlPoints.Count + " wraps=" + wraps +
                    " length=" + data.settings.cableLength.ToString("F2") +
                    " autoLength=" + data.autoLength + " slack=" + data.lengthSlack.ToString("F2") +
                    " penetrations=" + CountPenetrations(data, m) + " lowestY=" + LowestY(data, m).ToString("F3") +
                    " connectors=" + data.settings.startConnector + "/" + data.settings.endConnector +
                    " triple=" + cs.tripleCord + " follows=" + CountFollows(data) + " fasteners=" + DescribeFasteners(data, m) + " tape=" + cs.fastenTapeColor +
                    " from=" + data.fromPath + " to=" + data.toPath);
            }
            text.AppendLine("savedCount=" + count);
            text.AppendLine("cableColliders=" + CableProxyCollider.FindAll().Count);

            // つなぐ先（名前が Port で始まる空のオブジェクト）。作った場所と向き、名前、つないであるケーブルの数
            List<Transform> ports = CablePort.FindInScene();
            foreach (Transform port in ports)
            {
                string portPath = CableAutoRouter.GetPath(port);
                text.AppendLine("customPort " + portPath + " parent=" + (port.parent != null ? port.parent.name : "(none)") +
                    " tag=[" + CablePort.TagText(port.name) + "] pos=" + port.position.ToString("F3") +
                    " forward=" + port.forward.ToString("F2") + " up=" + port.up.ToString("F2") +
                    " cables=" + CablePort.CablesUsing(portPath).Count);
            }
            text.AppendLine("portCount=" + ports.Count);
            foreach (CableConnectorDefinition definition in CableCustomizeWindow.FindDefinitions())
            {
                text.AppendLine("definition " + AssetDatabase.GetAssetPath(definition) + " label=" + definition.Label + " usable=" + definition.IsUsable +
                    " mesh=" + (definition.mesh != null ? definition.mesh.name : "(none)") + " scale=" + definition.meshScale.ToString("F3") +
                    " forward=" + definition.forwardAxis + " up=" + definition.upAxis + " seat=" + definition.seatLength.ToString("F1"));
            }
            CableCustomizeWindow customize = FindCustomize();
            if (customize != null)
            {
                const BindingFlags CUSTOMIZE_FLAGS = BindingFlags.Instance | BindingFlags.NonPublic;
                Type type = typeof(CableCustomizeWindow);
                var selectedPort = type.GetField("selectedPort", CUSTOMIZE_FLAGS).GetValue(customize) as Transform;
                text.AppendLine("customize tab=" + type.GetField("tab", CUSTOMIZE_FLAGS).GetValue(customize) +
                    " placing=" + CableCustomizeWindow.IsPlacing + " newTag=[" + type.GetField("newTag", CUSTOMIZE_FLAGS).GetValue(customize) + "]" +
                    " selectedPort=" + (selectedPort != null ? selectedPort.name : "(none)"));
            }

            CableGeneratorWindow tool = FindTool();
            if (tool != null)
            {
                const BindingFlags FLAGS = BindingFlags.Instance | BindingFlags.NonPublic;
                object stage = typeof(CableGeneratorWindow).GetField("stage", FLAGS).GetValue(tool);
                var working = typeof(CableGeneratorWindow).GetField("working", FLAGS).GetValue(tool) as CableData;
                text.Append("window stage=" + stage);
                if (working != null)
                {
                    int wraps = 0;
                    foreach (CableControlPoint cp in working.controlPoints) if (cp.wrap) wraps++;
                    text.Append(" points=" + working.controlPoints.Count + " wraps=" + wraps + " hasShape=" + working.HasShape);
                }
                text.AppendLine();
            }
            return text.ToString();
        }

        /// <summary>ほかのケーブルに沿わせた点の数と、沿わせた相手の名前</summary>
        private static string CountFollows(CableData data)
        {
            int count = 0;
            string names = "";
            foreach (CableControlPoint cp in data.controlPoints)
            {
                if (!CableFollow.IsValid(cp)) continue;
                count++;
                names += (names.Length > 0 ? "," : "") + cp.followName;
            }
            return count + (count > 0 ? "(" + names + ")" : "");
        }

        /// <summary>保存したケーブルが Collider を突き抜けている所の数（ウィンドウの警告と同じ調べ方）。形が無ければ -1</summary>
        private static string CountPenetrations(CableData data, Matrix4x4 m)
        {
            if (!data.HasShape) return "-1";
            var world = new Vector3[data.positions.Length];
            for (int i = 0; i < world.Length; i++) world[i] = m.MultiplyPoint3x4(data.positions[i]);
            CableSettings s = data.settings;
            var hits = CablePenetrationCheck.Find(world, s,
                CableShapeInitializer.EndClearance(s, true), CableShapeInitializer.EndClearance(s, false));
            if (hits.Count == 0) return "0";
            var parts = new List<string>();
            foreach (CablePenetrationCheck.Hit hit in hits) parts.Add(hit.objectName + "@" + hit.position.ToString("F3"));
            return hits.Count + "(" + string.Join(",", parts) + ")";
        }

        /// <summary>端の向きと、L 字ならケーブルが出る向き（ワールド）</summary>
        private static string DescribeEnd(CableSettings s, CableControlPoint cp, bool isStart, Matrix4x4 m)
        {
            CableConnectorType type = s.ResolvedConnector(isStart);
            float roll = isStart ? s.startConnectorRoll : s.endConnectorRoll;
            string text = "[" + type + " useDirection=" + cp.useDirection;
            if (cp.useDirection && cp.direction.sqrMagnitude > 1e-8f)
            {
                Vector3 direction = m.MultiplyVector(cp.direction).normalized;
                text += " direction=" + direction.ToString("F2");
                if (CableConnectorBuilder.IsLShaped(type))
                {
                    Vector3 exit = CableConnectorBuilder.LExitDirection(-direction, roll);
                    text += " exit=" + exit.ToString("F2");
                }
            }
            text += " roll=" + roll.ToString("F0") + "]";
            return text;
        }

        // ---------- Windows のメニューとダイアログ（どのスレッドからでも） ----------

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

        // 分類（サブメニュー）の項目に付ける印
        private const string SUBMENU_MARK = " ▶";

        private static bool HasSubMenu(string[] items)
        {
            foreach (string item in items) if (item.Contains(SUBMENU_MARK)) return true;
            return false;
        }

        /// <summary>サブメニュー（menu）の窓が開くのを待って返す。開かなければ Zero</summary>
        private static IntPtr WaitMenuWindow(IntPtr menu)
        {
            uint self = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            var name = new StringBuilder(64);
            for (int tries = 0; tries < 40; tries++)
            {
                IntPtr found = IntPtr.Zero;
                EnumWindows((handle, param) =>
                {
                    uint pid;
                    GetWindowThreadProcessId(handle, out pid);
                    if (pid != self || !IsWindowVisible(handle)) return true;
                    name.Length = 0;
                    GetClassName(handle, name, name.Capacity);
                    if (name.ToString() != "#32768") return true;
                    if (SendMessage(handle, MN_GETHMENU, IntPtr.Zero, IntPtr.Zero) != menu) return true;
                    found = handle;
                    return false;
                }, IntPtr.Zero);
                if (found != IntPtr.Zero) return found;
                Thread.Sleep(25);
            }
            return IntPtr.Zero;
        }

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

        /// <summary>メニューの項目を「番号 名前」で返す。区切り線は飛ばす。indices は、番号からメニューの中の位置への対応</summary>
        private static string[] ReadMenu(IntPtr menu, out List<int> indices)
        {
            indices = new List<int>();
            var items = new List<string>();
            int count = GetMenuItemCount(menu);
            var text = new StringBuilder(256);
            for (int i = 0; i < count; i++)
            {
                text.Length = 0;
                GetMenuString(menu, (uint)i, text, text.Capacity, MF_BYPOSITION);
                string label = text.ToString().Replace("&", "");
                if (label.Length == 0) continue;
                uint state = GetMenuState(menu, (uint)i, MF_BYPOSITION);
                bool check = state != 0xFFFFFFFF && (state & MF_CHECKED) != 0;
                bool hasSub = GetSubMenu(menu, i) != IntPtr.Zero;
                items.Add(indices.Count + " " + label + (hasSub ? SUBMENU_MARK : "") + (check ? "（選択中）" : ""));
                indices.Add(i);
            }
            return items.ToArray();
        }

        private static DialogInfo FindDialog()
        {
            DialogInfo found = null;
            uint self = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            var name = new StringBuilder(64);
            var text = new StringBuilder(2048);
            EnumWindows((handle, param) =>
            {
                uint pid;
                GetWindowThreadProcessId(handle, out pid);
                if (pid != self || !IsWindowVisible(handle)) return true;
                name.Length = 0;
                GetClassName(handle, name, name.Capacity);
                if (name.ToString() != "#32770") return true;
                var info = new DialogInfo { window = handle };
                text.Length = 0;
                GetWindowText(handle, text, text.Capacity);
                info.title = text.ToString();
                EnumChildWindows(handle, (child, p) =>
                {
                    name.Length = 0;
                    GetClassName(child, name, name.Capacity);
                    text.Length = 0;
                    GetWindowText(child, text, text.Capacity);
                    string label = text.ToString().Replace("&", "");
                    if (label.Length == 0) return true;
                    if (name.ToString() == "Button")
                    {
                        info.labels.Add(label);
                        info.buttons.Add(child);
                    }
                    else
                    {
                        info.text += (info.text.Length > 0 ? "\n" : "") + label;
                    }
                    return true;
                }, IntPtr.Zero);
                if (info.buttons.Count == 0) return true;
                found = info;
                return false;
            }, IntPtr.Zero);
            return found;
        }

        /// <summary>開いたままのダイアログを閉じる（課題を作り直す前。最後のボタン＝たいてい「やめる」側を押す）</summary>
        private static void CloseDialogs()
        {
            for (int i = 0; i < 5; i++)
            {
                DialogInfo dialog = FindDialog();
                if (dialog == null) break;
                PostMessage(dialog.window, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                Thread.Sleep(400);
            }
            pendingMain = null;
        }

        private const uint MF_BYPOSITION = 0x0400;
        private const uint MF_CHECKED = 0x0008;
        private const uint MN_GETHMENU = 0x01E1;
        private const uint MN_SELECTITEM = 0x01E5;
        private const uint WM_KEYDOWN = 0x0100;
        private const uint WM_CLOSE = 0x0010;
        private const uint BM_CLICK = 0x00F5;
        private const int VK_RETURN = 0x0D;
        private const int VK_ESCAPE = 0x1B;
        private const int SW_SHOWNOACTIVATE = 4;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;

        private delegate bool EnumWindowsProc(IntPtr handle, IntPtr param);

        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern IntPtr GetMenu(IntPtr window);
        [DllImport("user32.dll")] private static extern int GetMenuItemCount(IntPtr menu);
        [DllImport("user32.dll")] private static extern IntPtr GetSubMenu(IntPtr menu, int position);
        [DllImport("user32.dll")] private static extern uint GetMenuState(IntPtr menu, uint item, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetMenuString(IntPtr menu, uint item, StringBuilder text, int max, uint flags);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr param);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr param);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int max);
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    }
}
#endif
