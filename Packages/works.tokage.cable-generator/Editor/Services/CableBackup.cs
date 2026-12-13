#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ケーブルのアセットを上書きする前に、ファイルを Library の下へ控えとして複製し、あとで戻せるようにする。
    /// 上書きはその場でディスクに保存するので、Undo では戻らない。巨大なシーンでは Undo 自体が重いので、ファイルで戻す。
    /// 控えは「直前の 1 回ぶん」だけ持つ（上書き保存 1 回、または作り直し 1 回でまとめて上書きした全部）。
    /// </summary>
    public static class CableBackup
    {
        private const string DEFAULT_ROOT = "Library/TokageWorks/CableBackup";
        private static string root = DEFAULT_ROOT;
        private static string MANIFEST => root + "/manifest.json";

        /// <summary>控えを置くフォルダ。テストが本物の控えを壊さないよう、一時的に差し替えるためのもの。null で既定に戻る</summary>
        public static string RootFolder
        {
            get { return root; }
            set { root = string.IsNullOrEmpty(value) ? DEFAULT_ROOT : value; }
        }

        [Serializable]
        private class Manifest
        {
            public string label;
            public string time;
            public List<string> assetPaths = new List<string>();
            public List<string> files = new List<string>();
        }

        /// <summary>控えから戻したあとに呼ばれる（ウィンドウが読み直すため）</summary>
        public static event Action Restored;

        /// <summary>新しい控えを始める（前の控えは捨てる）。label は、取り消すときに見せる説明</summary>
        public static void Begin(string label)
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);
            Write(new Manifest { label = label, time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") });
        }

        /// <summary>上書きする前のアセットファイルを控えに加える。同じアセットは最初の 1 回だけ（いちばん古い状態を残す）</summary>
        public static bool Add(CableData asset)
        {
            string path = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            Manifest manifest = Read();
            if (manifest == null)
            {
                Begin(L.T("上書き"));
                manifest = Read();
            }
            if (manifest.assetPaths.Contains(path)) return true;
            string file = manifest.files.Count.ToString("000") + ".asset";
            File.Copy(path, root + "/" + file, true);
            manifest.assetPaths.Add(path);
            manifest.files.Add(file);
            Write(manifest);
            return true;
        }

        /// <summary>戻せる控えがあるか</summary>
        public static bool HasBackup
        {
            get
            {
                Manifest manifest = Read();
                return manifest != null && manifest.assetPaths.Count > 0;
            }
        }

        /// <summary>控えの説明（何を、いつ、何本）。なければ null</summary>
        public static string Describe()
        {
            Manifest manifest = Read();
            if (manifest == null || manifest.assetPaths.Count == 0) return null;
            return L.F("{0}（{1}、{2} 本）", manifest.label, manifest.time, manifest.assetPaths.Count);
        }

        /// <summary>
        /// 控えのファイルを元の場所へ戻して読み直す。戻したら控えは消す。1 本 1 行で返す。
        /// シーンのオブジェクトは変えない（メッシュは同じアセットの中にあるので、参照はそのまま生きる）。
        /// </summary>
        public static string RestoreLast()
        {
            Manifest manifest = Read();
            if (manifest == null || manifest.assetPaths.Count == 0) return L.T("戻せる控えがありません。");
            var sb = new StringBuilder();
            for (int i = 0; i < manifest.assetPaths.Count; i++)
            {
                string path = manifest.assetPaths[i];
                string file = root + "/" + manifest.files[i];
                if (!File.Exists(file))
                {
                    sb.AppendLine(L.F("{0}: 控えのファイルがありません", path));
                    continue;
                }
                if (!File.Exists(path))
                {
                    // アセットごと消されている。戻すと別の GUID になり、シーンの参照は戻らないので触らない
                    sb.AppendLine(L.F("{0}: 元のアセットがないので戻しません", path));
                    continue;
                }
                File.Copy(file, path, true);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                sb.AppendLine(L.F("{0}: 戻した", path));
            }
            Directory.Delete(root, true);
            if (Restored != null) Restored();
            SceneView.RepaintAll();
            return sb.ToString();
        }

        /// <summary>
        /// フォルダ from を to へ移したあとに呼ぶ。控えが覚えている元のパスのうち、from の下のものを to の下へ書き換える
        /// （書き換えないと、取り消すときに「元のアセットがない」とみなして戻さない）
        /// </summary>
        public static void RenamePaths(string from, string to)
        {
            Manifest manifest = Read();
            if (manifest == null) return;
            string prefix = from.TrimEnd('/') + "/";
            string replacement = to.TrimEnd('/') + "/";
            bool changed = false;
            for (int i = 0; i < manifest.assetPaths.Count; i++)
            {
                string path = manifest.assetPaths[i];
                if (!path.StartsWith(prefix)) continue;
                string moved = replacement + path.Substring(prefix.Length);
                // 同じ名前があって移さなかったものは、元の場所のままにする
                if (File.Exists(path) || !File.Exists(moved)) continue;
                manifest.assetPaths[i] = moved;
                changed = true;
            }
            if (changed) Write(manifest);
        }

        private static Manifest Read()
        {
            if (!File.Exists(MANIFEST)) return null;
            try
            {
                return JsonUtility.FromJson<Manifest>(File.ReadAllText(MANIFEST));
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void Write(Manifest manifest)
        {
            File.WriteAllText(MANIFEST, JsonUtility.ToJson(manifest, true));
        }
    }
}
#endif
