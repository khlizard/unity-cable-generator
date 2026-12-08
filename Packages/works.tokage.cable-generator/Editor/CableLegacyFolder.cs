#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;

namespace TokageWorks
{
    /// <summary>
    /// 1.0.0 の既定の保存先（Assets/GeneratedCables）にあるケーブルを、今の保存先（Assets/CableGenerator/Cables）へ移す。
    /// ウィンドウを開いたときに呼ぶ。AssetDatabase.MoveAsset で移すので GUID は変わらず、シーンからの参照はそのまま。
    /// </summary>
    public static class CableLegacyFolder
    {
        /// <summary>1.0.0 の保存先にケーブルがあれば移す。移したら、知らせる文を返す。何もしなければ null</summary>
        public static string Migrate()
        {
            return Migrate(CablePaths.LEGACY_BAKE_FOLDER, CablePaths.DEFAULT_BAKE_FOLDER);
        }

        /// <summary>
        /// フォルダ from の中身を to へ移す。from にケーブルのアセットが 1 つも無ければ、同じ名前の別のフォルダとみなして触らない。
        /// to に同じ名前のものがあれば、それは移さずに from に残す。
        /// </summary>
        public static string Migrate(string from, string to)
        {
            from = from.Replace('\\', '/').TrimEnd('/');
            to = to.Replace('\\', '/').TrimEnd('/');
            if (!AssetDatabase.IsValidFolder(from)) return null;
            string[] cableGuids = AssetDatabase.FindAssets("t:" + nameof(CableData), new[] { from });
            if (cableGuids.Length == 0) return null;

            var skipped = new List<string>();
            if (!AssetDatabase.IsValidFolder(to))
            {
                // 移す先が無ければ、フォルダごと移す
                string parent = Path.GetDirectoryName(to).Replace('\\', '/');
                if (!CableAssetBaker.EnsureFolder(parent)) return null;
                string error = AssetDatabase.MoveAsset(from, to);
                if (!string.IsNullOrEmpty(error)) return $"{from} を {to} へ移せませんでした：{error}";
            }
            else
            {
                // 移す先があれば、直下のものを 1 つずつ移す
                foreach (string entry in Directory.GetFileSystemEntries(from).OrderBy(e => e))
                {
                    if (entry.EndsWith(".meta")) continue;
                    string name = Path.GetFileName(entry);
                    string source = from + "/" + name;
                    string target = to + "/" + name;
                    if (File.Exists(target) || Directory.Exists(target))
                    {
                        skipped.Add(name);
                        continue;
                    }
                    string error = AssetDatabase.MoveAsset(source, target);
                    if (!string.IsNullOrEmpty(error)) skipped.Add(name);
                }
                if (!Directory.GetFileSystemEntries(from).Any(e => !e.EndsWith(".meta"))) AssetDatabase.DeleteAsset(from);
            }

            CableBackup.RenamePaths(from, to);

            int moved = cableGuids.Count(guid => AssetDatabase.GUIDToAssetPath(guid).StartsWith(to + "/"));
            string message = $"前の版の保存先 {from} のケーブルを、{to} へ移しました（{moved} 個）。";
            if (skipped.Count > 0)
            {
                message += $" 同じ名前があったので移していないもの：{string.Join("、", skipped)}（{from} に残しています）。";
            }
            return message;
        }
    }
}
#endif
