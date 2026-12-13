#if UNITY_EDITOR
using System;
using System.Diagnostics;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 生成 → シミュレーション → メッシュ化をまとめて呼ぶ窓口。
    /// ウィンドウ・テスト・スクリプトのどこからでも同じ手順で使えるようにしている。
    /// </summary>
    public static class CablePipeline
    {
        /// <summary>初期形状を作って data に入れる。作れなければ false（message に理由）。</summary>
        public static bool Generate(CableData data, out string message)
        {
            bool isNote;
            return Generate(data, out message, out isNote);
        }

        /// <param name="isNote">message が、対処の要らない案内のとき true</param>
        public static bool Generate(CableData data, out string message, out bool isNote)
        {
            data.settings.Validate();
            var ground = CableCollisionSolver.CreateGroundSampler(data.settings);
            var result = CableShapeInitializer.Generate(data.settings, data.controlPoints, ground, CableCollisionSolver.CreateObstacleTest(data.settings));
            message = result.warning;
            isNote = result.warningIsNote;
            if (result.positions == null)
            {
                data.ClearShape();
                return false;
            }
            data.initialPositions = result.positions;
            data.positions = (Vector3[])result.positions.Clone();
            data.anchorPinned = result.pinned;
            data.userPinned = new bool[result.positions.Length];
            data.shapeEdited = false;
            return true;
        }

        /// <summary>初期形状へ戻す</summary>
        public static void ResetShape(CableData data)
        {
            if (data.initialPositions == null) return;
            data.positions = (Vector3[])data.initialPositions.Clone();
        }

        /// <summary>今の形状から解き始めるソルバーを作る（使い終わったら Dispose する）</summary>
        /// <param name="self">編集中のケーブル自身（GameObject か保存先の CableData）。ほかのケーブルとの衝突の相手から外す</param>
        public static CableSimulationSolver CreateSolver(CableData data, UnityEngine.Object self = null)
        {
            if (!data.HasShape) return null;
            int n = data.positions.Length;
            var pinned = new bool[n];
            for (int i = 0; i < n; i++) pinned[i] = data.IsPinned(i);
            // 「ケーブル同士の衝突」が ON なら、シーンのほかの保存したケーブルにも当たる（あとから引いたほうが上に乗る）
            CableNeighbors neighbors = data.settings.selfCollision ? CableNeighbors.Collect(data.positions, data.settings, self) : null;
            return new CableSimulationSolver(data.settings, data.positions, pinned, data.initialPositions, CableFasten.Any(data.controlPoints), neighbors);
        }

        /// <summary>止まるまで一気に解く（テストやスクリプト用）。戻り値は進めたステップ数。</summary>
        public static int SimulateBlocking(CableData data, int maxSteps = -1, UnityEngine.Object self = null)
        {
            var solver = CreateSolver(data, self);
            if (solver == null) return 0;
            try
            {
                int limit = maxSteps > 0 ? maxSteps : data.settings.maxSteps;
                while (!solver.Finished && solver.StepCount < limit) solver.Step();
                data.positions = (Vector3[])solver.Pos.Clone();
                return solver.StepCount;
            }
            finally
            {
                solver.Dispose();
            }
        }

        /// <summary>今の形状からメッシュを作る（座標は data.positions のまま）</summary>
        public static Mesh BuildMesh(CableData data, Mesh reuse, bool forBake, out CableMeshStats stats)
        {
            stats = new CableMeshStats();
            if (!data.HasShape) return reuse;
            CableMeshOptions options = data.settings.ToMeshOptions();
            options.generateUv2 = forBake && data.settings.generateLightmapUv;
            // L字の端子は、向き指定を使っている端だけ、機材へ挿す向き（向きの逆）を渡す
            options.startInsertAxis = InsertAxisFor(data, true);
            options.endInsertAxis = InsertAxisFor(data, false);
            options.fasteners = FastenerPlacements(data);
            return CableMeshBuilder.Build(data.positions, data.positions.Length, options, reuse, out stats);
        }

        /// <summary>留める点から、留め具を置く場所を作る（形と同じ座標系）。留める点が無ければ null</summary>
        private static CableFastenerPlacement[] FastenerPlacements(CableData data)
        {
            if (!CableFasten.Any(data.controlPoints)) return null;
            var list = new System.Collections.Generic.List<CableFastenerPlacement>();
            float radius = data.settings.Radius;
            for (int i = 1; i < data.controlPoints.Count - 1; i++)
            {
                CableControlPoint cp = data.controlPoints[i];
                if (!CableFasten.IsValid(cp)) continue;
                Vector3 normal = CableFasten.Normal(cp);
                list.Add(new CableFastenerPlacement
                {
                    type = cp.fastener,
                    surfacePoint = CableFasten.HoldPoint(data.controlPoints, i, data.settings) - normal * radius,
                    normal = normal,
                    direction = CableFasten.Direction(data.controlPoints, i, data.settings),
                    cover = cp.fastenCover,
                    coverRadius = cp.fastenCoverRadius,
                    coverHalfWidth = cp.fastenCoverHalfWidth,
                });
            }
            return list.ToArray();
        }

        /// <summary>L字の端子で、向き指定を使っている端の、機材へ挿す向き。それ以外はゼロ</summary>
        private static Vector3 InsertAxisFor(CableData data, bool isStart)
        {
            if (!CableConnectorBuilder.IsLShaped(data.settings.ResolvedConnector(isStart))) return Vector3.zero;
            if (!CableShapeInitializer.DirectionUsed(data.settings, data.controlPoints, isStart)) return Vector3.zero;
            CableControlPoint cp = isStart ? data.controlPoints[0] : data.controlPoints[data.controlPoints.Count - 1];
            return -cp.direction.normalized;
        }

        private static readonly System.Collections.Generic.List<Material> customMaterials = new System.Collections.Generic.List<Material>();

        /// <summary>
        /// メッシュに合わせたマテリアルの並び。端子がなければ [ケーブル]。
        /// 同梱の端子があれば 2 つ目に端子のマテリアル、そのあとに登録した端子のマテリアルが続く
        /// （CableMeshBuilder.GetConnectorLayout と同じ並び）。
        /// </summary>
        public static Material[] GetMaterials(CableData data, Mesh mesh)
        {
            CableSettings s = data.settings;
            // ツールのマテリアルは設定の色のものに取り替える（独自のマテリアルはそのまま）
            Material cable = CableMaterialLibrary.ResolveCable(data.material, s.color);
            if (mesh == null || mesh.subMeshCount < 2) return new[] { cable };
            // 留め具は、同梱の端子と同じ枠に入る
            bool hasFastener = CableFasten.Any(data.controlPoints);
            if (s.TripleCordActive)
            {
                int cordSubmeshes, connectorSubmeshes;
                CableMeshBuilder.GetTripleLayout(s.HasConnector || hasFastener, out cordSubmeshes, out connectorSubmeshes);
                if (mesh.subMeshCount == cordSubmeshes + connectorSubmeshes) return GetTripleMaterials(data, cable, cordSubmeshes, connectorSubmeshes);
            }
            bool hasBuiltin;
            CableMeshBuilder.GetConnectorLayout(s.startConnector, s.startCustomConnector, s.endConnector, s.endCustomConnector,
                out hasBuiltin, customMaterials);
            if (hasFastener) hasBuiltin = true;
            // 並びがメッシュと合わないとき（登録した端子の定義を消した、古いメッシュ、など）は、前と同じ [ケーブル, 端子] から始める
            if (1 + (hasBuiltin ? 1 : 0) + customMaterials.Count != mesh.subMeshCount)
            {
                hasBuiltin = true;
                customMaterials.Clear();
            }
            return GetMaterials(data, cable, hasBuiltin, mesh.subMeshCount);
        }

        private static readonly CableColor[] TRIPLE_BODY_COLORS = { CableColor.Yellow, CableColor.White, CableColor.Red };
        private static readonly CableConnectorColor[] TRIPLE_RING_COLORS = { CableConnectorColor.Yellow, CableConnectorColor.White, CableConnectorColor.Red };

        /// <summary>3 本並びのマテリアル。[線（ケーブルの色）, 端子（胴も帯も黄・白・赤）]（CableMeshBuilder.GetTripleLayout と同じ並び）</summary>
        private static Material[] GetTripleMaterials(CableData data, Material cable, int cordSubmeshes, int connectorSubmeshes)
        {
            CableSettings s = data.settings;
            var result = new Material[cordSubmeshes + connectorSubmeshes];
            for (int i = 0; i < cordSubmeshes; i++) result[i] = cable;
            for (int i = 0; i < connectorSubmeshes; i++)
            {
                result[cordSubmeshes + i] = CableMaterialLibrary.ResolveConnector(data.connectorMaterial, TRIPLE_RING_COLORS[i], TRIPLE_BODY_COLORS[i]);
            }
            return result;
        }

        /// <summary>[ケーブル, 同梱の端子, 登録した端子…] を count 個に並べる（customMaterials は呼ぶ前に埋めておく）</summary>
        private static Material[] GetMaterials(CableData data, Material cable, bool hasBuiltin, int count)
        {
            CableSettings s = data.settings;
            // 同梱の端子のマテリアル。登録した端子でマテリアルが空の所にも使う。要らないときは作らない
            Material connector = null;
            if (hasBuiltin || customMaterials.Contains(null))
            {
                connector = CableMaterialLibrary.ResolveConnector(data.connectorMaterial, s.EffectiveRingColor, s.color);
            }
            if (connector == null) connector = cable;

            var result = new Material[count];
            int index = 0;
            result[index++] = cable;
            if (hasBuiltin && index < result.Length) result[index++] = connector;
            for (int i = 0; i < customMaterials.Count && index < result.Length; i++)
            {
                result[index++] = customMaterials[i] != null ? customMaterials[i] : connector;
            }
            while (index < result.Length) result[index++] = connector;
            return result;
        }
    }

    /// <summary>
    /// シミュレーションを EditorApplication.update で少しずつ進める。
    /// 1 回の更新で使う時間を区切るので、エディターが固まらない。
    /// </summary>
    public class CableSimulationRunner
    {
        // 1 回の更新で使う時間 (ms)
        private const long BUDGET_MS = 12;

        public bool IsRunning { get; private set; }
        public CableSimulationSolver Solver { get; private set; }
        // 形が進むたびに呼ぶ
        public event Action Updated;
        // 止まったとき（収束・打ち切り・手動停止）に呼ぶ
        public event Action Finished;

        private readonly Stopwatch stopwatch = new Stopwatch();

        public void Start(CableSimulationSolver solver)
        {
            Stop();
            if (solver == null) return;
            Solver = solver;
            IsRunning = true;
            EditorApplication.update += OnUpdate;
        }

        public void Stop()
        {
            if (!IsRunning) return;
            IsRunning = false;
            EditorApplication.update -= OnUpdate;
            if (Updated != null) Updated();
            if (Finished != null) Finished();
            if (Solver != null) Solver.Dispose();
            Solver = null;
        }

        private void OnUpdate()
        {
            if (!IsRunning || Solver == null) return;
            stopwatch.Restart();
            do
            {
                Solver.Step();
            }
            while (!Solver.Finished && stopwatch.ElapsedMilliseconds < BUDGET_MS);

            if (Solver.Finished) Stop();
            else if (Updated != null) Updated();
        }
    }
}
#endif
