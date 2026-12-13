#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 記録してある値（Golden/characterization.txt、「名前 タブ 値」の行）と比べるための補助。
    /// 環境変数 CABLE_GOLDEN_RECORD=1 を付けてテストを回すと、比べる代わりに今の値を記録する
    /// （書き直した記録は、差分を見てからコミットする）。
    /// </summary>
    public static class CableGolden
    {
        private const string TESTS_ASMDEF_NAME = "TokageWorks.CableGenerator.Editor.Tests";
        private const string GOLDEN_FILE = "Golden/characterization.txt";

        private static readonly Dictionary<string, string> recorded = new Dictionary<string, string>();
        private static Dictionary<string, string> golden;

        public static bool Recording => Environment.GetEnvironmentVariable("CABLE_GOLDEN_RECORD") == "1";

        /// <summary>テストのフォルダ（テスト用 asmdef のある所）</summary>
        public static string TestsFolder
        {
            get
            {
                foreach (string guid in AssetDatabase.FindAssets(TESTS_ASMDEF_NAME + " t:asmdef"))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (Path.GetFileNameWithoutExtension(path) != TESTS_ASMDEF_NAME) continue;
                    return Path.GetDirectoryName(path).Replace('\\', '/');
                }
                throw new InvalidOperationException("テスト用の asmdef が見つからない: " + TESTS_ASMDEF_NAME);
            }
        }

        private static string GoldenPath => TestsFolder + "/" + GOLDEN_FILE;

        private static Dictionary<string, string> Load()
        {
            if (golden != null) return golden;
            golden = new Dictionary<string, string>();
            string path = GoldenPath;
            if (!File.Exists(path)) return golden;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                int tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                golden[line.Substring(0, tab)] = line.Substring(tab + 1);
            }
            return golden;
        }

        /// <summary>記録と比べる。記録するモードのときは、比べずに覚える</summary>
        public static void Check(string key, string actual)
        {
            if (Recording)
            {
                recorded[key] = actual;
                return;
            }
            string expected;
            Assert.IsTrue(Load().TryGetValue(key, out expected), "記録が無い: " + key + "（CABLE_GOLDEN_RECORD=1 で記録する）");
            Assert.AreEqual(expected, actual, "記録と違う: " + key);
        }

        /// <summary>記録にある名前のうち、prefix で始まるもの（prefix が空なら、ほかのどの prefix にも当たらないもの）</summary>
        public static IEnumerable<string> Keys()
        {
            return Load().Keys;
        }

        /// <summary>覚えた値を書き出す（テストのクラスの OneTimeTearDown から呼ぶ）。前からある行は残し、同じ名前の行は置き換える</summary>
        public static void Flush()
        {
            if (!Recording || recorded.Count == 0) return;
            golden = null;
            var all = new Dictionary<string, string>(Load());
            foreach (var pair in recorded) all[pair.Key] = pair.Value;
            var keys = new List<string>(all.Keys);
            keys.Sort(StringComparer.Ordinal);
            var text = new StringBuilder();
            foreach (string key in keys) text.Append(key).Append('\t').Append(all[key]).Append('\n');
            string path = GoldenPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
            golden = null;
        }

        // ---- 指紋 ----

        /// <summary>0.1 mm の位で丸めた値（境界や長さの表示用）</summary>
        public static string Milli(float meters)
        {
            return (Mathf.Round(meters * 10000f) / 10f).ToString("0.0", CultureInfo.InvariantCulture);
        }

        // FNV-1a（64 bit）。値は scale 倍して整数に丸めてから混ぜる（最後の桁の揺れで変わらないように）
        private const ulong FNV_OFFSET = 14695981039346656037UL;
        private const ulong FNV_PRIME = 1099511628211UL;

        private static ulong Mix(ulong hash, int value)
        {
            unchecked
            {
                for (int i = 0; i < 4; i++)
                {
                    hash ^= (byte)(value >> (i * 8));
                    hash *= FNV_PRIME;
                }
                return hash;
            }
        }

        public static string Hash(Vector3[] values, float scale)
        {
            ulong hash = FNV_OFFSET;
            if (values != null)
            {
                foreach (Vector3 v in values)
                {
                    hash = Mix(hash, Mathf.RoundToInt(v.x * scale));
                    hash = Mix(hash, Mathf.RoundToInt(v.y * scale));
                    hash = Mix(hash, Mathf.RoundToInt(v.z * scale));
                }
            }
            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }

        public static string Hash(Vector2[] values, float scale)
        {
            ulong hash = FNV_OFFSET;
            foreach (Vector2 v in values)
            {
                hash = Mix(hash, Mathf.RoundToInt(v.x * scale));
                hash = Mix(hash, Mathf.RoundToInt(v.y * scale));
            }
            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }

        public static string Hash(int[] values)
        {
            ulong hash = FNV_OFFSET;
            foreach (int v in values) hash = Mix(hash, v);
            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }

        public static string Hash(string text)
        {
            ulong hash = FNV_OFFSET;
            foreach (char c in text) hash = Mix(hash, c);
            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }

        /// <summary>メッシュの指紋（頂点数、三角形の数、サブメッシュ、境界、頂点・法線・UV・三角形のハッシュ）</summary>
        public static string MeshFingerprint(Mesh mesh)
        {
            var text = new StringBuilder();
            Bounds b = mesh.bounds;
            text.Append("v=").Append(mesh.vertexCount);
            text.Append(" sub=").Append(mesh.subMeshCount);
            for (int s = 0; s < mesh.subMeshCount; s++) text.Append(s == 0 ? " idx=" : "/").Append(mesh.GetIndexCount(s));
            text.Append(" bc=").Append(Milli(b.center.x)).Append(',').Append(Milli(b.center.y)).Append(',').Append(Milli(b.center.z));
            text.Append(" bs=").Append(Milli(b.size.x)).Append(',').Append(Milli(b.size.y)).Append(',').Append(Milli(b.size.z));
            text.Append(" pos=").Append(Hash(mesh.vertices, 1e5f));
            text.Append(" nrm=").Append(Hash(mesh.normals, 1e3f));
            text.Append(" uv=").Append(Hash(mesh.uv, 1e4f));
            text.Append(" tri=").Append(Hash(mesh.triangles));
            return text.ToString();
        }
    }
}
#endif
