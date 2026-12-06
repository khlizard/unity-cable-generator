#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// マニュアルに載せる「最初の画面」の写真を撮る。カーソルもキーも動かさない。
    /// 使い方：Unity.exe -projectPath . -executeMethod TokageWorks.ManualShots.Run
    /// 出力：recordings/manual-shots/win_home.png（窓の全体。余白はあとで切る）。撮り終わると Unity を閉じる。
    /// </summary>
    public static class ManualShots
    {
        private const string TEST_SCENE = "Assets/CableGeneratorDev/TestScenes/CableTestCases.unity";
        private const string BACKUP_ASSET = "Assets/CableGeneratorDev/TestScenes/Cables/CaseA.asset";
        private const string OUT_FOLDER = "recordings/manual-shots";
        private const float WIDTH = 430f;
        private const float HEIGHT = 254f;
        // ウィンドウが描き終わるまで待つ回数
        private const int WAIT_TICKS = 60;

        private static int ticks;

        public static void Run()
        {
            ticks = 0;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            ticks++;
            try
            {
                if (ticks == 5)
                {
                    foreach (CableGeneratorWindow old in Resources.FindObjectsOfTypeAll<CableGeneratorWindow>()) old.Close();
                    EditorSceneManager.OpenScene(TEST_SCENE, OpenSceneMode.Single);
                    CableMaterialLibrary.Selected = CableMaterialKind.Auto;
                    // 「直前の保存」の行も写るよう、控えを 1 つ作っておく
                    CableBackup.Begin("上書き保存: CaseA");
                    CableBackup.Add(AssetDatabase.LoadAssetAtPath<CableData>(BACKUP_ASSET));
                    var window = ScriptableObject.CreateInstance<CableGeneratorWindow>();
                    window.titleContent = new GUIContent("Cable Generator");
                    window.Show();
                    window.position = new Rect(200f, 200f, WIDTH, HEIGHT);
                }
                if (ticks < WAIT_TICKS) return;

                EditorApplication.update -= Tick;
                CableGeneratorWindow[] windows = Resources.FindObjectsOfTypeAll<CableGeneratorWindow>();
                if (windows.Length == 0) throw new Exception("ウィンドウがありません。");
                Directory.CreateDirectory(OUT_FOLDER);
                string size = Grab(windows[0], OUT_FOLDER + "/win_home.png");
                File.WriteAllText(OUT_FOLDER + "/done.txt", size);
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                EditorApplication.update -= Tick;
                Directory.CreateDirectory(OUT_FOLDER);
                File.WriteAllText(OUT_FOLDER + "/error.txt", e.ToString());
                EditorApplication.Exit(1);
            }
        }

        /// <summary>ウィンドウの見た目を、画面に出ている状態のまま取り込む（ほかの窓の下にあってもよい）</summary>
        private static string Grab(EditorWindow window, string path)
        {
            const BindingFlags FLAGS = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            object parent = typeof(EditorWindow).GetField("m_Parent", FLAGS).GetValue(window);
            Type type = parent.GetType();
            MethodInfo repaint = null;
            MethodInfo grab = null;
            for (Type t = type; t != null; t = t.BaseType)
            {
                if (repaint == null) repaint = t.GetMethod("RepaintImmediately", FLAGS);
                if (grab == null) grab = t.GetMethod("GrabPixels", FLAGS);
            }
            repaint.Invoke(parent, null);
            var screen = (Rect)type.GetProperty("screenPosition", FLAGS).GetValue(parent);
            int width = Mathf.RoundToInt(screen.width);
            int height = Mathf.RoundToInt(screen.height);

            var target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
            grab.Invoke(parent, new object[] { target, new Rect(0f, 0f, width, height) });
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
            texture.Apply();
            RenderTexture.active = previous;

            // 取り込んだ絵は上下が逆
            Color32[] pixels = texture.GetPixels32();
            var flipped = new Color32[pixels.Length];
            for (int y = 0; y < height; y++) Array.Copy(pixels, y * width, flipped, (height - 1 - y) * width, width);
            texture.SetPixels32(flipped);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());

            UnityEngine.Object.DestroyImmediate(texture);
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
            return width + "x" + height;
        }
    }
}
#endif
