#if UNITY_EDITOR
using System;
using System.Diagnostics;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// テストシーン（TestScenes/CableTestCases.unity）で Case A〜F を作るための補助。
    /// 生成 → シミュレーション → 表示までを 1 回で行い、数値も返す。
    /// </summary>
    public static class CableTestCases
    {
        public const string CABLE_ROOT = "Cables";
        // テストシーン用のケーブルの保存先（テストシーンのフォルダの中の Cables）
        public static string BAKE_FOLDER => TestScenesFolder + "/Cables";

        private const string TESTS_ASMDEF_NAME = "TokageWorks.CableGenerator.Editor.Tests";
        private const string TEST_SCENES_NAME = "TestScenes";

        /// <summary>
        /// テストシーンのフォルダ。テストとテストシーンは配布物に入れないので、ツールのフォルダからではなく、
        /// テスト用 asmdef の場所から上へたどって探す。
        /// </summary>
        public static string TestScenesFolder
        {
            get
            {
                foreach (string guid in AssetDatabase.FindAssets(TESTS_ASMDEF_NAME + " t:asmdef"))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (System.IO.Path.GetFileNameWithoutExtension(path) != TESTS_ASMDEF_NAME) continue;
                    string folder = System.IO.Path.GetDirectoryName(path);
                    // 開発中は <ツール>/Editor/Tests、公開用リポジトリでは <開発用フォルダ>/Tests に置く
                    for (int i = 0; i < 3 && !string.IsNullOrEmpty(folder); i++)
                    {
                        folder = System.IO.Path.GetDirectoryName(folder);
                        if (string.IsNullOrEmpty(folder)) break;
                        string candidate = folder.Replace('\\', '/') + "/" + TEST_SCENES_NAME;
                        if (AssetDatabase.IsValidFolder(candidate)) return candidate;
                    }
                }
                return CablePaths.Root + "/" + TEST_SCENES_NAME;
            }
        }

        /// <summary>ケースごとの設定を作る（シーンの床は y=0、机の天板は y=0.75）</summary>
        public static CableData Create(string id, int seed)
        {
            var data = ScriptableObject.CreateInstance<CableData>();
            CableSettings s = data.settings;
            s.seed = seed;
            float r = s.Radius;
            switch (id)
            {
                case "A": // 床に置いた延長ケーブル: 3m の間に 5m
                    s.cableLength = 5f;
                    Add(data, new Vector3(0f, r, 0f), true);
                    Add(data, new Vector3(3f, r, 0f), true);
                    break;
                case "B": // 大きな余長: 1m の間に 5m
                    s.cableLength = 5f;
                    s.loopAmount = 0.6f;
                    Add(data, new Vector3(0f, r, -2f), true);
                    Add(data, new Vector3(1f, r, -2f), true);
                    break;
                case "C": // 机の上の機材から床の電源タップへ
                    s.cableLength = 4f;
                    // 机の天板は z=-4.85〜-4.15。始点はミキサーの手前の面、ガイドは机の縁を越えた先の床
                    Add(data, new Vector3(0.6f, 0.79f, -4.3f), true);
                    Add(data, new Vector3(0.75f, r, -3.9f), false);
                    Add(data, new Vector3(1.74f, 0.02f, -3.6f), true);
                    data.controlPoints[0].useDirection = true;
                    data.controlPoints[0].direction = Vector3.forward;
                    data.controlPoints[2].useDirection = true;
                    data.controlPoints[2].direction = Vector3.left;
                    break;
                case "D": // 巻き癖のあるケーブル
                    s.cableLength = 6f;
                    s.loopAmount = 0.85f;
                    s.curlStrength = 0.7f;
                    s.meanderStrength = 0.35f;
                    s.spreadWidth = 0.45f;
                    Add(data, new Vector3(0f, r, 2f), true);
                    Add(data, new Vector3(1.5f, r, 2f), true);
                    break;
                case "F": // 机の上の機材どうしを RCA ケーブルでつなぐ（デッキの背面 → ミキサーの背面）
                    s.cableLength = 0.62f;
                    s.diameter = 0.005f;
                    s.segmentLength = 0.014f;
                    s.bendStiffness = 0.3f;
                    s.loopAmount = 0f;
                    s.meanderStrength = 0.4f;
                    s.meanderWavelength = 0.3f;
                    s.spreadWidth = 0.05f;
                    s.startConnector = CableConnectorType.Rca;
                    s.endConnector = CableConnectorType.Rca;
                    s.connectorColor = CableConnectorColor.Red;
                    Add(data, new Vector3(0.2f, 0.785f, -4.7f), true);
                    Add(data, new Vector3(0.375f, 0.7525f, -4.79f), false);
                    Add(data, new Vector3(0.55f, 0.79f, -4.69f), true);
                    data.controlPoints[0].useDirection = true;
                    data.controlPoints[0].direction = Vector3.back;
                    data.controlPoints[2].useDirection = true;
                    data.controlPoints[2].direction = Vector3.back;
                    break;
                case "E": // 長さ不足
                    s.cableLength = 2f;
                    Add(data, new Vector3(4.5f, r, 0f), true);
                    Add(data, new Vector3(7.5f, r, 0f), true);
                    break;
                default:
                    throw new ArgumentException("未知のケース: " + id);
            }
            data.material = CableAssetBaker.GetDefaultMaterial();
            return data;
        }

        private static void Add(CableData data, Vector3 position, bool pinned)
        {
            data.controlPoints.Add(new CableControlPoint { position = position, pinned = pinned });
        }

        /// <summary>ケースを作ってシーンに仮表示する（保存しない）。simulate が false なら初期形状のまま。</summary>
        public static string Build(string id, int seed, bool simulate)
        {
            CableData data = Create(id, seed);
            return Show(id, data, simulate);
        }

        /// <summary>渡したデータで生成・表示し、数値を文字列で返す</summary>
        public static string Show(string id, CableData data, bool simulate)
        {
            string name = "Case" + id;
            RemoveExisting(name);
            var watch = Stopwatch.StartNew();
            string message;
            if (!CablePipeline.Generate(data, out message))
            {
                return $"{name}: 生成できない → {message}";
            }
            long generateMs = watch.ElapsedMilliseconds;
            watch.Restart();
            int steps = simulate ? CablePipeline.SimulateBlocking(data) : 0;
            long simulateMs = watch.ElapsedMilliseconds;

            CableMeshStats stats;
            Mesh mesh = CablePipeline.BuildMesh(data, null, false, out stats);
            mesh.hideFlags = HideFlags.DontSave;
            var go = new GameObject(name);
            go.hideFlags = HideFlags.DontSave;
            GameObject root = GameObject.Find(CABLE_ROOT);
            if (root != null) go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = CablePipeline.GetMaterials(data, mesh);

            return $"{name}: {Measure(data)} verts={stats.vertexCount} tris={stats.triangleCount} " +
                   $"steps={steps} gen={generateMs}ms sim={simulateMs}ms msg={message}";
        }

        /// <summary>ケースを作って Bake する（アセットとして保存し、シーンに置く）</summary>
        public static string Bake(string id, int seed)
        {
            CableData data = Create(id, seed);
            string name = "Case" + id;
            RemoveExisting(name);
            string message;
            if (!CablePipeline.Generate(data, out message)) return $"{name}: 生成できない → {message}";
            CablePipeline.SimulateBlocking(data);
            CableData asset;
            GameObject go = CableAssetBaker.BakeNew(data, BAKE_FOLDER, name, out asset);
            if (go == null) return name + ": Bake できない";
            GameObject root = GameObject.Find(CABLE_ROOT);
            if (root != null) go.transform.SetParent(root.transform, true);
            return $"{name}: {Measure(data)} → {AssetDatabase.GetAssetPath(asset)}";
        }

        /// <summary>形状の数値（長さ、高さの範囲、自己衝突の最短距離、交差の数）</summary>
        public static string Measure(CableData data)
        {
            Vector3[] p = data.positions;
            float segLen = data.settings.cableLength / (p.Length - 1);
            int skip = Mathf.Max(2, Mathf.CeilToInt(2.5f * data.settings.diameter / segLen));
            float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
            foreach (Vector3 q in p)
            {
                minY = Mathf.Min(minY, q.y);
                maxY = Mathf.Max(maxY, q.y);
            }
            int crossings = 0;
            for (int j = skip + 1; j < p.Length - 1; j++)
            {
                for (int i = 0; i < j - skip; i++)
                {
                    float ta, tb;
                    if (CableMath.SegmentsIntersectXZ(p[i], p[i + 1], p[j], p[j + 1], out ta, out tb)) crossings++;
                }
            }
            float minDistance = CableSelfCollision.MinSegmentDistance(p, p.Length, skip);
            // いちばんきつい曲がりの半径（3 点の外接円）
            float minRadius = float.PositiveInfinity;
            for (int i = 1; i < p.Length - 1; i++)
            {
                float a = Vector3.Distance(p[i - 1], p[i]);
                float b = Vector3.Distance(p[i], p[i + 1]);
                float c = Vector3.Distance(p[i - 1], p[i + 1]);
                float area = Vector3.Cross(p[i] - p[i - 1], p[i + 1] - p[i - 1]).magnitude * 0.5f;
                if (area > 1e-10f) minRadius = Mathf.Min(minRadius, a * b * c / (4f * area));
            }
            // 粒子単位のジグザグ: 曲がる向き（上から見て）が隣どうしで入れ替わり、どちらも 1.5 度以上ある箇所の数
            int zigzag = 0;
            float previousTurn = 0f;
            for (int i = 1; i < p.Length - 1; i++)
            {
                Vector3 u = p[i] - p[i - 1];
                Vector3 v = p[i + 1] - p[i];
                float turn = Mathf.Atan2(u.z * v.x - u.x * v.z, u.x * v.x + u.z * v.z) * Mathf.Rad2Deg;
                if (Mathf.Abs(turn) > 1.5f && Mathf.Abs(previousTurn) > 1.5f && turn * previousTurn < 0f) zigzag++;
                previousTurn = turn;
            }
            return $"zigzag={zigzag} " +
                   $"len={CableMath.PolylineLength(p, p.Length):0.000}/{data.settings.cableLength:0.00} n={p.Length} " +
                   $"y=[{minY * 1000f:0.0},{maxY * 1000f:0.0}]mm selfMin={minDistance * 1000f:0.00}mm (d={data.settings.diameter * 1000f:0.0}) " +
                   $"cross={crossings} minBendR={minRadius * 1000f:0.0}mm";
        }

        private static void RemoveExisting(string name)
        {
            GameObject root = GameObject.Find(CABLE_ROOT);
            if (root == null) return;
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = root.transform.GetChild(i);
                if (child.name == name || child.name.StartsWith(name + " ")) UnityEngine.Object.DestroyImmediate(child.gameObject);
            }
        }
    }
}
#endif
