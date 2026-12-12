#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>留める点（テープやクリップで面に留めた所）の EditMode テスト</summary>
    public class CableFastenTests
    {
        private static CableData CreateData(Vector3 start, Vector3 end, int seed)
        {
            var data = ScriptableObject.CreateInstance<CableData>();
            data.settings.seed = seed;
            data.settings.environmentCollision = false;
            data.settings.useFloorPlane = true;
            data.settings.floorHeight = 0f;
            float r = data.settings.Radius;
            data.EnsureEndpoints(start + Vector3.up * r, end + Vector3.up * r);
            data.autoLength = true;
            return data;
        }

        /// <summary>終点の手前に、留める点を足す</summary>
        private static CableControlPoint AddFastener(CableData data, Vector3 surfacePoint, Vector3 normal)
        {
            var cp = new CableControlPoint
            {
                position = surfacePoint + normal * data.settings.Radius,
                pinned = true,
                surfaceNormal = normal,
                surfacePoint = surfacePoint,
                fastener = CableFastenerType.Tape,
            };
            data.controlPoints.Insert(data.controlPoints.Count - 1, cp);
            return cp;
        }

        /// <summary>固定されていない粒子の並び（両端の固定された粒子の番号）を、始点側から順に返す</summary>
        private static List<Vector2Int> FreeRuns(CableData data)
        {
            var runs = new List<Vector2Int>();
            int n = data.positions.Length;
            int from = -1;
            for (int i = 0; i < n; i++)
            {
                if (data.anchorPinned[i])
                {
                    if (from >= 0 && i - from > 1) runs.Add(new Vector2Int(from, i));
                    from = i;
                }
            }
            return runs;
        }

        [Test]
        public void Fastener_NumbersAndNames_StayAsSaved()
        {
            Assert.AreEqual(0, (int)CableFastenerType.None);
            Assert.AreEqual(1, (int)CableFastenerType.Tape);
            Assert.AreEqual(2, (int)CableFastenerType.Clip);
            Assert.AreEqual(0, (int)CableFastenerColor.White);
            Assert.AreEqual(1, (int)CableFastenerColor.Black);
            Assert.AreEqual(2, (int)CableFastenerColor.Silver);
            Assert.AreEqual(CableFastenerType.None, new CableControlPoint().fastener, "既定では留めない");
        }

        [Test]
        public void Fasten_Path_LiesOnSurface_AlongLongerLeg()
        {
            CableData data = CreateData(Vector3.zero, new Vector3(2f, 0f, 0.1f), 1);
            try
            {
                // 始点から 1.5 m まっすぐ進んだ所に留める。終点は、そこから斜めに 0.5 m ほど先
                AddFastener(data, new Vector3(1.5f, 0f, 0f), Vector3.up);
                Vector3 d = CableFasten.Direction(data.controlPoints, 1);
                Assert.Greater(Vector3.Dot(d, Vector3.right), 0.999f, "長いほうの直線の向き");
                List<Vector3> path = CableFasten.BuildPath(data.controlPoints, 1, data.settings, 0f, 0f);
                Assert.AreEqual(2, path.Count);
                float r = data.settings.Radius;
                foreach (Vector3 p in path) Assert.AreEqual(r, p.y, 1e-5f, "面から半径ぶん");
                float want = Mathf.Max(data.settings.fastenTapeWidth, data.settings.diameter * 4f);
                Assert.AreEqual(want, Vector3.Distance(path[0], path[1]), 1e-5f);
                Assert.That(Vector3.Distance((path[0] + path[1]) * 0.5f, data.controlPoints[1].position), Is.LessThan(1e-5f), "留める点が真ん中");

                // 向きを指定すれば、それを面に沿わせて使う
                data.controlPoints[1].fastenDirection = new Vector3(0f, 0.5f, 1f);
                Assert.Greater(Vector3.Dot(CableFasten.Direction(data.controlPoints, 1), Vector3.forward), 0.999f);
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Fasten_PointIsCopiedTransformedAndReversed()
        {
            CableData data = CreateData(Vector3.zero, new Vector3(2f, 0f, 0f), 1);
            var copy = ScriptableObject.CreateInstance<CableData>();
            try
            {
                CableControlPoint cp = AddFastener(data, new Vector3(1f, 0f, 0f), Vector3.up);
                cp.fastener = CableFastenerType.Clip;
                cp.fastenDirection = Vector3.right;
                data.settings.fastenSlack = 0.02f;
                data.CopyTo(copy);
                Assert.AreEqual(CableFastenerType.Clip, copy.controlPoints[1].fastener);
                Assert.AreEqual(0.02f, copy.settings.fastenSlack, 1e-6f);

                copy.TransformAll(Matrix4x4.Rotate(Quaternion.Euler(0f, 90f, 0f)));
                Assert.That(Vector3.Distance(copy.controlPoints[1].fastenDirection, Vector3.back), Is.LessThan(1e-4f), "向きも一緒に回る");
                Assert.That(Vector3.Distance(copy.controlPoints[1].surfaceNormal, Vector3.up), Is.LessThan(1e-4f));

                data.ReverseEnds();
                Assert.AreEqual(CableFastenerType.Clip, data.controlPoints[1].fastener);
                Assert.That(Vector3.Distance(data.controlPoints[1].fastenDirection, Vector3.left), Is.LessThan(1e-5f), "進む向きが逆になる");
            }
            finally
            {
                Object.DestroyImmediate(data);
                Object.DestroyImmediate(copy);
            }
        }

        [Test]
        public void Fasten_Generate_PinsTape_AndSimulationKeepsIt()
        {
            CableData data = CreateData(Vector3.zero, new Vector3(3f, 0f, 0.4f), 3);
            try
            {
                for (int i = 1; i <= 5; i++) AddFastener(data, new Vector3(i * 0.5f, 0f, 0f), Vector3.up);
                data.ApplyAutoLength();
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                Assert.AreEqual(data.settings.SegmentCount + 1, data.positions.Length, "粒子の数は全長から決まる数のまま");

                // 留めた所ごとに、固定された粒子が 2 つ以上まっすぐ並ぶ
                float r = data.settings.Radius;
                var pinnedBefore = new List<Vector3>();
                for (int i = 0; i < data.positions.Length; i++)
                {
                    if (data.anchorPinned[i]) pinnedBefore.Add(data.positions[i]);
                }
                for (int k = 1; k <= 5; k++)
                {
                    int near = 0;
                    for (int i = 0; i < data.positions.Length; i++)
                    {
                        if (!data.anchorPinned[i]) continue;
                        Vector3 p = data.positions[i];
                        if (Mathf.Abs(p.x - k * 0.5f) < 0.05f && Mathf.Abs(p.z) < 1e-4f && Mathf.Abs(p.y - r) < 1e-4f) near++;
                    }
                    Assert.GreaterOrEqual(near, 2, $"留める点 {k} の固定された粒子");
                }

                CablePipeline.SimulateBlocking(data);
                int at = 0;
                for (int i = 0; i < data.positions.Length; i++)
                {
                    if (!data.anchorPinned[i]) continue;
                    Assert.That(Vector3.Distance(pinnedBefore[at], data.positions[i]), Is.LessThan(1e-5f), "留めた所は、なじませても動かない");
                    at++;
                }
                // 留めた点と点の間は、ほぼまっすぐのまま（横へのふくらみは数 cm まで）
                foreach (Vector2Int run in FreeRuns(data))
                {
                    if (data.positions[run.x].x < 0.4f || data.positions[run.y].x > 2.6f) continue;
                    for (int i = run.x; i <= run.y; i++) Assert.Less(Mathf.Abs(data.positions[i].z), 0.06f, "留めた間は横へ大きく出ない");
                }
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Fasten_TautSpans_HaveTheSameSlack()
        {
            // 間隔をわざと半端にして、粒子の数の丸めで余りがばらつかないことを確かめる
            float[] xs = { 0.5f, 0.93f, 1.47f, 1.9f, 2.56f, 3.01f };
            CableData data = CreateData(Vector3.zero, new Vector3(3.5f, 0f, 0.3f), 5);
            try
            {
                foreach (float x in xs) AddFastener(data, new Vector3(x, 0f, 0f), Vector3.up);
                data.ApplyAutoLength();
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                float rest = data.settings.cableLength / (data.positions.Length - 1);
                List<Vector2Int> runs = FreeRuns(data);
                Assert.AreEqual(xs.Length + 1, runs.Count, "端の 2 区間と、留めた間の 5 区間");
                for (int k = 1; k < runs.Count - 1; k++)
                {
                    float chord = Vector3.Distance(data.positions[runs[k].x], data.positions[runs[k].y]);
                    float slack = (runs[k].y - runs[k].x) * rest / chord - 1f;
                    Assert.AreEqual(data.settings.fastenSlack, slack, 0.001f, $"留めた間 {k} の余り");
                }
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Fasten_AutoLength_PutsSlackOnlyOutsideFasteners()
        {
            CableData data = CreateData(Vector3.zero, new Vector3(4f, 0f, 0f), 1);
            try
            {
                for (int i = 1; i <= 7; i++) AddFastener(data, new Vector3(i * 0.5f, 0f, 0f), Vector3.up);
                data.lengthSlack = 0.2f;
                float tight = CableShapeInitializer.AutoLength(data.settings, data.controlPoints, 0f);
                float loose = CableShapeInitializer.AutoLength(data.settings, data.controlPoints, 0.2f);
                // たるみが効くのは、両端の、留めていない区間（合わせて 1 m 弱）だけ
                Assert.Less(loose - tight, 0.2f * 1.0f + 1e-3f);
                Assert.Greater(loose - tight, 0.2f * 0.8f);
                // 留める点が無ければ、今までどおり全体に効く
                CableData plain = CreateData(Vector3.zero, new Vector3(4f, 0f, 0f), 1);
                float a = CableShapeInitializer.AutoLength(plain.settings, plain.controlPoints, 0f);
                float b = CableShapeInitializer.AutoLength(plain.settings, plain.controlPoints, 0.2f);
                Assert.AreEqual(4f * 0.2f, b - a, 0.02f);
                Object.DestroyImmediate(plain);
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Fasten_OnWall_SagsBetweenClips_NotToTheFloor()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(1.5f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(6f, 1f, 4f);
            // 表の面が z = 0 で +Z を向く壁
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(1.5f, 1f, -0.5f);
            wall.transform.localScale = new Vector3(6f, 2f, 1f);
            CableData data = CreateData(new Vector3(0f, 0f, 0.3f), new Vector3(3f, 0f, 0.3f), 7);
            try
            {
                Physics.SyncTransforms();
                data.settings.environmentCollision = true;
                data.settings.useFloorPlane = false;
                for (int i = 1; i <= 5; i++) AddFastener(data, new Vector3(i * 0.5f, 1f, 0f), Vector3.forward);
                data.ApplyAutoLength();
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                CablePipeline.SimulateBlocking(data);

                float r = data.settings.Radius;
                float lowest = float.PositiveInfinity;
                for (int i = 0; i < data.positions.Length; i++)
                {
                    Vector3 p = data.positions[i];
                    Assert.Greater(p.z, r - 0.002f, "壁の中へ入らない");
                    Assert.Greater(p.y, r - 0.002f, "床の下へ入らない");
                    if (p.x > 0.5f && p.x < 2.5f) lowest = Mathf.Min(lowest, p.y);
                }
                // 余り 0.03 %・50 cm 間隔なら、垂れは 6 mm ほど（重さで伸びて、それより大きく垂れない）
                Assert.Greater(lowest, 1f - 0.009f, "留めた間は少し垂れるだけ（設定した余りより大きく垂れない）");
                Assert.Less(lowest, 0.999f, "留めた間は、重さで少し垂れる");
            }
            finally
            {
                Object.DestroyImmediate(data);
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(wall);
            }
        }

        // 壁のすぐ下の床に端を下ろしても、ケーブルが壁の中へ入らない（壁際に下ろすのはふつうの置き方）
        [Test]
        public void Fasten_OnWall_EndsRightBelowTheWall_DoNotGoIntoTheWall()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(1.5f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(8f, 1f, 4f);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(1.5f, 1f, -0.5f);
            wall.transform.localScale = new Vector3(8f, 2f, 1f);
            try
            {
                Physics.SyncTransforms();
                var report = new System.Text.StringBuilder();
                int bad = 0;
                foreach (float z in new[] { 0.02f, 0.05f, 0.10f, 0.20f })
                foreach (float dx in new[] { 0f, 0.3f })
                {
                    CableData data = CreateData(new Vector3(0f - dx, 0.004f, z), new Vector3(3f + dx, 0.004f, z), 7);
                    try
                    {
                        CablePresets.Find("電源ケーブル（標準）").Apply(data.settings);
                        data.settings.environmentCollision = true;
                        data.settings.useFloorPlane = false;
                        data.controlPoints[0].surfaceNormal = Vector3.up;
                        data.controlPoints[0].surfacePoint = new Vector3(0f - dx, 0f, z);
                        data.controlPoints[data.controlPoints.Count - 1].surfaceNormal = Vector3.up;
                        data.controlPoints[data.controlPoints.Count - 1].surfacePoint = new Vector3(3f + dx, 0f, z);
                        for (int i = 0; i <= 6; i++) AddFastener(data, new Vector3(i * 0.5f, 0.88f, 0f), Vector3.forward);
                        data.ApplyAutoLength();
                        string message;
                        Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                        CablePipeline.SimulateBlocking(data);
                        CableSettings s = data.settings;
                        var hits = CablePenetrationCheck.Find(data.positions, s, CableShapeInitializer.EndClearance(s, true), CableShapeInitializer.EndClearance(s, false));
                        float minZ = float.PositiveInfinity;
                        foreach (Vector3 p in data.positions) minZ = Mathf.Min(minZ, p.z);
                        report.AppendLine($"z={z} dx={dx} hits={hits.Count} minZ={minZ:0.0000} r={s.Radius:0.0000}");
                        bad += hits.Count;
                    }
                    finally
                    {
                        Object.DestroyImmediate(data);
                    }
                }
                Assert.AreEqual(0, bad, report.ToString());
            }
            finally
            {
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(wall);
            }
        }

        // まっすぐ留めた所の長さを数字で変える：始まりは動かず、終わりとその先が同じだけずれる。面の外へは出ない
        [Test]
        public void Fasten_SetRunLength_MovesTheEndAndWhatFollows_AndStaysOnTheSurface()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(2f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(8f, 1f, 6f);
            CableData data = CreateData(new Vector3(-0.3f, 0f, 0f), new Vector3(1f, 0f, 1.2f), 3);
            try
            {
                Physics.SyncTransforms();
                CableSettings s = data.settings;
                s.environmentCollision = true;
                s.useFloorPlane = false;
                AddFastener(data, new Vector3(0f, 0f, 0f), Vector3.up);
                AddFastener(data, new Vector3(0.5f, 0f, 0f), Vector3.up);
                AddFastener(data, new Vector3(1f, 0f, 0f), Vector3.up);
                AddFastener(data, new Vector3(1f, 0f, 0.8f), Vector3.up);
                CableFasten.SurfaceProbe probe = (Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 normal) =>
                {
                    RaycastHit hit;
                    bool found = Physics.Raycast(from, direction, out hit, distance);
                    point = hit.point;
                    normal = hit.normal;
                    return found;
                };
                var cps = data.controlPoints;
                Vector3 endBefore = cps[cps.Count - 1].position;

                Assert.IsTrue(CableFasten.SetRunLength(cps, 1, 3, 2f, s, probe));
                Assert.AreEqual(0f, CableFasten.SurfacePoint(cps[1], s.Radius).x, 1e-3f, "始まりは動かない");
                Assert.AreEqual(1f, CableFasten.SurfacePoint(cps[2], s.Radius).x, 1e-3f, "間の点は同じ割合で並ぶ");
                Assert.AreEqual(2f, CableFasten.SurfacePoint(cps[3], s.Radius).x, 1e-3f, "終わりが 2 m の所へ動く");
                Assert.AreEqual(2f, CableFasten.SurfacePoint(cps[4], s.Radius).x, 1e-3f, "その先の留める点も同じだけずれる");
                Assert.AreEqual(0.8f, CableFasten.SurfacePoint(cps[4], s.Radius).z, 1e-3f);
                Assert.AreEqual(s.Radius, cps[3].position.y, 1e-3f, "面の上に乗っている");
                Assert.AreEqual(endBefore, cps[cps.Count - 1].position, "終点は動かさない");

                // 床の外へ出る長さにはしない（何も変えない）
                Assert.IsFalse(CableFasten.SetRunLength(cps, 1, 3, 50f, s, probe));
                Assert.AreEqual(2f, CableFasten.SurfacePoint(cps[3], s.Radius).x, 1e-3f);
            }
            finally
            {
                Object.DestroyImmediate(data);
                Object.DestroyImmediate(floor);
            }
        }
        // ---------- メッシュ ----------

        private static CableData CreateTaped(CableFastenerType type, out Mesh mesh)
        {
            CableData data = CreateData(Vector3.zero, new Vector3(2f, 0f, 0.3f), 3);
            for (int i = 1; i <= 3; i++) AddFastener(data, new Vector3(i * 0.5f, 0f, 0f), Vector3.up).fastener = type;
            data.ApplyAutoLength();
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
            CableMeshStats stats;
            mesh = CablePipeline.BuildMesh(data, null, false, out stats);
            return data;
        }

        [Test]
        public void Fasten_None_KeepsMeshAndMaterialsAsBefore()
        {
            CableData data = CreateData(Vector3.zero, new Vector3(2f, 0f, 0.3f), 3);
            data.controlPoints.Insert(1, new CableControlPoint { position = new Vector3(1f, data.settings.Radius, 0f), pinned = true });
            Mesh mesh = null;
            try
            {
                data.ApplyAutoLength();
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                CableMeshStats stats;
                mesh = CablePipeline.BuildMesh(data, null, false, out stats);
                Assert.AreEqual(1, mesh.subMeshCount, "留め具が無ければ、サブメッシュは増えない");
                Assert.AreEqual(1, CablePipeline.GetMaterials(data, mesh).Length);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Fasten_Mesh_AddsSecondSubmesh_OnTheSurface_AndMaterialsMatch()
        {
            foreach (CableFastenerType type in new[] { CableFastenerType.Tape, CableFastenerType.Clip })
            {
                Mesh mesh;
                CableData data = CreateTaped(type, out mesh);
                try
                {
                    Assert.AreEqual(2, mesh.subMeshCount, "端子と同じ、2 つ目のサブメッシュ");
                    Assert.AreEqual(2, CablePipeline.GetMaterials(data, mesh).Length);
                    int[] tris = mesh.GetTriangles(1);
                    Assert.Greater(tris.Length, 0);
                    Vector3[] v = mesh.vertices;
                    Vector3[] nrm = mesh.normals;
                    float top = data.settings.diameter + 0.002f;
                    bool covers = false;
                    foreach (int i in tris)
                    {
                        Assert.GreaterOrEqual(v[i].y, 0f, "面より下へ出ない");
                        Assert.LessOrEqual(v[i].y, top, "ケーブルのすぐ上まで");
                        Assert.Greater(nrm[i].y, -1e-3f, "面は外（上か横）を向く");
                        if (v[i].y > data.settings.diameter) covers = true;
                    }
                    Assert.IsTrue(covers, "ケーブルの上をまたぐ");
                }
                finally
                {
                    Object.DestroyImmediate(mesh);
                    Object.DestroyImmediate(data);
                }
            }
        }

        [Test]
        public void Fasten_Triple_UsesConnectorSlots()
        {
            CableData data = CreateData(Vector3.zero, new Vector3(2f, 0f, 0.3f), 3);
            Mesh mesh = null;
            try
            {
                data.settings.tripleCord = true;
                Assert.IsTrue(data.settings.TripleCordActive);
                Assert.IsFalse(data.settings.HasConnector, "端子なしで確かめる");
                AddFastener(data, new Vector3(1f, 0f, 0f), Vector3.up);
                data.ApplyAutoLength();
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                CableMeshStats stats;
                mesh = CablePipeline.BuildMesh(data, null, false, out stats);
                Assert.AreEqual(4, mesh.subMeshCount, "線と、端子の 3 つの枠");
                Assert.AreEqual(4, CablePipeline.GetMaterials(data, mesh).Length);
                Assert.Greater(mesh.GetTriangles(2).Length, 0, "留め具は白の枠");
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(data);
            }
        }
        // ---------- 置く（等間隔に足す、角、そろえる） ----------

        // 床（y = 0）だけがある面の探し方。x が holeFrom〜holeTo の所は穴
        private static CableFasten.SurfaceProbe Floor(float holeFrom = 1f, float holeTo = -1f)
        {
            return (Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 normal) =>
            {
                point = Vector3.zero;
                normal = Vector3.up;
                if (direction.y >= -1e-4f) return false;
                float t = from.y / -direction.y;
                if (t > distance) return false;
                point = from + direction * t;
                return point.x < holeFrom || point.x > holeTo;
            };
        }

        [Test]
        public void Fasten_AddAlong_PutsPointsAtInterval_OnTheSurface()
        {
            const float radius = 0.004f;
            CableControlPoint first = CableFasten.Create(Vector3.zero, Vector3.up, radius, CableFastenerType.Tape);
            List<CableControlPoint> added = CableFasten.AddAlong(first, new Vector3(2f, 0f, 0f), Vector3.up, radius, 0.5f, CableFastenerType.Clip, Floor());
            Assert.AreEqual(4, added.Count, "間に 3 つと、クリックした所");
            for (int i = 0; i < added.Count; i++)
            {
                Assert.AreEqual(0.5f * (i + 1), added[i].position.x, 1e-4f, "等間隔");
                Assert.AreEqual(radius, added[i].position.y, 1e-5f, "面から半径ぶん");
                Assert.AreEqual(CableFastenerType.Clip, added[i].fastener);
                Assert.IsTrue(added[i].pinned);
            }
            // 間隔より少し長いだけなら、間には足さない
            Assert.AreEqual(1, CableFasten.AddAlong(first, new Vector3(0.6f, 0f, 0f), Vector3.up, radius, 0.5f, CableFastenerType.Tape, Floor()).Count);
            // 間隔 0 は、クリックした所だけ
            Assert.AreEqual(1, CableFasten.AddAlong(first, new Vector3(2f, 0f, 0f), Vector3.up, radius, 0f, CableFastenerType.Tape, Floor()).Count);
            // 前の点が留める点でなければ、クリックした所だけ
            var plain = new CableControlPoint { position = new Vector3(0f, radius, 0f) };
            Assert.AreEqual(1, CableFasten.AddAlong(plain, new Vector3(2f, 0f, 0f), Vector3.up, radius, 0.5f, CableFastenerType.Tape, Floor()).Count);
            Assert.AreEqual(1, CableFasten.AddAlong(null, new Vector3(2f, 0f, 0f), Vector3.up, radius, 0.5f, CableFastenerType.Tape, Floor()).Count);
        }

        [Test]
        public void Fasten_AddAlong_SkipsGaps_AndOtherSurfaces()
        {
            const float radius = 0.004f;
            CableControlPoint first = CableFasten.Create(Vector3.zero, Vector3.up, radius, CableFastenerType.Tape);
            // x = 0.8〜1.2 は穴。1.0 の点だけ足されない
            List<CableControlPoint> added = CableFasten.AddAlong(first, new Vector3(2f, 0f, 0f), Vector3.up, radius, 0.5f, CableFastenerType.Tape, Floor(0.8f, 1.2f));
            Assert.AreEqual(3, added.Count);
            foreach (CableControlPoint cp in added) Assert.That(Mathf.Abs(cp.position.x - 1f), Is.GreaterThan(0.2f));
            // 床から壁へ（面の向きが違う）は、間に足さない
            added = CableFasten.AddAlong(first, new Vector3(0f, 1f, -2f), Vector3.forward, radius, 0.5f, CableFastenerType.Tape, Floor());
            Assert.AreEqual(1, added.Count);
            Assert.That(Vector3.Distance(added[0].surfaceNormal, Vector3.forward), Is.LessThan(1e-5f));
        }

        [Test]
        public void Fasten_Corner_SplitsIntoTwo_AndBendsWithinMinRadius()
        {
            CableData data = CreateData(new Vector3(-0.3f, 0f, 0.2f), new Vector3(1.2f, 0f, 1.6f), 9);
            try
            {
                // x の向きに 1 m 留めてきて、(1, 0, 0) で z の向きへ直角に曲がる
                AddFastener(data, new Vector3(0f, 0f, 0f), Vector3.up);
                AddFastener(data, new Vector3(0.5f, 0f, 0f), Vector3.up);
                AddFastener(data, new Vector3(1f, 0f, 0f), Vector3.up);
                var cps = data.controlPoints;
                Vector3 next = new Vector3(1f, 0f, 1f);
                Assert.IsFalse(CableFasten.SplitCorner(cps, 3, new Vector3(1.6f, 0f, 0.1f), Vector3.up, data.settings), "ほぼまっすぐなら分けない");
                Assert.IsTrue(CableFasten.SplitCorner(cps, 3, next, Vector3.up, data.settings));
                Assert.AreEqual(6, cps.Count, "角の点が、手前と先の 2 つになる");
                cps.Insert(5, CableFasten.Create(next, Vector3.up, data.settings.Radius, CableFastenerType.Tape));
                Assert.Greater(Vector3.Dot(CableFasten.Direction(cps, 3), Vector3.right), 0.9998f, "手前は、来た直線の向き");
                Assert.Greater(Vector3.Dot(CableFasten.Direction(cps, 4), Vector3.forward), 0.9998f, "先は、出ていく直線の向き");
                Assert.Less(cps[3].position.x, 1f);
                Assert.Greater(cps[4].position.z, 0f);

                data.ApplyAutoLength();
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                CablePipeline.SimulateBlocking(data);
                // 角の間（手前と先の留める点の間）の曲がりが、最小の曲げ半径より小さくならない
                Vector3[] p = data.positions;
                float smallest = float.PositiveInfinity;
                for (int i = 1; i < p.Length - 1; i++)
                {
                    if (p[i].x < cps[3].position.x - 0.01f || p[i].z > cps[4].position.z + 0.01f) continue;
                    Vector3 a = p[i] - p[i - 1];
                    Vector3 b = p[i + 1] - p[i];
                    float angle = Vector3.Angle(a, b) * Mathf.Deg2Rad;
                    if (angle > 1e-4f) smallest = Mathf.Min(smallest, (a.magnitude + b.magnitude) * 0.5f / angle);
                }
                Assert.Greater(smallest, data.settings.MinBendRadius * 0.7f, "角は折れずに、丸く曲がる");
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Fasten_Align_SnapsToWallVerticalAndHorizontal_AndFloorAxes()
        {
            // 壁（法線 +Z）：ほぼ水平なら水平に、ほぼ上下なら上下にそろう
            Vector3 from = new Vector3(1f, 1f, 0f);
            Vector3 h = CableFasten.Align(from, Vector3.forward, new Vector3(2f, 1.08f, 0f), Vector3.zero);
            Assert.That(Vector3.Distance(h, new Vector3(2f, 1f, 0f)), Is.LessThan(1e-4f));
            Vector3 v = CableFasten.Align(from, Vector3.forward, new Vector3(1.1f, 0.2f, 0f), Vector3.zero);
            Assert.That(Vector3.Distance(v, new Vector3(1f, 0.2f, 0f)), Is.LessThan(1e-4f));
            // 床：世界の X・Z にそろう
            Vector3 f = CableFasten.Align(Vector3.zero, Vector3.up, new Vector3(0.1f, 0f, 1.5f), Vector3.zero);
            Assert.That(Vector3.Distance(f, new Vector3(0f, 0f, 1.5f)), Is.LessThan(1e-4f));
            // 床：前の区間が斜めなら、その向きと直角にもそろう
            Vector3 leg = new Vector3(1f, 0f, 1f);
            Vector3 d = CableFasten.Align(Vector3.zero, Vector3.up, new Vector3(1f, 0f, 1.05f), leg);
            Assert.AreEqual(d.x, d.z, 1e-4f, "前の区間の延長");
        }
        [Test]
        public void Fasten_WallToFloor_WithSlack_StaysAboveTheFloor()
        {
            // 薄い床と壁。床の端点から、壁の高い所の留める点までの区間に、たるみ 20 % ぶんの余りがある。
            // 宙に張った形を下へふくらませても、床の下へは出ない（薄い床だと、下へ抜けたまま戻らない）
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.05f, 0f);
            floor.transform.localScale = new Vector3(30f, 0.1f, 30f);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0f, 4f, -1.6f);
            wall.transform.localScale = new Vector3(30f, 8f, 0.1f);
            CableData data = CreateData(new Vector3(3.3f, 0f, -0.7f), new Vector3(-1.0f, 0f, -0.9f), 4);
            try
            {
                Physics.SyncTransforms();
                data.settings.environmentCollision = true;
                data.settings.useFloorPlane = false;
                data.settings.diameter = 0.008f;
                for (int i = 0; i < 8; i++) AddFastener(data, new Vector3(3f - i * 0.5f, 1.2f, -1.55f), Vector3.forward);
                data.lengthSlack = 0.2f;
                data.ApplyAutoLength();
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                float r = data.settings.Radius;
                foreach (Vector3 p in data.positions) Assert.Greater(p.y, r - 0.002f, "作った形が床の下へ出ない");
                CablePipeline.SimulateBlocking(data);
                foreach (Vector3 p in data.positions)
                {
                    Assert.Greater(p.y, r - 0.003f, "なじませたあとも床の上");
                    Assert.Greater(p.z, -1.55f + r - 0.003f, "壁の中へ入らない");
                }
            }
            finally
            {
                Object.DestroyImmediate(data);
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(wall);
            }
        }

        [Test]
        public void Fasten_Respace_RefillsStraightRuns_AndKeepsCorners()
        {
            CableData data = CreateData(new Vector3(-0.3f, 0f, 0f), new Vector3(2f, 0f, 1.3f), 1);
            try
            {
                var cps = data.controlPoints;
                // まっすぐ 2 m（50 cm ごと）→ 直角に曲がって 1 m
                for (int i = 0; i <= 4; i++) AddFastener(data, new Vector3(i * 0.5f, 0f, 0f), Vector3.up);
                Assert.IsTrue(CableFasten.SplitCorner(cps, cps.Count - 2, new Vector3(2f, 0f, 1f), Vector3.up, data.settings));
                AddFastener(data, new Vector3(2f, 0f, 0.5f), Vector3.up);
                AddFastener(data, new Vector3(2f, 0f, 1f), Vector3.up);
                Assert.AreEqual(8, cps.Count - 2);
                Vector3 before = cps[5].position;
                Vector3 after = cps[6].position;
                Assert.AreEqual(0f, cps[5].fastenDirection.magnitude, 1e-6f, "角で分けた点の向きは自動のまま");
                Assert.Less(Vector3.Angle(CableFasten.Direction(cps, 5), Vector3.right), 1f, "角の手前は、来た向き");
                Assert.Less(Vector3.Angle(CableFasten.Direction(cps, 6), Vector3.forward), 1f, "角の先は、行く向き");

                Assert.IsTrue(CableFasten.Respace(cps, data.settings, 1f, null));
                // 2 m の列は 0・1 m・角の手前、1 m の列は角の先・終わり
                Assert.AreEqual(5, cps.Count - 2, "間隔を 2 倍にすると、まっすぐの所だけ減る");
                Assert.AreEqual(1f, cps[2].surfacePoint.x, 0.06f);
                Assert.AreEqual(before, cps[3].position);
                Assert.AreEqual(after, cps[4].position);
                Assert.IsFalse(CableFasten.Respace(cps, data.settings, 1f, null), "同じ間隔なら変わらない");

                Assert.IsTrue(CableFasten.Respace(cps, data.settings, 0.25f, null));
                Assert.Greater(cps.Count - 2, 10, "間隔を詰めると増える");
                Assert.IsTrue(CableFasten.Respace(cps, data.settings, 0f, null));
                Assert.AreEqual(4, cps.Count - 2, "0 なら、列の両端だけ");
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Fasten_FirstPoint_GoesBeforeGuide_AndGuideAtTheSamePlaceIsRemoved()
        {
            // 先に角へ中間点を置いてから、始点の側から留めていく（使いやすさテストで、ケーブルが行って戻る形になった置き方）
            CableData data = CreateData(Vector3.zero, new Vector3(2f, 0f, 1f), 3);
            try
            {
                var cps = data.controlPoints;
                float r = data.settings.Radius;
                cps.Insert(1, new CableControlPoint { position = new Vector3(2f, r, 0f) });
                Assert.AreEqual(0, CableFasten.NearestSegment(cps, new Vector3(0.1f, r, 0f)), "始点の近くは、中間点の手前の区間");
                Assert.AreEqual(1, CableFasten.NearestSegment(cps, new Vector3(2f, r, 0.8f)), "終点の近くは、中間点の先の区間");

                var tape = new CableControlPoint { position = new Vector3(0.1f, r, 0f), pinned = true, fastener = CableFastenerType.Tape, surfaceNormal = Vector3.up, surfacePoint = new Vector3(0.1f, 0f, 0f) };
                cps.Insert(1, tape);
                var corner = new CableControlPoint { position = new Vector3(1.95f, r, 0f), pinned = true, fastener = CableFastenerType.Tape, surfaceNormal = Vector3.up, surfacePoint = new Vector3(1.95f, 0f, 0f) };
                cps.Insert(2, corner);
                int selected = 2;
                Assert.AreEqual(1, CableFasten.RemoveGuidesNear(cps, tape.position, corner.position, CableFasten.GUIDE_ABSORB_DISTANCE, ref selected));
                Assert.AreEqual(4, cps.Count, "角の中間点は、留める点が代わりになるので消える");
                Assert.AreSame(corner, cps[selected]);
                Assert.AreEqual(0, CableFasten.RemoveGuidesNear(cps, tape.position, corner.position, 5f, ref selected), "留める点と両端は消さない");

                Assert.Less(CableFasten.SegmentDistance(cps, 1, new Vector3(1f, r, 0.1f)), CableFasten.INSERT_DISTANCE, "経路のそばは、その区間の途中に入れる");
                Assert.Greater(CableFasten.SegmentDistance(cps, 1, new Vector3(1f, r, 0.5f)), CableFasten.INSERT_DISTANCE);

                cps.Insert(3, new CableControlPoint { position = new Vector3(2f, r, 0.6f) });
                Assert.AreEqual(0, CableFasten.RemoveGuidesNear(cps, tape.position, corner.position, CableFasten.GUIDE_ABSORB_DISTANCE, ref selected), "離れた中間点は残す");
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Fasten_Snap_AlignsOnlyWhenClose()
        {
            bool snapped;
            // 壁：水平から 3 度なら水平にそろえ、20 度ならそのまま
            Vector3 from = new Vector3(0f, 1f, 0f);
            Vector3 near = from + Quaternion.AngleAxis(3f, Vector3.forward) * Vector3.right * 2f;
            Vector3 p = CableFasten.Snap(from, Vector3.forward, near, Vector3.right, out snapped);
            Assert.IsTrue(snapped);
            Assert.AreEqual(1f, p.y, 1e-4f);
            Vector3 far = from + Quaternion.AngleAxis(20f, Vector3.forward) * Vector3.right * 2f;
            p = CableFasten.Snap(from, Vector3.forward, far, Vector3.right, out snapped);
            Assert.IsFalse(snapped);
            Assert.AreEqual(far, p);
            // 床：前の区間（斜め）に対して直角に近ければ、直角にそろえる
            Vector3 leg = new Vector3(1f, 0f, 0.3f).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, leg);
            Vector3 target = (side * 1f + leg * 0.05f);
            p = CableFasten.Snap(Vector3.zero, Vector3.up, target, leg, out snapped);
            Assert.IsTrue(snapped);
            Assert.AreEqual(0f, Vector3.Dot(p, leg), 1e-4f);
        }

        [Test]
        public void Fasten_OnFloor_StaysNearlyStraightBetweenTapes()
        {
            CableData data = CreateData(new Vector3(-0.4f, 0f, 0.3f), new Vector3(4.4f, 0f, 0.3f), 9);
            try
            {
                for (int i = 0; i <= 4; i++) AddFastener(data, new Vector3(i * 1f, 0f, 0f), Vector3.up);
                data.ApplyAutoLength();
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                Assert.IsTrue(string.IsNullOrEmpty(message) || !message.Contains("余長"), "張るのがねらいなので、余長の知らせは出さない");
                CablePipeline.SimulateBlocking(data);
                float worst = 0f;
                foreach (Vector3 p in data.positions)
                {
                    if (p.x > 0f && p.x < 4f) worst = Mathf.Max(worst, Mathf.Abs(p.z));
                }
                // 余り 0.03 %・1 m 間隔なら、横へのふくらみは 1 cm ほど
                Assert.Less(worst, 0.016f, "留めた間は、ほぼまっすぐ");
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Fasten_Corner_SplitsAlsoWhenNextPointIsOnAnotherSurface()
        {
            // 壁を水平に留めてきて、次に床をクリックして下ろす：角は壁の上で 2 か所に分かれ、先の点は下へ向く
            CableData data = CreateData(new Vector3(0f, 0f, 0.3f), new Vector3(2.4f, 0f, 0.3f), 1);
            try
            {
                var cps = data.controlPoints;
                for (int i = 0; i <= 4; i++) AddFastener(data, new Vector3(i * 0.5f, 1f, 0f), Vector3.forward);
                Vector3 corner = cps[5].surfacePoint;
                Assert.IsTrue(CableFasten.SplitCorner(cps, 5, new Vector3(2f, 0f, 0.05f), Vector3.up, data.settings));
                AddFastener(data, new Vector3(2f, 0f, 0.05f), Vector3.up);
                Assert.AreEqual(0f, cps[5].surfacePoint.z, 1e-4f, "手前の点は壁の上");
                Assert.AreEqual(0f, cps[6].surfacePoint.z, 1e-4f, "先の点も壁の上");
                Assert.Less(cps[5].surfacePoint.x, corner.x - 0.01f);
                Assert.Less(cps[6].surfacePoint.y, corner.y - 0.01f, "先の点は、角から下へ");
                Assert.AreEqual(corner.x, cps[6].surfacePoint.x, 1e-3f);
                List<Vector2Int> runs = CableFasten.StraightRuns(cps, data.settings.Radius);
                Assert.AreEqual(new Vector2Int(1, 5), runs[0], "水平の列");
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        // 1 点で直角に折った角：角を丸く回り、角の先へ行き過ぎて戻らない。前後の区間はまっすぐのまま
        [Test]
        public void Fasten_SinglePointCorner_RoundsTheCorner_WithoutDoublingBack()
        {
            CableData data = CreateData(new Vector3(-0.5f, 0f, 0f), new Vector3(1f, 0f, 1.5f), 3);
            try
            {
                AddFastener(data, new Vector3(0f, 0f, 0f), Vector3.up);
                AddFastener(data, new Vector3(0.5f, 0f, 0f), Vector3.up);
                AddFastener(data, new Vector3(1f, 0f, 0f), Vector3.up);
                AddFastener(data, new Vector3(1f, 0f, 0.5f), Vector3.up);
                AddFastener(data, new Vector3(1f, 0f, 1f), Vector3.up);
                Vector3 dirIn, dirOut;
                float tangent;
                Assert.IsTrue(CableFasten.SingleCorner(data.controlPoints, 3, data.settings, out dirIn, out dirOut, out tangent), "角の点");
                Assert.IsFalse(CableFasten.SingleCorner(data.controlPoints, 2, data.settings, out dirIn, out dirOut, out tangent), "まっすぐな所の点");
                Vector3 direction = CableFasten.Direction(data.controlPoints, 3, data.settings);
                Assert.AreEqual(45f, Vector3.Angle(direction, Vector3.right), 0.5f, "角の留め具は、前後の向きの真ん中を向く");
                // 留め具を置く所は、ケーブルが通る所（丸みの真ん中）
                Vector3 hold = CableFasten.HoldPoint(data.controlPoints, 3, data.settings);
                data.ApplyAutoLength();
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                float r = data.settings.Radius;
                float nearest = float.PositiveInfinity;
                foreach (Vector3 p in data.positions)
                {
                    nearest = Mathf.Min(nearest, Vector3.Distance(p, hold));
                    if (p.z < 0.9f) Assert.LessOrEqual(p.x, 1f + 0.012f, "角の先（+X）へ行き過ぎない：" + p);
                    if (p.x > 0f && p.x < 0.9f) Assert.AreEqual(0f, p.z, 0.012f, "角の手前はまっすぐ（留めた間の余りのぶんだけ弓なりになる）：" + p);
                    if (p.x > 0.5f && p.z > 0.1f && p.z < 1f) Assert.AreEqual(1f, p.x, 0.012f, "角の先はまっすぐ：" + p);
                }
                Assert.Less(nearest, data.settings.segmentLength, "留め具の所をケーブルが通る");
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        // 手前と先の 2 つに分けた角は、今までどおり、それぞれの区間の向きのまま（2 点の間で曲がる）
        [Test]
        public void Fasten_CornerSplitInTwo_IsNotTreatedAsSinglePointCorner()
        {
            CableData data = CreateData(new Vector3(-0.5f, 0f, 0f), new Vector3(1f, 0f, 1.5f), 3);
            try
            {
                AddFastener(data, new Vector3(0f, 0f, 0f), Vector3.up);
                AddFastener(data, new Vector3(0.5f, 0f, 0f), Vector3.up);
                AddFastener(data, new Vector3(1f, 0f, 0f), Vector3.up);
                Assert.IsTrue(CableFasten.SplitCorner(data.controlPoints, 3, new Vector3(1f, 0f, 0.8f), Vector3.up, data.settings));
                AddFastener(data, new Vector3(1f, 0f, 0.8f), Vector3.up);
                Vector3 dirIn, dirOut;
                float tangent;
                Assert.IsFalse(CableFasten.SingleCorner(data.controlPoints, 3, data.settings, out dirIn, out dirOut, out tangent), "角の手前の点");
                Assert.IsFalse(CableFasten.SingleCorner(data.controlPoints, 4, data.settings, out dirIn, out dirOut, out tangent), "角の先の点");
                Assert.AreEqual(0f, Vector3.Angle(CableFasten.Direction(data.controlPoints, 3, data.settings), Vector3.right), 0.5f);
                Assert.AreEqual(0f, Vector3.Angle(CableFasten.Direction(data.controlPoints, 4, data.settings), Vector3.forward), 0.5f);
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        // かんたんの画面は、留める点を「区間」（同じ面でまっすぐ続くひとまとまり）で見せる。角で分かれ、番号は 1 から（中間点があってもずれない）
        [Test]
        public void Fasten_Sections_SplitAtTheCorner_AndAreNumberedFromOne()
        {
            CableData data = CreateData(new Vector3(-1f, 0f, 0f), new Vector3(3f, 0f, 2f), 3);
            try
            {
                // 先に、ふつうの中間点を 1 つ（留める点の番号は 2 から始まる）
                data.controlPoints.Insert(1, new CableControlPoint { position = new Vector3(-0.5f, 0.1f, 0f) });
                foreach (float x in new[] { 0f, 0.5f, 1f }) AddFastener(data, new Vector3(x, 0f, 0f), Vector3.up);
                foreach (float z in new[] { 0.5f, 1f }) AddFastener(data, new Vector3(1f, 0f, z), Vector3.up);
                float r = data.settings.Radius;
                List<CableFasten.Section> sections = CableFasten.Sections(data.controlPoints, r);
                Assert.AreEqual(2, sections.Count, "まっすぐな 3 点と、角の先の 2 点で、2 区間");
                Assert.AreEqual(2, sections[0].start);
                Assert.AreEqual(4, sections[0].end);
                Assert.AreEqual(5, sections[1].start);
                Assert.AreEqual(6, sections[1].end);
                Assert.AreEqual(4, sections[1].runStart, "2 つめの区間の長さは、角の点から測る");
                Assert.AreEqual(0, CableFasten.SectionNumber(data.controlPoints, 1, r), "中間点は区間に入らない");
                Assert.AreEqual(1, CableFasten.SectionNumber(data.controlPoints, 3, r));
                Assert.AreEqual(2, CableFasten.SectionNumber(data.controlPoints, 6, r));
                // 1 点だけ離して留めた点も、1 つの区間になる
                data.controlPoints.Insert(7, new CableControlPoint { position = new Vector3(1.5f, 0.1f, 1.5f) });
                AddFastener(data, new Vector3(2.5f, 0f, 2f), Vector3.up);
                sections = CableFasten.Sections(data.controlPoints, r);
                Assert.AreEqual(3, sections.Count);
                Assert.AreEqual(1, sections[2].Count);
                // 区間を消すと、その区間の点だけが無くなる（ウィンドウの × と同じ消し方）
                data.controlPoints.RemoveRange(sections[1].start, sections[1].Count);
                sections = CableFasten.Sections(data.controlPoints, r);
                Assert.AreEqual(2, sections.Count);
                Assert.AreEqual(3, sections[0].Count, "1 つめの区間は残る");
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        // 面が変わる所では、点が 2 つだけでも別の区間になる（脚の面 → 天板の縁の面 → 天板の上）
        [Test]
        public void Fasten_Sections_SplitWhereTheFaceChanges()
        {
            CableData data = CreateData(new Vector3(-1f, 0f, 0.5f), new Vector3(0.5f, 0.8f, 0f), 3);
            try
            {
                AddFastener(data, new Vector3(0f, 0.1f, 0.3f), Vector3.left);
                AddFastener(data, new Vector3(0f, 0.6f, 0.3f), Vector3.left);
                AddFastener(data, new Vector3(-0.05f, 0.72f, 0.3f), Vector3.left);
                AddFastener(data, new Vector3(0.1f, 0.74f, 0.3f), Vector3.up);
                float r = data.settings.Radius;
                // 3 つめは天板の縁の面（脚と同じ向き）なので脚と同じ区間、4 つめは天板の上で別の区間
                List<CableFasten.Section> sections = CableFasten.Sections(data.controlPoints, r);
                Assert.AreEqual(1, CableFasten.SectionNumber(data.controlPoints, 1, r));
                Assert.AreNotEqual(CableFasten.SectionNumber(data.controlPoints, 3, r), CableFasten.SectionNumber(data.controlPoints, 4, r), "縁の面と天板の上は、別の区間");
                // 縁の面が脚と違う向き（手前の縁）のときは、3 つとも別の区間
                data.controlPoints[3].surfaceNormal = Vector3.forward;
                data.controlPoints.RemoveAt(2);
                sections = CableFasten.Sections(data.controlPoints, r);
                Assert.AreEqual(3, sections.Count, "脚・縁・天板の上で 3 区間");
                foreach (CableFasten.Section section in sections) Assert.AreEqual(1, section.Count);
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        // 机の脚に留めてから天板の上に留める：天板は脚より外へ出ているので、2 点をそのままつなぐと天板の中を通る。縁の外を回る
        [Test]
        public void Fasten_FromDeskLegToDeskTop_GoesAroundTheEdge_NotThroughTheTop()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(8f, 1f, 6f);
            var top = GameObject.CreatePrimitive(PrimitiveType.Cube);
            top.transform.position = new Vector3(0f, 0.72f, 0f);
            top.transform.localScale = new Vector3(1.6f, 0.04f, 0.7f);
            var leg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leg.transform.position = new Vector3(-0.74f, 0.35f, 0.29f);
            leg.transform.localScale = new Vector3(0.05f, 0.70f, 0.05f);
            try
            {
                Physics.SyncTransforms();
                foreach (float topZ in new[] { 0.3365f, 0.30f, 0.22f })
                {
                    CableData data = CreateData(new Vector3(-1.2f, 0.004f, 0.95f), new Vector3(-0.26f, 0.74f, 0.13f), 7);
                    try
                    {
                        CablePresets.Find("機材の電源ケーブル").Apply(data.settings);
                        data.settings.environmentCollision = true;
                        data.settings.useFloorPlane = false;
                        foreach (float y in new[] { 0.10f, 0.35f, 0.58f }) AddFastener(data, new Vector3(-0.74f, y, 0.315f), Vector3.forward);
                        AddFastener(data, new Vector3(-0.74f, 0.74f, topZ), Vector3.up);
                        AddFastener(data, new Vector3(-0.74f, 0.74f, 0.10f), Vector3.up);
                        AddFastener(data, new Vector3(-0.45f, 0.74f, 0.10f), Vector3.up);
                        data.ApplyAutoLength();
                        string message;
                        Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                        CablePipeline.SimulateBlocking(data);
                        CableSettings s = data.settings;
                        var hits = CablePenetrationCheck.Find(data.positions, s, CableShapeInitializer.EndClearance(s, true), CableShapeInitializer.EndClearance(s, false));
                        Assert.AreEqual(0, hits.Count, $"天板の点の Z={topZ}：物の中を通る所がある");
                        float maxZ = float.NegativeInfinity;
                        foreach (Vector3 p in data.positions) if (p.y > 0.66f && p.y < 0.76f && p.x < -0.6f) maxZ = Mathf.Max(maxZ, p.z);
                        Assert.Greater(maxZ, 0.35f, $"天板の点の Z={topZ}：天板の縁（Z=0.35）の外を回る");
                        Assert.Less(maxZ, 0.45f, $"天板の点の Z={topZ}：縁から大きくは離れない");
                        // 脚から天板へ渡る間は、縁の角に沿う（前は、角から離れて回るなめらかな線で、4 cm を超えて浮いた）
                        float gap = CableFloatCheck.MaxGap(CableFloatCheck.Find(data.positions, data.controlPoints, s, 0.01f));
                        Assert.Less(gap, 0.035f, $"天板の点の Z={topZ}：留めた間が面から浮きすぎ");
                    }
                    finally
                    {
                        Object.DestroyImmediate(data);
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(top);
                Object.DestroyImmediate(leg);
            }
        }
    }
}
#endif
