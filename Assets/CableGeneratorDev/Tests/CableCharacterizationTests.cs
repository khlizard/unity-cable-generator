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
    /// 生成結果の特性テスト。プリセット・置き方・端子・巻きつけ・留める・束ねるで、形とメッシュの「指紋」を取り、
    /// 記録してある値（Golden/characterization.txt）と比べる。コードの整理で生成結果が変わっていないことを確かめるためのもの。
    ///
    /// 生成の中身をわざと変えたときは、環境変数 CABLE_GOLDEN_RECORD=1 を付けてテストを回すと、記録を書き直す
    /// （書き直した記録は、差分を見てからコミットする）。
    /// </summary>
    public class CableCharacterizationTests
    {
        private const string GOLDEN_FOLDER = "Golden";
        private const string GOLDEN_FILE = "characterization.txt";
        // なじませは、形の違いが出るところまでで止める（最後まで解くと時間がかかる）
        private const int SIMULATION_STEPS = 150;

        private static readonly Dictionary<string, string> recorded = new Dictionary<string, string>();
        private static Dictionary<string, string> golden;

        private static bool Recording => Environment.GetEnvironmentVariable("CABLE_GOLDEN_RECORD") == "1";

        private static string GoldenPath
        {
            get
            {
                // テストのフォルダは、テスト用 asmdef の場所から探す（CableTestCases と同じ探し方）
                string testScenes = CableTestCases.TestScenesFolder;
                foreach (string guid in AssetDatabase.FindAssets("TokageWorks.CableGenerator.Editor.Tests t:asmdef"))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (Path.GetFileNameWithoutExtension(path) != "TokageWorks.CableGenerator.Editor.Tests") continue;
                    return Path.GetDirectoryName(path).Replace('\\', '/') + "/" + GOLDEN_FOLDER + "/" + GOLDEN_FILE;
                }
                return testScenes + "/" + GOLDEN_FILE;
            }
        }

        private static Dictionary<string, string> Golden
        {
            get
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
        }

        [OneTimeTearDown]
        public void WriteGolden()
        {
            if (!Recording || recorded.Count == 0) return;
            string path = GoldenPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var keys = new List<string>(recorded.Keys);
            keys.Sort(StringComparer.Ordinal);
            var text = new StringBuilder();
            foreach (string key in keys) text.Append(key).Append('\t').Append(recorded[key]).Append('\n');
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        }

        // ---- 調べる場面 ----

        public static IEnumerable<string> Cases()
        {
            for (int i = 0; i < CablePresets.TYPES.Length; i++) yield return "type:" + i.ToString("00");
            for (int i = 0; i < CablePresets.STYLES.Length; i++) yield return "style:" + i;
            foreach (CableConnectorType type in Enum.GetValues(typeof(CableConnectorType)))
            {
                if (type == CableConnectorType.None || type == CableConnectorType.Custom) continue;
                yield return "connector:" + type;
            }
            foreach (CableColor color in Enum.GetValues(typeof(CableColor))) yield return "color:" + color;
            foreach (string id in new[] { "A", "B", "C", "D", "F" }) yield return "case:" + id;
            yield return "wrap";
            yield return "waypoints";
            yield return "fasten:floor";
            yield return "fasten:corner";
            yield return "bundle";
        }

        [TestCaseSource(nameof(Cases))]
        public void GeneratedShapeAndMesh_StayTheSame(string key)
        {
            string actual = Fingerprint(key);
            if (Recording)
            {
                recorded[key] = actual;
                return;
            }
            string expected;
            Assert.IsTrue(Golden.TryGetValue(key, out expected), "記録が無い: " + key + "（CABLE_GOLDEN_RECORD=1 で記録する）");
            Assert.AreEqual(expected, actual, "生成結果が変わった: " + key);
        }

        // 場面の数が減っていないこと（プリセットや端子を足したのに、記録を足し忘れていないこと）
        [Test]
        public void Golden_HasNoStaleEntries()
        {
            if (Recording) return;
            var keys = new HashSet<string>(Cases());
            foreach (string key in Golden.Keys) Assert.IsTrue(keys.Contains(key), "記録にあるが、場面に無い: " + key);
        }

        private static CableData NewData(int seed)
        {
            var data = ScriptableObject.CreateInstance<CableData>();
            data.hideFlags = HideFlags.DontSave;
            data.settings.seed = seed;
            return data;
        }

        /// <summary>シーンの Collider に左右されないよう、床の面だけにする</summary>
        private static void FloorOnly(CableData data)
        {
            data.settings.environmentCollision = false;
            data.settings.useFloorPlane = true;
            data.settings.floorHeight = 0f;
        }

        private static void Ends(CableData data, Vector3 start, Vector3 end)
        {
            float r = data.settings.Radius;
            data.EnsureEndpoints(start + Vector3.up * r, end + Vector3.up * r);
            data.autoLength = true;
        }

        private static CableData Build(string key)
        {
            string[] parts = key.Split(':');
            string kind = parts[0];
            string arg = parts.Length > 1 ? parts[1] : "";
            CableData data;
            switch (kind)
            {
                case "type":
                    data = NewData(11);
                    CablePresets.TYPES[int.Parse(arg, CultureInfo.InvariantCulture)].Apply(data.settings);
                    FloorOnly(data);
                    Ends(data, Vector3.zero, new Vector3(1.4f, 0f, 0.35f));
                    return data;
                case "style":
                    data = NewData(12);
                    CablePresets.STYLES[int.Parse(arg, CultureInfo.InvariantCulture)].Apply(data.settings);
                    FloorOnly(data);
                    Ends(data, Vector3.zero, new Vector3(1.2f, 0f, 0f));
                    data.autoLength = false;
                    data.settings.cableLength = 3f;
                    return data;
                case "connector":
                    data = NewData(13);
                    var type = (CableConnectorType)Enum.Parse(typeof(CableConnectorType), arg);
                    data.settings.startConnector = type;
                    data.settings.endConnector = type;
                    FloorOnly(data);
                    Ends(data, Vector3.zero, new Vector3(0.9f, 0f, 0.2f));
                    data.controlPoints[0].useDirection = true;
                    data.controlPoints[0].direction = Vector3.right;
                    return data;
                case "color":
                    data = NewData(14);
                    data.settings.color = (CableColor)Enum.Parse(typeof(CableColor), arg);
                    data.settings.startConnector = CableConnectorType.Phone;
                    FloorOnly(data);
                    Ends(data, Vector3.zero, new Vector3(0.8f, 0f, 0f));
                    return data;
                case "case":
                    data = CableTestCases.Create(arg, 5);
                    data.hideFlags = HideFlags.DontSave;
                    FloorOnly(data);
                    return data;
                case "wrap":
                    data = NewData(15);
                    FloorOnly(data);
                    Ends(data, new Vector3(-0.6f, 0f, 0.3f), new Vector3(0.6f, 0f, 0.3f));
                    data.autoLength = false;
                    data.settings.cableLength = 6f;
                    CableSceneHandles.AddWrap(data, new Vector3(0f, 0.2f, 0f), new Vector3(0f, 1.4f, 0f), 0.03f);
                    return data;
                case "waypoints":
                    data = NewData(16);
                    FloorOnly(data);
                    Ends(data, Vector3.zero, new Vector3(2f, 0f, 0f));
                    data.controlPoints.Insert(1, new CableControlPoint { position = new Vector3(0.7f, data.settings.Radius, 0.6f), pinned = false });
                    data.controlPoints.Insert(2, new CableControlPoint { position = new Vector3(1.3f, data.settings.Radius, -0.4f), pinned = true });
                    return data;
                case "fasten":
                    data = NewData(17);
                    FloorOnly(data);
                    if (arg == "floor")
                    {
                        Ends(data, Vector3.zero, new Vector3(2f, 0f, 0.1f));
                        foreach (float x in new[] { 0.5f, 1f, 1.5f }) Fasten(data, new Vector3(x, 0f, 0f), Vector3.up, CableFastenerType.Tape);
                    }
                    else
                    {
                        // 床を進み、角を曲がってから、壁（x=2 の面）を上がる
                        Ends(data, Vector3.zero, new Vector3(2f, 1.2f, 1f));
                        Fasten(data, new Vector3(0.8f, 0f, 0f), Vector3.up, CableFastenerType.Tape);
                        Fasten(data, new Vector3(0.8f, 0f, 1f), Vector3.up, CableFastenerType.Tape);
                        Fasten(data, new Vector3(1.6f, 0f, 1f), Vector3.up, CableFastenerType.Tape);
                        Fasten(data, new Vector3(2f, 0.4f, 1f), Vector3.left, CableFastenerType.Clip);
                        Fasten(data, new Vector3(2f, 0.9f, 1f), Vector3.left, CableFastenerType.Clip);
                    }
                    data.lengthSlack = 0.05f;
                    return data;
                case "bundle":
                {
                    CableData leader = NewData(18);
                    FloorOnly(leader);
                    Ends(leader, new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f));
                    foreach (float x in new[] { -0.5f, 0f, 0.5f }) Fasten(leader, new Vector3(x, 0f, 0f), Vector3.up, CableFastenerType.Clip);
                    data = NewData(19);
                    FloorOnly(data);
                    Ends(data, new Vector3(-1f, 0f, 0.3f), new Vector3(1f, 0f, 0.3f));
                    float r = leader.settings.Radius;
                    var occupied = new List<CableBundle.Occupied>();
                    CableBundle.CollectOccupied(leader.controlPoints, Matrix4x4.identity, leader.settings, occupied);
                    List<CableControlPoint> pins;
                    string error;
                    bool ok = CableBundle.TryBuild(leader.controlPoints, Matrix4x4.identity, leader.settings, r, data.settings.Radius,
                        data.controlPoints[0].position, data.controlPoints[data.controlPoints.Count - 1].position, occupied, null, out pins, out error);
                    UnityEngine.Object.DestroyImmediate(leader);
                    Assert.IsTrue(ok, error);
                    data.controlPoints.InsertRange(1, pins);
                    data.lengthSlack = 0.05f;
                    return data;
                }
                default:
                    throw new ArgumentException("未知の場面: " + key);
            }
        }

        private static void Fasten(CableData data, Vector3 surfacePoint, Vector3 normal, CableFastenerType type)
        {
            data.controlPoints.Insert(data.controlPoints.Count - 1, CableFasten.Create(surfacePoint, normal, data.settings.Radius, type));
        }

        // ---- 指紋 ----

        private static string Fingerprint(string key)
        {
            CableData data = Build(key);
            Mesh mesh = null;
            try
            {
                // 長さを自動で決める場面は、ウィンドウと同じく、生成の前に長さを決める
                data.ApplyAutoLength();
                string message;
                if (!CablePipeline.Generate(data, out message)) return "生成できない";
                var text = new StringBuilder();
                text.Append("n=").Append(data.positions.Length);
                text.Append(" len=").Append(Milli(data.settings.cableLength));
                text.Append(" gen=").Append(Hash(data.positions, 1e5f));
                int pinned = 0;
                for (int i = 0; i < data.positions.Length; i++) if (data.IsPinned(i)) pinned++;
                text.Append(" pin=").Append(pinned);

                CablePipeline.SimulateBlocking(data, SIMULATION_STEPS);
                text.Append(" sim=").Append(Hash(data.positions, 1e5f));

                CableMeshStats stats;
                mesh = CablePipeline.BuildMesh(data, null, false, out stats);
                Bounds b = mesh.bounds;
                text.Append(" v=").Append(mesh.vertexCount);
                text.Append(" t=").Append(stats.triangleCount);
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
            finally
            {
                if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh);
                UnityEngine.Object.DestroyImmediate(data);
            }
        }

        /// <summary>0.1 mm の位で丸めた値（境界や長さの表示用）</summary>
        private static string Milli(float meters)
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

        private static string Hash(Vector3[] values, float scale)
        {
            ulong hash = FNV_OFFSET;
            foreach (Vector3 v in values)
            {
                hash = Mix(hash, Mathf.RoundToInt(v.x * scale));
                hash = Mix(hash, Mathf.RoundToInt(v.y * scale));
                hash = Mix(hash, Mathf.RoundToInt(v.z * scale));
            }
            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }

        private static string Hash(Vector2[] values, float scale)
        {
            ulong hash = FNV_OFFSET;
            foreach (Vector2 v in values)
            {
                hash = Mix(hash, Mathf.RoundToInt(v.x * scale));
                hash = Mix(hash, Mathf.RoundToInt(v.y * scale));
            }
            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }

        private static string Hash(int[] values)
        {
            ulong hash = FNV_OFFSET;
            foreach (int v in values) hash = Mix(hash, v);
            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }
    }
}
#endif
