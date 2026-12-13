#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// Procedural Cable Generator の EditMode テスト。シーンの Collider には頼らず、仮の床だけで確かめる。
    /// </summary>
    public class CableGeneratorTests
    {
        private const string TEMP_FOLDER = "Assets/__CableGeneratorTestTemp";

        private static CableData CreateData(Vector3 start, Vector3 end, float length, int seed)
        {
            var data = ScriptableObject.CreateInstance<CableData>();
            data.settings.cableLength = length;
            data.settings.seed = seed;
            data.settings.environmentCollision = false;
            data.settings.useFloorPlane = true;
            data.settings.floorHeight = 0f;
            float r = data.settings.Radius;
            data.EnsureEndpoints(start + Vector3.up * r, end + Vector3.up * r);
            return data;
        }

        // ---------- 数学 ----------

        [Test]
        public void SegmentSegment_Crossing_IsZero()
        {
            float s, t;
            Vector3 c1, c2;
            float d2 = CableMath.ClosestPointsSegmentSegment(
                new Vector3(-1, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 0, -1), new Vector3(0, 0, 1),
                out s, out t, out c1, out c2);
            Assert.AreEqual(0f, d2, 1e-6f);
            Assert.AreEqual(0.5f, s, 1e-4f);
            Assert.AreEqual(0.5f, t, 1e-4f);
        }

        [Test]
        public void SegmentSegment_Parallel_ReturnsGap()
        {
            float s, t;
            Vector3 c1, c2;
            float d2 = CableMath.ClosestPointsSegmentSegment(
                new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 0.3f, 0), new Vector3(1, 0.3f, 0),
                out s, out t, out c1, out c2);
            Assert.AreEqual(0.09f, d2, 1e-5f);
        }

        [Test]
        public void SegmentSegment_Point_Works()
        {
            float s, t;
            Vector3 c1, c2;
            float d2 = CableMath.ClosestPointsSegmentSegment(
                new Vector3(0.5f, 0.2f, 0), new Vector3(0.5f, 0.2f, 0), new Vector3(0, 0, 0), new Vector3(1, 0, 0),
                out s, out t, out c1, out c2);
            Assert.AreEqual(0.04f, d2, 1e-5f);
            Assert.AreEqual(0.5f, t, 1e-4f);
        }

        [Test]
        public void ResampleUniform_KeepsEndsAndSpacing()
        {
            var pts = new List<Vector3> { Vector3.zero, new Vector3(1, 0, 0), new Vector3(1, 0, 2) };
            Vector3[] r = CableMath.ResampleUniform(pts, 31);
            Assert.AreEqual(31, r.Length);
            Assert.AreEqual(pts[0], r[0]);
            Assert.That(Vector3.Distance(pts[2], r[30]), Is.LessThan(1e-5f));
            Assert.AreEqual(3f, CableMath.PolylineLength(r, r.Length), 0.02f);
        }

        [Test]
        public void Noise_IsDeterministicAndContinuous()
        {
            Assert.AreEqual(CableNoise.Noise1D(3.37f, 5), CableNoise.Noise1D(3.37f, 5));
            Assert.AreNotEqual(CableNoise.Noise1D(3.37f, 5), CableNoise.Noise1D(3.37f, 6));
            float max = 0f;
            for (float x = -20f; x < 20f; x += 0.001f)
            {
                float v = CableNoise.Noise1D(x, 9);
                Assert.That(Mathf.Abs(v), Is.LessThanOrEqualTo(1.01f));
                max = Mathf.Max(max, Mathf.Abs(v - CableNoise.Noise1D(x + 0.001f, 9)));
            }
            Assert.That(max, Is.LessThan(0.02f));
        }

        // ---------- メッシュ ----------

        [Test]
        public void Mesh_StraightLine_HasExpectedCounts()
        {
            var options = new CableMeshOptions { radius = 0.004f, radialSegments = 8, sampleSpacing = 0f, simplifyTolerance = 0f, capRings = 0 };
            CableMeshStats stats;
            Mesh mesh = CableMeshBuilder.Build(new[] { Vector3.zero, new Vector3(1, 0, 0) }, 2, options, null, out stats);
            try
            {
                Assert.AreEqual(32, stats.triangleCount);
                Assert.AreEqual(38, stats.vertexCount);
                Assert.AreEqual(mesh.vertexCount, stats.vertexCount);
                Assert.AreEqual(1f, stats.length, 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Mesh_Helix_FacesOutwardAndKeepsThickness()
        {
            var pts = new Vector3[200];
            for (int i = 0; i < pts.Length; i++)
            {
                float a = i * 0.08f;
                pts[i] = new Vector3(Mathf.Cos(a) * 0.1f, i * 0.002f, Mathf.Sin(a) * 0.1f);
            }
            var options = new CableMeshOptions { radius = 0.004f, radialSegments = 8, sampleSpacing = 0.005f, simplifyTolerance = 0f, capRings = 2, capHeight = 0.5f };
            CableMeshStats stats;
            Mesh mesh = CableMeshBuilder.Build(pts, pts.Length, options, null, out stats);
            try
            {
                Vector3[] v = mesh.vertices;
                Vector3[] n = mesh.normals;
                int[] tri = mesh.triangles;
                Assert.AreEqual(v.Length, n.Length);
                Assert.AreEqual(v.Length, mesh.tangents.Length);
                Assert.AreEqual(v.Length, mesh.uv.Length);
                int bad = 0;
                for (int i = 0; i < tri.Length; i += 3)
                {
                    Vector3 face = Vector3.Cross(v[tri[i + 1]] - v[tri[i]], v[tri[i + 2]] - v[tri[i]]);
                    Vector3 avg = n[tri[i]] + n[tri[i + 1]] + n[tri[i + 2]];
                    if (face.sqrMagnitude < 1e-16f) continue;
                    if (Vector3.Dot(face, avg) <= 0f) bad++;
                }
                Assert.AreEqual(0, bad, "裏返った三角形がある");

                // 側面の頂点は中心線から半径ぶんだけ離れている
                List<Vector3> center = CableMeshBuilder.BuildCenterline(pts, pts.Length, options);
                float worst = 0f;
                foreach (Vector3 p in v)
                {
                    float best = float.PositiveInfinity;
                    for (int k = 0; k < center.Count - 1; k++)
                    {
                        float t;
                        Vector3 c = CableMath.ClosestPointOnSegment(p, center[k], center[k + 1], out t);
                        best = Mathf.Min(best, Vector3.Distance(p, c));
                    }
                    worst = Mathf.Max(worst, Mathf.Abs(best - options.radius));
                }
                // キャップの頂点は半径より内側にあるので、外へはみ出していないことだけ確かめる
                Assert.That(worst, Is.LessThan(options.radius * 1.01f));
                float maxOut = 0f;
                foreach (Vector3 p in v)
                {
                    float best = float.PositiveInfinity;
                    for (int k = 0; k < center.Count - 1; k++)
                    {
                        float t;
                        Vector3 c = CableMath.ClosestPointOnSegment(p, center[k], center[k + 1], out t);
                        best = Mathf.Min(best, Vector3.Distance(p, c));
                    }
                    maxOut = Mathf.Max(maxOut, best);
                }
                Assert.That(maxOut, Is.LessThan(options.radius * 1.05f));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Mesh_Simplify_ReducesVerticesOnStraightParts()
        {
            var pts = new Vector3[101];
            for (int i = 0; i < pts.Length; i++) pts[i] = new Vector3(i * 0.02f, 0, 0);
            var dense = new CableMeshOptions { radius = 0.004f, radialSegments = 8, sampleSpacing = 0.01f, simplifyTolerance = 0f, capRings = 0 };
            var sparse = dense;
            sparse.simplifyTolerance = 0.0005f;
            CableMeshStats a, b;
            Mesh m1 = CableMeshBuilder.Build(pts, pts.Length, dense, null, out a);
            Mesh m2 = CableMeshBuilder.Build(pts, pts.Length, sparse, null, out b);
            Object.DestroyImmediate(m1);
            Object.DestroyImmediate(m2);
            Assert.That(b.vertexCount, Is.LessThan(a.vertexCount / 10));
            Assert.AreEqual(2f, b.length, 1e-3f);
        }

        // ---------- 初期形状 ----------

        [Test]
        public void Generate_CaseA_KeepsLengthAndEndpoints()
        {
            CableData data = CreateData(Vector3.zero, new Vector3(3, 0, 0), 5f, 1);
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
            Vector3[] p = data.positions;
            Assert.AreEqual(data.settings.SegmentCount + 1, p.Length);
            Assert.That(Vector3.Distance(p[0], data.controlPoints[0].position), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(p[p.Length - 1], data.controlPoints[1].position), Is.LessThan(1e-4f));
            Assert.AreEqual(5f, CableMath.PolylineLength(p, p.Length), 0.1f);
            Assert.IsTrue(data.anchorPinned[0] && data.anchorPinned[p.Length - 1]);
            Object.DestroyImmediate(data);
        }

        [Test]
        public void Generate_SameSeed_SameShape()
        {
            CableData a = CreateData(Vector3.zero, new Vector3(3, 0, 0), 5f, 42);
            CableData b = CreateData(Vector3.zero, new Vector3(3, 0, 0), 5f, 42);
            CableData c = CreateData(Vector3.zero, new Vector3(3, 0, 0), 5f, 43);
            string message;
            CablePipeline.Generate(a, out message);
            CablePipeline.Generate(b, out message);
            CablePipeline.Generate(c, out message);
            float same = 0f, diff = 0f;
            for (int i = 0; i < a.positions.Length; i++)
            {
                same = Mathf.Max(same, Vector3.Distance(a.positions[i], b.positions[i]));
                diff = Mathf.Max(diff, Vector3.Distance(a.positions[i], c.positions[i]));
            }
            Assert.AreEqual(0f, same, 1e-6f);
            Assert.That(diff, Is.GreaterThan(0.05f));
            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);
            Object.DestroyImmediate(c);
        }

        [Test]
        public void Generate_CaseE_TooShort_Fails()
        {
            CableData data = CreateData(Vector3.zero, new Vector3(3, 0, 0), 2f, 1);
            string error;
            Assert.IsFalse(CableShapeInitializer.Validate(data.settings, data.controlPoints, out error));
            Assert.IsNotEmpty(error);
            string message;
            Assert.IsFalse(CablePipeline.Generate(data, out message));
            Assert.IsFalse(data.HasShape);
            Assert.AreEqual(0, CablePipeline.SimulateBlocking(data));
            Object.DestroyImmediate(data);
        }

        // ---------- シミュレーション ----------

        [Test]
        public void Simulate_CaseA_KeepsLengthAndStaysOnFloor()
        {
            CableData data = CreateData(Vector3.zero, new Vector3(3, 0, 0), 5f, 7);
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
            int steps = CablePipeline.SimulateBlocking(data);
            Assert.That(steps, Is.GreaterThan(0));
            Vector3[] p = data.positions;
            float r = data.settings.Radius;
            float length = CableMath.PolylineLength(p, p.Length);
            Assert.AreEqual(5f, length, 0.05f, "全長が 1% を超えて変わった");
            float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
            foreach (Vector3 q in p)
            {
                Assert.IsFalse(float.IsNaN(q.x) || float.IsNaN(q.y) || float.IsNaN(q.z));
                minY = Mathf.Min(minY, q.y);
                maxY = Mathf.Max(maxY, q.y);
            }
            Assert.That(minY, Is.GreaterThan(r - 0.0015f), "床にめり込んでいる");
            Assert.That(maxY, Is.LessThan(r + data.settings.diameter * 3.5f), "床から浮いている");
            Object.DestroyImmediate(data);
        }

        [Test]
        public void Simulate_CaseB_Loops_DoNotPenetrate()
        {
            CableData data = CreateData(Vector3.zero, new Vector3(1, 0, 0), 5f, 3);
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
            CablePipeline.SimulateBlocking(data);
            Vector3[] p = data.positions;
            float segLen = data.settings.cableLength / (p.Length - 1);
            int skip = Mathf.Max(2, Mathf.CeilToInt(2.5f * data.settings.diameter / segLen));
            float min = CableSelfCollision.MinSegmentDistance(p, p.Length, skip);
            Assert.That(min, Is.GreaterThan(data.settings.diameter * 0.9f), "ケーブル同士が貫通している");
            Assert.AreEqual(5f, CableMath.PolylineLength(p, p.Length), 0.05f);

            // 上から見て交差していて、そこで上下に重なっていること
            int crossings = 0;
            for (int j = skip + 1; j < p.Length - 1; j++)
            {
                for (int i = 0; i < j - skip; i++)
                {
                    float ta, tb;
                    if (CableMath.SegmentsIntersectXZ(p[i], p[i + 1], p[j], p[j + 1], out ta, out tb)) crossings++;
                }
            }
            Assert.That(crossings, Is.GreaterThan(0), "ループによる交差ができていない");
            Object.DestroyImmediate(data);
        }

        [Test]
        public void SelfCollision_PinnedParticlesDoNotMove()
        {
            // 十字に重なった 2 本を 1 列の粒子として並べる（間は遠回りでつなぐ）
            var list = new List<Vector3>();
            for (int i = 0; i <= 10; i++) list.Add(new Vector3(-0.1f + i * 0.02f, 0, 0));
            for (int i = 1; i <= 10; i++) list.Add(new Vector3(0.1f, 0, i * 0.02f));
            for (int i = 1; i <= 5; i++) list.Add(new Vector3(0.1f - i * 0.02f, 0, 0.2f));
            for (int i = 1; i <= 20; i++) list.Add(new Vector3(0f, 0, 0.2f - i * 0.02f));
            Vector3[] pos = list.ToArray();
            Vector3[] prev = (Vector3[])pos.Clone();
            var invMass = new float[pos.Length];
            for (int i = 0; i < invMass.Length; i++) invMass[i] = i <= 10 ? 0f : 1f;
            var self = new CableSelfCollision();
            float radius = 0.004f;
            for (int it = 0; it < 60; it++) self.Solve(pos, prev, invMass, pos.Length, radius, 2, 0f);
            for (int i = 0; i <= 10; i++) Assert.AreEqual(prev[i], pos[i]);
            Assert.That(CableSelfCollision.MinSegmentDistance(pos, pos.Length, 2), Is.GreaterThan(2f * radius * 0.95f));
        }

        // ---------- 太さと硬さ ----------

        /// <summary>根元を水平に固定して宙に突き出した 0.6m のケーブルの、落ち着いたあとの先端の位置</summary>
        private static Vector3 CantileverTip(float diameter, float stiffness, float segmentLength)
        {
            var settings = new CableSettings
            {
                cableLength = 0.6f, diameter = diameter, segmentLength = segmentLength, bendStiffness = stiffness, shapeMemory = 0f,
                selfCollision = false, environmentCollision = false, useFloorPlane = false, maxSteps = 3000,
            };
            int n = settings.SegmentCount;
            float step = settings.cableLength / n;
            var positions = new Vector3[n + 1];
            var pinned = new bool[n + 1];
            for (int i = 0; i <= n; i++) positions[i] = new Vector3(i * step, 0, 0);
            pinned[0] = true;
            pinned[1] = true;
            using (var solver = new CableSimulationSolver(settings, positions, pinned, null))
            {
                while (!solver.Finished) solver.Step();
                Assert.AreEqual(0.6f, solver.CurrentLength, 0.012f, "長さが変わった");
                return solver.Pos[n];
            }
        }

        [Test]
        public void Stiffness_ThickerAndHarderCable_DroopsLess()
        {
            Vector3 thin = CantileverTip(0.004f, 0.25f, 0.02f);
            Vector3 medium = CantileverTip(0.008f, 0.5f, 0.02f);
            Vector3 hard = CantileverTip(0.008f, 0.9f, 0.02f);
            Vector3 trunk = CantileverTip(0.018f, 0.9f, 0.02f);
            // 細くて柔らかいケーブルは根元からほぼ真下に垂れ、太くて硬いケーブルは先まで張り出す
            Assert.That(thin.x, Is.LessThan(0.08f));
            Assert.That(medium.x, Is.GreaterThan(thin.x + 0.03f));
            Assert.That(hard.x, Is.GreaterThan(medium.x + 0.1f), "同じ太さなら、硬いほうが張り出す");
            Assert.That(trunk.x, Is.GreaterThan(hard.x + 0.1f), "同じ硬さなら、太いほうが張り出す");
            Assert.That(trunk.y, Is.GreaterThan(-0.3f));
        }

        [Test]
        public void Stiffness_DoesNotDependOnSegmentLength()
        {
            Vector3 fine = CantileverTip(0.008f, 0.9f, 0.01f);
            Vector3 coarse = CantileverTip(0.008f, 0.9f, 0.04f);
            Assert.That(Vector3.Distance(fine, coarse), Is.LessThan(0.04f));
        }

        [Test]
        public void Stiffness_DerivedValues_GrowWithDiameterAndStiffness()
        {
            var thin = new CableSettings { diameter = 0.004f, bendStiffness = 0.25f, loopRadius = 0.06f, meanderWavelength = 0.45f };
            var trunk = new CableSettings { diameter = 0.018f, bendStiffness = 0.9f, loopRadius = 0.06f, meanderWavelength = 0.45f };
            Assert.That(thin.SelfSupportLength, Is.InRange(0.03f, 0.08f));
            Assert.That(trunk.SelfSupportLength, Is.InRange(0.3f, 0.5f));
            Assert.That(trunk.MinBendRadius, Is.GreaterThan(thin.MinBendRadius * 3f));
            // 細いケーブルは設定どおり、太く硬いケーブルは下限で大きくなる
            Assert.AreEqual(0.06f, thin.EffectiveLoopRadius, 1e-6f);
            Assert.AreEqual(0.45f, thin.EffectiveMeanderWavelength, 1e-6f);
            Assert.That(trunk.EffectiveLoopRadius, Is.GreaterThan(0.3f));
            Assert.That(trunk.EffectiveMeanderWavelength, Is.GreaterThan(2f));
        }

        /// <summary>高さ 0.4m の台（x が 0.3 まで）から床へ降りるケーブルの初期形状</summary>
        private static Vector3[] DropShape(float diameter, float stiffness)
        {
            var settings = new CableSettings
            {
                cableLength = 2f, diameter = diameter, segmentLength = 0.02f, bendStiffness = stiffness,
                meanderStrength = 0f, loopAmount = 0f, curlStrength = 0f, selfCollision = false,
            };
            float r = settings.Radius;
            var points = new List<CableControlPoint>
            {
                new CableControlPoint { position = new Vector3(0, 0.4f + r, 0), pinned = true },
                new CableControlPoint { position = new Vector3(1.5f, r, 0), pinned = true },
            };
            CableShapeInitializer.GroundSampler ground = (Vector3 position, float fromY, out float groundY) =>
            {
                groundY = position.x < 0.3f && fromY >= 0.4f ? 0.4f : 0f;
                return true;
            };
            var result = CableShapeInitializer.Generate(settings, points, ground);
            Assert.IsNotNull(result.positions, result.warning);
            return result.positions;
        }

        /// <summary>いちばん急な区間の傾き（度）。真下に落ちていれば 90</summary>
        private static float SteepestSlope(Vector3[] p)
        {
            float steepest = 0f;
            for (int i = 1; i < p.Length; i++)
            {
                Vector3 d = p[i] - p[i - 1];
                float horizontal = new Vector2(d.x, d.z).magnitude;
                steepest = Mathf.Max(steepest, Mathf.Atan2(Mathf.Abs(d.y), horizontal) * Mathf.Rad2Deg);
            }
            return steepest;
        }

        [Test]
        public void Generate_Drop_StiffCableArcsDown_SoftCableFallsStraight()
        {
            Vector3[] soft = DropShape(0.004f, 0.25f);
            Vector3[] stiff = DropShape(0.018f, 0.9f);
            Assert.That(SteepestSlope(soft), Is.GreaterThan(85f), "細いケーブルは縁のすぐ先で真下に落ちる");
            Assert.That(SteepestSlope(stiff), Is.LessThan(80f), "太いケーブルは弧を描いて降りる");
            // 太いケーブルは、縁から 15cm 先でもまだ宙にある
            bool inAir = false;
            foreach (Vector3 q in stiff)
            {
                if (q.x > 0.45f && q.x < 0.55f && q.y > 0.1f) inAir = true;
                Assert.That(q.y, Is.GreaterThan(0.009f - 1e-4f), "床より下がった");
            }
            Assert.IsTrue(inAir);
        }

        [Test]
        public void Generate_FloorToDesk_ClimbsAtEdgeInsteadOfPassingThroughTop()
        {
            // 机：天板の上面は 0.74m、奥行きは z が 0.35 まで。下は空いている（低い所から見下ろすと床が見える）
            var settings = new CableSettings
            {
                cableLength = 1.6f, diameter = 0.007f, segmentLength = 0.02f, bendStiffness = 0.5f,
                meanderStrength = 0f, loopAmount = 0f, curlStrength = 0f, selfCollision = false,
            };
            float r = settings.Radius;
            var points = new List<CableControlPoint>
            {
                new CableControlPoint { position = new Vector3(0f, r, 0.95f), pinned = true },
                new CableControlPoint { position = new Vector3(0f, 0.785f, 0.13f), pinned = true },
            };
            CableShapeInitializer.GroundSampler ground = (Vector3 position, float fromY, out float groundY) =>
            {
                groundY = position.z < 0.35f && fromY >= 0.74f ? 0.74f : 0f;
                return true;
            };
            var result = CableShapeInitializer.Generate(settings, points, ground);
            Assert.IsNotNull(result.positions, result.warning);
            foreach (Vector3 q in result.positions)
            {
                // 机の下（縁より 2cm 以上奥）に、天板より低い点があれば、天板を下から突き抜けている
                if (q.z < 0.33f) Assert.That(q.y, Is.GreaterThan(0.74f - 1e-3f), "机の下へ潜り込んだ (z=" + q.z + ")");
            }
        }

        // ---------- 端子 ----------

        private static CableMeshOptions ConnectorOptions(CableConnectorType start, CableConnectorType end)
        {
            return new CableMeshOptions
            {
                radius = 0.0025f, radialSegments = 8, sampleSpacing = 0f, simplifyTolerance = 0f, capRings = 0,
                startConnector = start, endConnector = end, connectorScale = 1f,
            };
        }

        // ---------- ほかのケーブルに沿わせる ----------

        // 元のケーブル：床に寝た、x 方向にまっすぐな 1 m（半径 4 mm）
        private const float FOLLOW_LEADER_RADIUS = 0.004f;
        private static Vector3[] FollowLeader()
        {
            var line = new Vector3[11];
            for (int i = 0; i <= 10; i++) line[i] = new Vector3(i * 0.1f, FOLLOW_LEADER_RADIUS, 0f);
            return line;
        }

        [Test]
        public void Follow_Path_RunsBesideLeader_OnEndpointSide_LeavingTheEnds()
        {
            const float r = 0.003f;
            Vector3[] path;
            float side;
            string error;
            Assert.IsTrue(CableFollow.TryBuildPath(FollowLeader(), FOLLOW_LEADER_RADIUS, FOLLOW_LEADER_RADIUS, r,
                new Vector3(0f, r, 0.05f), new Vector3(1f, r, 0.05f), out path, out side, out error), error);
            float offset = FOLLOW_LEADER_RADIUS + r;
            foreach (Vector3 p in path)
            {
                // 端点のある側（+z）に、太さぶんずれて並び、同じ床に寝る
                Assert.AreEqual(offset, p.z, 1e-3f);
                Assert.AreEqual(r, p.y, 1e-4f);
            }
            // 両端の近くは沿わず、端点へ向かう余地を残す
            Assert.That(path[0].x, Is.GreaterThan(0.15f));
            Assert.That(path[path.Length - 1].x, Is.LessThan(0.85f));
            Assert.That(path[0].x, Is.LessThan(path[path.Length - 1].x), "始点に近い側から並ぶ");

            // 端点が反対側なら、反対側に並ぶ。元のケーブルの向きが逆でも、始点に近い側から並ぶ
            Vector3[] reversed = FollowLeader();
            System.Array.Reverse(reversed);
            Assert.IsTrue(CableFollow.TryBuildPath(reversed, FOLLOW_LEADER_RADIUS, FOLLOW_LEADER_RADIUS, r,
                new Vector3(0f, r, -0.05f), new Vector3(1f, r, -0.05f), out path, out side, out error), error);
            Assert.AreEqual(-offset, path[0].z, 1e-3f);
            Assert.That(path[0].x, Is.LessThan(path[path.Length - 1].x));
        }

        [Test]
        public void Follow_Path_TripleFollower_IsShiftedByItsWholeWidth()
        {
            // 沿わせる側が 3 本並び。横へは 3 本ぶんの幅だけずらし、高さは 1 本の半径で床に寝る
            var s = new CableSettings { diameter = 0.004f, tripleCord = true };
            Assert.IsTrue(s.TripleCordActive, "3 本並びが使える設定");
            float halfWidth = CableFollow.HalfWidth(s);
            Assert.AreEqual(s.Radius + s.diameter, halfWidth, 1e-6f);
            Vector3[] path;
            float side;
            string error;
            Assert.IsTrue(CableFollow.TryBuildPath(FollowLeader(), FOLLOW_LEADER_RADIUS, FOLLOW_LEADER_RADIUS, halfWidth, s.Radius,
                new Vector3(0f, s.Radius, 0.05f), new Vector3(1f, s.Radius, 0.05f), out path, out side, out error), error);
            foreach (Vector3 p in path)
            {
                Assert.AreEqual(FOLLOW_LEADER_RADIUS + halfWidth, p.z, 1e-3f, "両脇の線が元のケーブルに重ならない");
                Assert.AreEqual(s.Radius, p.y, 1e-4f);
            }
            // 1 本のケーブルは、これまでどおり半径ぶん
            Assert.AreEqual(new CableSettings { diameter = 0.004f }.Radius, CableFollow.HalfWidth(new CableSettings { diameter = 0.004f }), 1e-6f);
        }

        [Test]
        public void Follow_Path_OnWall_IsShiftedAlongTheWall()
        {
            // 壁（+Z を向いた面）に沿って横に走るケーブル。ずらす向きは壁の中でも宙でもなく、壁に沿った上下。
            // 端点が下にあるので、下へずらす。壁からの離れ具合は、太さの差だけ合わせる（壁に寝る）
            var leader = new Vector3[11];
            for (int i = 0; i <= 10; i++) leader[i] = new Vector3(i * 0.1f, 1f, FOLLOW_LEADER_RADIUS);
            const float radius = 0.003f;
            System.Func<Vector3, Vector3, Vector3> wall = (p, t) => Vector3.forward;
            Vector3[] path;
            float side;
            string error;
            Assert.IsTrue(CableFollow.TryBuildPath(leader, FOLLOW_LEADER_RADIUS, FOLLOW_LEADER_RADIUS, radius, radius, wall,
                new Vector3(0f, 0.9f, radius), new Vector3(1f, 0.9f, radius), out path, out side, out error), error);
            float offset = FOLLOW_LEADER_RADIUS + radius;
            foreach (Vector3 p in path)
            {
                Assert.AreEqual(radius, p.z, 1e-4f, "壁に寝る（壁の中にも、手前の宙にも出ない）");
                Assert.Less(p.y, 1f - offset + 1e-3f, "壁に沿って、端点のある下へずれる");
                Assert.Greater(p.y, 1f - offset - 1e-3f);
            }
        }

        [Test]
        public void Follow_FindRestNormal_FindsWallAndPrefersFloorInTheCorner()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(4f, 1f, 4f);
            // 表の面が z = 0 で +Z を向く壁
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0f, 1f, -0.5f);
            wall.transform.localScale = new Vector3(4f, 2f, 1f);
            try
            {
                Physics.SyncTransforms();
                Vector3 onWall = CableFollow.FindRestNormal(new Vector3(0f, 1f, FOLLOW_LEADER_RADIUS), Vector3.right, FOLLOW_LEADER_RADIUS, ~0);
                Assert.Greater(onWall.z, 0.9f, "壁の法線");
                Vector3 corner = CableFollow.FindRestNormal(new Vector3(0f, FOLLOW_LEADER_RADIUS, FOLLOW_LEADER_RADIUS), Vector3.right, FOLLOW_LEADER_RADIUS, ~0);
                Assert.Greater(corner.y, 0.9f, "床と壁の角では床");
                Vector3 air = CableFollow.FindRestNormal(new Vector3(0f, 1f, 1f), Vector3.right, FOLLOW_LEADER_RADIUS, ~0);
                Assert.AreEqual(Vector3.zero, air, "宙では見つからない");
            }
            finally
            {
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(wall);
            }
        }

        [Test]
        public void ReverseEnds_SwapsEndsAndKeepsTheRoute()
        {
            var data = ScriptableObject.CreateInstance<CableData>();
            try
            {
                const float cableRadius = 0.003f;
                var start = new CableControlPoint { position = Vector3.zero, useDirection = true, direction = Vector3.up };
                var end = new CableControlPoint { position = new Vector3(1.2f, 0f, 0f) };
                CableControlPoint wrap = CableWrap.Create(new Vector3(0.3f, 0f, 0.2f), new Vector3(0.3f, 0.4f, 0.2f), 0.02f, Vector3.zero);
                wrap.wrapJitter = 0f;
                wrap.wrapTurns = -0.75f; // 端数の巻きで、巻き終わりの向きも確かめる（1 巻き以下なら、ばらつき 0 で軸方向の進みが等間隔）
                var followPath = new[] { new Vector3(0.6f, 0f, 0f), new Vector3(0.7f, 0f, 0f), new Vector3(0.8f, 0f, 0f) };
                var follow = new CableControlPoint { position = followPath[0], followPath = (Vector3[])followPath.Clone(), followName = "Leader", followSide = 1f };
                data.controlPoints.AddRange(new[] { start, wrap, follow, end });
                data.fromPath = "Desk/Port_A";
                data.toPath = "Floor/Port_B";
                data.positions = new[] { Vector3.zero, Vector3.right };
                List<Vector3> wrapBefore = CableWrap.BuildPath(wrap, cableRadius, 1);

                data.ReverseEnds();

                var cps = data.controlPoints;
                Assert.AreSame(end, cps[0], "終点だった点が始点になる");
                Assert.AreSame(start, cps[3]);
                Assert.AreEqual(Vector3.up, cps[3].direction, "端の向き（端から伸びる向き）はそのまま");
                Assert.AreEqual("Floor/Port_B", data.fromPath, "つなぐ先の記録も入れ替わる");
                Assert.AreEqual("Desk/Port_A", data.toPath);
                Assert.IsFalse(data.HasShape, "端子の長さが端ごとに違うので、形は作り直す");

                Assert.AreSame(follow, cps[1]);
                Assert.AreEqual(followPath[2], follow.followPath[0], "沿わせた経路は反対からたどる");
                Assert.AreEqual(follow.followPath[0], follow.position);
                Assert.AreEqual(-1f, follow.followSide, "経路の向きが逆なので、ずらした側の符号も逆");

                Assert.AreSame(wrap, cps[2]);
                Assert.AreEqual(-0.75f, wrap.wrapTurns, "螺旋の巻きの向きは、どちらの端からたどっても同じ");
                List<Vector3> wrapAfter = CableWrap.BuildPath(wrap, cableRadius, 1);
                Assert.AreEqual(wrapBefore.Count, wrapAfter.Count);
                for (int i = 0; i < wrapAfter.Count; i++)
                {
                    Assert.Less(Vector3.Distance(wrapBefore[wrapBefore.Count - 1 - i], wrapAfter[i]), 1e-4f, "同じ螺旋を逆からたどる（" + i + "）");
                }

                // もう一度入れ替えると元に戻る
                data.ReverseEnds();
                Assert.AreSame(start, data.controlPoints[0]);
                Assert.AreEqual(followPath[0], follow.followPath[0]);
                Assert.AreEqual(1f, follow.followSide);
                Assert.AreEqual("Desk/Port_A", data.fromPath);
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Follow_Path_FailsWhenEndsAreAtTheSamePlace()
        {
            Vector3[] path;
            float side;
            string error;
            Assert.IsFalse(CableFollow.TryBuildPath(FollowLeader(), FOLLOW_LEADER_RADIUS, FOLLOW_LEADER_RADIUS, 0.003f,
                new Vector3(0.5f, 0f, 0.05f), new Vector3(0.55f, 0f, 0.05f), out path, out side, out error));
            Assert.IsNotEmpty(error);
        }

        [Test]
        public void Follow_Path_SkipsInnerCornerPoints()
        {
            // 直角に曲がる元のケーブル。内側に沿わせても、元のケーブルに食い込む点は作らない
            var leader = new[] { new Vector3(0f, 0.004f, 0f), new Vector3(0.5f, 0.004f, 0f), new Vector3(0.5f, 0.004f, 0.5f) };
            Vector3[] path;
            float side;
            string error;
            Assert.IsTrue(CableFollow.TryBuildPath(leader, 0.004f, 0.004f, 0.004f,
                new Vector3(0f, 0.004f, 0.05f), new Vector3(0.45f, 0.004f, 0.5f), out path, out side, out error), error);
            var line = new System.Collections.Generic.List<Vector3>(CableMath.ResampleUniform(new System.Collections.Generic.List<Vector3>(leader), 101));
            foreach (Vector3 p in path)
            {
                float nearest = float.PositiveInfinity;
                foreach (Vector3 q in line) nearest = Mathf.Min(nearest, Vector3.Distance(p, q));
                Assert.That(nearest, Is.GreaterThan(0.008f * 0.8f), "食い込んだ点 " + p);
            }
        }

        [Test]
        public void Follow_Generate_KeepsPathFixed_AndPutsSlackOnlyAtTheEnds()
        {
            CableData data = CreateData(new Vector3(0f, 0f, 0.05f), new Vector3(1f, 0f, 0.05f), 1.2f, 3);
            try
            {
                float r = data.settings.Radius;
                Vector3[] path;
                float side;
                string error;
                Assert.IsTrue(CableFollow.TryBuildPath(FollowLeader(), FOLLOW_LEADER_RADIUS, FOLLOW_LEADER_RADIUS, r,
                    data.controlPoints[0].position, data.controlPoints[1].position, out path, out side, out error), error);
                // 前の中間点は置き換える
                data.controlPoints.Insert(1, new CableControlPoint { position = new Vector3(0.5f, r, 0.3f), pinned = true });
                Assert.AreEqual(1, CableFollow.Apply(data, path, side, "Leader"));
                Assert.AreEqual(3, data.controlPoints.Count);
                Assert.IsTrue(CableFollow.IsValid(data.controlPoints[1]));
                // 沿わない区間のうねりは、元のケーブル（-z）から離れる側（+z）へ出す
                Assert.That(CableFollow.Outward(data.controlPoints[1], true).z, Is.GreaterThan(0.9f));
                Assert.That(CableFollow.Outward(data.controlPoints[1], false).z, Is.GreaterThan(0.9f));

                // たるみは、沿わない両端の区間にだけ足す
                float pathLength = CableMath.PolylineLength(path, path.Length);
                float free = Vector3.Distance(data.controlPoints[0].position, path[0]) +
                             Vector3.Distance(path[path.Length - 1], data.controlPoints[2].position);
                Assert.AreEqual(pathLength + free * 1.2f,
                    CableShapeInitializer.AutoLength(data.settings, data.controlPoints, 0.2f), 0.02f);

                data.autoLength = true;
                data.lengthSlack = 0.2f;
                data.ApplyAutoLength();
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                // 沿う区間の粒子は、経路の上にあって動かない
                int onPath = 0;
                for (int i = 0; i < data.positions.Length; i++)
                {
                    Vector3 p = data.positions[i];
                    if (p.x < 0.3f || p.x > 0.7f) continue;
                    Assert.AreEqual(FOLLOW_LEADER_RADIUS + r, p.z, 2e-3f, "粒子 " + i);
                    Assert.IsTrue(data.IsPinned(i), "粒子 " + i);
                    onPath++;
                }
                Assert.That(onPath, Is.GreaterThan(5));
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Follow_PointIsCopiedAndTransformedWithTheCable()
        {
            var cp = new CableControlPoint { followPath = new[] { Vector3.zero, Vector3.right }, followName = "A" };
            CableControlPoint copy = cp.Clone();
            copy.followPath[1] = Vector3.up;
            Assert.AreEqual(Vector3.right, cp.followPath[1], "写しを変えても元は変わらない");

            var data = ScriptableObject.CreateInstance<CableData>();
            try
            {
                data.EnsureEndpoints(Vector3.zero, Vector3.right);
                data.controlPoints.Insert(1, cp);
                data.TransformAll(Matrix4x4.Translate(new Vector3(0f, 0f, 2f)));
                Assert.AreEqual(new Vector3(1f, 0f, 2f), data.controlPoints[1].followPath[1]);
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        // ---------- 3 本並び ----------

        private static CableMeshOptions TripleOptions(CableConnectorType connector)
        {
            CableMeshOptions options = ConnectorOptions(connector, connector);
            options.sampleSpacing = 0.01f;
            options.tripleCord = true;
            options.tripleSplitLength = 0.12f;
            options.tripleJackPitch = 0.016f;
            return options;
        }

        private static readonly Vector3[] TRIPLE_STRAIGHT = { Vector3.zero, new Vector3(0.25f, 0, 0), new Vector3(0.5f, 0, 0) };

        [Test]
        public void Triple_Submeshes_OneCordThenThreePlugs()
        {
            CableMeshStats stats;
            Mesh plugged = CableMeshBuilder.Build(TRIPLE_STRAIGHT, TRIPLE_STRAIGHT.Length, TripleOptions(CableConnectorType.Rca), null, out stats);
            Mesh bare = CableMeshBuilder.Build(TRIPLE_STRAIGHT, TRIPLE_STRAIGHT.Length, TripleOptions(CableConnectorType.None), null, out stats);
            try
            {
                Assert.AreEqual(1 + 3, plugged.subMeshCount);
                Assert.AreEqual(1, bare.subMeshCount);
                for (int i = 0; i < plugged.subMeshCount; i++) Assert.That(plugged.GetIndices(i).Length, Is.GreaterThan(0), "submesh " + i);
            }
            finally
            {
                Object.DestroyImmediate(plugged);
                Object.DestroyImmediate(bare);
            }
        }

        [Test]
        public void Triple_StatsCountsSixPlugs()
        {
            CableMeshStats stats;
            Mesh mesh = CableMeshBuilder.Build(TRIPLE_STRAIGHT, TRIPLE_STRAIGHT.Length, TripleOptions(CableConnectorType.Rca), null, out stats);
            try
            {
                Assert.AreEqual(6, stats.connectorCount);
                Assert.AreEqual(mesh.vertexCount, stats.vertexCount);
                Assert.That(stats.length, Is.GreaterThan(0.3f));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Triple_Materials_MatchSubmeshCount()
        {
            CableData data = CreateData(new Vector3(0, 0, 0), new Vector3(0.5f, 0, 0), 0.6f, 3);
            try
            {
                data.settings.startConnector = CableConnectorType.Rca;
                data.settings.endConnector = CableConnectorType.Rca;
                data.settings.diameter = 0.004f;
                data.settings.tripleCord = true;
                Assert.IsTrue(data.settings.TripleCordActive);
                data.settings.color = CableColor.Black;
                CableMeshStats stats;
                Mesh mesh = CableMeshBuilder.Build(TRIPLE_STRAIGHT, TRIPLE_STRAIGHT.Length, data.settings.ToMeshOptions(), null, out stats);
                try
                {
                    Assert.AreEqual(4, mesh.subMeshCount);
                    Material[] materials = CablePipeline.GetMaterials(data, mesh);
                    Assert.AreEqual(mesh.subMeshCount, materials.Length);
                    // 線は 3 本ともケーブルの色、端子は胴も帯も黄・白・赤
                    Assert.AreSame(CableMaterialLibrary.ResolveCable(data.material, CableColor.Black), materials[0]);
                    Assert.AreSame(CableMaterialLibrary.ResolveConnector(data.connectorMaterial, CableConnectorColor.Yellow, CableColor.Yellow), materials[1]);
                    Assert.AreSame(CableMaterialLibrary.ResolveConnector(data.connectorMaterial, CableConnectorColor.White, CableColor.White), materials[2]);
                    Assert.AreSame(CableMaterialLibrary.ResolveConnector(data.connectorMaterial, CableConnectorColor.Red, CableColor.Red), materials[3]);
                }
                finally
                {
                    Object.DestroyImmediate(mesh);
                }
                // L字の端子とは一緒に使えない
                data.settings.endConnector = CableConnectorType.DcPlugL;
                Assert.IsFalse(data.settings.TripleCordActive);
                Assert.IsFalse(data.settings.ToMeshOptions().tripleCord);
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        // サブメッシュの頂点のうち、x が範囲の中にあるものの z・y の中心
        private static Vector2 PlugCenterZY(Mesh mesh, int subMesh, float xMin, float xMax)
        {
            Vector3[] vertices = mesh.vertices;
            int[] indices = mesh.GetIndices(subMesh);
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            foreach (int index in indices)
            {
                Vector3 v = vertices[index];
                if (v.x < xMin || v.x > xMax) continue;
                min = Vector2.Min(min, new Vector2(v.z, v.y));
                max = Vector2.Max(max, new Vector2(v.z, v.y));
            }
            Assert.That(min.x, Is.LessThan(float.MaxValue), "範囲に頂点が無い");
            return (min + max) * 0.5f;
        }

        [Test]
        public void Triple_Plugs_AreSpacedByJackPitchPerpendicularToCable()
        {
            CableMeshOptions options = TripleOptions(CableConnectorType.Rca);
            CableMeshStats stats;
            Mesh mesh = CableMeshBuilder.Build(TRIPLE_STRAIGHT, TRIPLE_STRAIGHT.Length, options, null, out stats);
            try
            {
                // 端子のサブメッシュは 1〜3（黄・白・赤）。始点側は x が小さい側、終点側は大きい側
                for (int end = 0; end < 2; end++)
                {
                    float xMin = end == 0 ? -0.1f : 0.35f;
                    float xMax = end == 0 ? 0.15f : 0.6f;
                    Vector2 yellow = PlugCenterZY(mesh, 1, xMin, xMax);
                    Vector2 white = PlugCenterZY(mesh, 2, xMin, xMax);
                    Vector2 red = PlugCenterZY(mesh, 3, xMin, xMax);
                    // 水平（y が同じ）で、ケーブルに直交する向き（z）に、間隔 pitch で並ぶ
                    Assert.AreEqual(white.y, yellow.y, 1e-3f);
                    Assert.AreEqual(white.y, red.y, 1e-3f);
                    Assert.AreEqual(options.tripleJackPitch, Mathf.Abs(yellow.x - white.x), 2e-3f);
                    Assert.AreEqual(options.tripleJackPitch, Mathf.Abs(red.x - white.x), 2e-3f);
                    // 黄と赤は、白をはさんで反対側
                    Assert.That((yellow.x - white.x) * (red.x - white.x), Is.LessThan(0f));
                }
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Triple_Off_KeepsSingleCordOutput()
        {
            CableMeshOptions plain = ConnectorOptions(CableConnectorType.Rca, CableConnectorType.Rca);
            plain.sampleSpacing = 0.01f;
            CableMeshOptions off = plain;
            off.tripleCord = false;
            off.tripleSplitLength = 0.3f;
            off.tripleJackPitch = 0.05f;
            CableMeshStats a, b;
            Mesh meshA = CableMeshBuilder.Build(TRIPLE_STRAIGHT, TRIPLE_STRAIGHT.Length, plain, null, out a);
            Mesh meshB = CableMeshBuilder.Build(TRIPLE_STRAIGHT, TRIPLE_STRAIGHT.Length, off, null, out b);
            try
            {
                Assert.AreEqual(2, meshA.subMeshCount);
                Assert.AreEqual(meshA.subMeshCount, meshB.subMeshCount);
                Assert.AreEqual(a.vertexCount, b.vertexCount);
                Assert.AreEqual(a.triangleCount, b.triangleCount);
                Assert.AreEqual(a.length, b.length, 1e-6f);
                CollectionAssert.AreEqual(meshA.vertices, meshB.vertices);
            }
            finally
            {
                Object.DestroyImmediate(meshA);
                Object.DestroyImmediate(meshB);
            }
        }

        // サブメッシュの頂点の UV の v が、範囲 [min, max] に入る数
        private static int CountUvV(Mesh mesh, int subMesh, float min, float max)
        {
            var uvs = new List<Vector2>();
            mesh.GetUVs(0, uvs);
            var seen = new HashSet<int>(mesh.GetIndices(subMesh));
            int count = 0;
            foreach (int index in seen)
            {
                if (uvs[index].y >= min - 1e-5f && uvs[index].y <= max + 1e-5f) count++;
            }
            return count;
        }

        [Test]
        public void Triple_RcaPlugs_HaveColoredPlasticBody_SingleRcaKeepsKnurl()
        {
            // テクスチャの帯：ローレット 0.006〜0.244、溝 0.256〜0.304、樹脂 0.492〜0.498、ゴム 0.516〜0.584
            CableMeshStats stats;
            Mesh triple = CableMeshBuilder.Build(TRIPLE_STRAIGHT, TRIPLE_STRAIGHT.Length, TripleOptions(CableConnectorType.Rca), null, out stats);
            CableMeshOptions singleOptions = ConnectorOptions(CableConnectorType.Rca, CableConnectorType.Rca);
            singleOptions.sampleSpacing = 0.01f;
            Mesh single = CableMeshBuilder.Build(TRIPLE_STRAIGHT, TRIPLE_STRAIGHT.Length, singleOptions, null, out stats);
            try
            {
                // 3 本並び：端子のサブメッシュ（1〜3）は、金属のローレットと溝を使わず、胴の色が付く樹脂とゴムを使う
                for (int sub = 1; sub <= 3; sub++)
                {
                    Assert.AreEqual(0, CountUvV(triple, sub, 0.006f, 0.244f), "ローレット submesh " + sub);
                    Assert.AreEqual(0, CountUvV(triple, sub, 0.256f, 0.304f), "溝 submesh " + sub);
                    Assert.That(CountUvV(triple, sub, 0.492f, 0.498f), Is.GreaterThan(0), "樹脂 submesh " + sub);
                    Assert.That(CountUvV(triple, sub, 0.516f, 0.584f), Is.GreaterThan(0), "ゴム submesh " + sub);
                }
                // ふつうの RCA は前のまま（保存済みのケーブルの見た目を変えない）
                Assert.That(CountUvV(single, 1, 0.006f, 0.244f), Is.GreaterThan(0));
                Assert.That(CountUvV(single, 1, 0.256f, 0.304f), Is.GreaterThan(0));
            }
            finally
            {
                Object.DestroyImmediate(triple);
                Object.DestroyImmediate(single);
            }
        }

        [Test]
        public void Triple_Preset_HasCategoryAndTurnsOnTripleCord()
        {
            CablePresets.Preset preset = CablePresets.Find("AV ケーブル");
            Assert.IsNotNull(preset);
            Assert.IsTrue(CablePresets.HasCategory(preset));
            var settings = new CableSettings();
            preset.apply(settings);
            Assert.IsTrue(settings.tripleCord);
            Assert.IsTrue(settings.TripleCordActive);
            // 別の種類に切り替えると、3 本並びは戻る
            CablePresets.ResetTypeFields(settings);
            Assert.IsFalse(settings.tripleCord);
        }

        [Test]
        public void Connector_BothEnds_AddsSecondSubmeshFacingOutward()
        {
            CableMeshOptions options = ConnectorOptions(CableConnectorType.Rca, CableConnectorType.Rca);
            var points = new[] { Vector3.zero, new Vector3(0.25f, 0, 0), new Vector3(0.5f, 0, 0) };
            CableMeshStats stats;
            Mesh mesh = CableMeshBuilder.Build(points, points.Length, options, null, out stats);
            try
            {
                Assert.AreEqual(2, mesh.subMeshCount);
                Assert.AreEqual(2, stats.connectorCount);
                float trim = CableConnectorBuilder.GetTrimLength(CableConnectorType.Rca, 1f, options.radius);
                Assert.That(trim, Is.GreaterThan(0.02f));
                Assert.AreEqual(0.5f - 2f * trim, stats.length, 1e-4f);

                // 端点はつばの面。ピンはそこから先へ出る（端点より外側へ 1〜2cm）
                Assert.That(mesh.bounds.min.x, Is.InRange(-0.02f, -0.01f));
                Assert.That(mesh.bounds.max.x, Is.InRange(0.51f, 0.52f));

                // 端子の面はどれも表向き（面の向きと頂点法線が同じ側）。筒の内側も含む
                Vector3[] vertices = mesh.vertices;
                Vector3[] normals = mesh.normals;
                int[] triangles = mesh.GetTriangles(1);
                Assert.That(triangles.Length, Is.GreaterThan(0));
                int checkedCount = 0;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    Vector3 a = vertices[triangles[i]];
                    Vector3 b = vertices[triangles[i + 1]];
                    Vector3 c = vertices[triangles[i + 2]];
                    Vector3 face = Vector3.Cross(b - a, c - a);
                    // 面積が小さいので normalized は使わない（1e-5 未満はゼロにされる）
                    if (face.magnitude < 1e-12f) continue; // 先端の中心など、つぶれた三角形
                    Vector3 average = normals[triangles[i]] + normals[triangles[i + 1]] + normals[triangles[i + 2]];
                    Assert.That(Vector3.Dot(face / face.magnitude, average.normalized), Is.GreaterThan(0.9f), "裏返った面がある: " + i / 3);
                    checkedCount++;
                }
                Assert.That(checkedCount, Is.GreaterThan(100));

                // UV の v はテクスチャの範囲に収まる
                Vector2[] uvs = mesh.uv;
                foreach (int index in triangles)
                {
                    Assert.That(uvs[index].y, Is.InRange(0f, 1f));
                }
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Connector_EveryType_FacesOutwardAndFitsCable()
        {
            foreach (CableConnectorType type in System.Enum.GetValues(typeof(CableConnectorType)))
            {
                // 登録した端子は、形を定義から取るので CableCustomConnectorTests で確かめる
                if (type == CableConnectorType.None || type == CableConnectorType.Custom) continue;
                // 細いケーブルと、入口に通らない太いケーブルの両方で確かめる
                foreach (float radius in new[] { 0.002f, 0.012f })
                {
                    CableMeshOptions options = ConnectorOptions(type, CableConnectorType.None);
                    options.radius = radius;
                    options.startConnectorRoll = 30f;
                    var points = new[] { Vector3.zero, new Vector3(0.5f, 0.1f, 0), new Vector3(1f, 0, 0.2f) };
                    CableMeshStats stats;
                    Mesh mesh = CableMeshBuilder.Build(points, points.Length, options, null, out stats);
                    try
                    {
                        string label = type + " r=" + radius;
                        Assert.AreEqual(2, mesh.subMeshCount, label);
                        Assert.AreEqual(1, stats.connectorCount, label);
                        float scale = CableConnectorBuilder.GetEffectiveScale(type, 1f, radius);
                        Assert.That(scale, radius > 0.011f ? Is.GreaterThan(1f) : Is.EqualTo(1f), label);
                        Assert.That(CableConnectorBuilder.GetTrimLength(type, 1f, radius), Is.GreaterThan(0.02f), label);

                        Vector3[] vertices = mesh.vertices;
                        Vector3[] normals = mesh.normals;
                        Vector2[] uvs = mesh.uv;
                        int[] triangles = mesh.GetTriangles(1);
                        Assert.That(triangles.Length, Is.GreaterThan(300), label);
                        for (int i = 0; i < triangles.Length; i += 3)
                        {
                            Vector3 a = vertices[triangles[i]];
                            Vector3 b = vertices[triangles[i + 1]];
                            Vector3 c = vertices[triangles[i + 2]];
                            Vector3 face = Vector3.Cross(b - a, c - a);
                            Assert.That(face.magnitude, Is.GreaterThan(1e-14f), label + " つぶれた三角形: " + i / 3);
                            Vector3 average = normals[triangles[i]] + normals[triangles[i + 1]] + normals[triangles[i + 2]];
                            Assert.That(Vector3.Dot(face / face.magnitude, average.normalized), Is.GreaterThan(0.5f),
                                label + " 裏返った面: " + i / 3);
                        }
                        foreach (int index in triangles)
                        {
                            Assert.That(normals[index].magnitude, Is.InRange(0.99f, 1.01f), label);
                            Assert.That(uvs[index].x, Is.InRange(0f, 1f), label);
                            Assert.That(uvs[index].y, Is.InRange(0f, 1f), label);
                        }
                    }
                    finally
                    {
                        Object.DestroyImmediate(mesh);
                    }
                }
            }
        }

        // ---------- L字の端子 ----------

        /// <summary>点が、origin から dir の向きの線の上（誤差 1e-4 m）で、距離が (tMin, tMax] にあるか</summary>
        private static bool HasPointOnRay(Vector3[] positions, Vector3 origin, Vector3 dir, float tMin, float tMax)
        {
            foreach (Vector3 p in positions)
            {
                float t = Vector3.Dot(p - origin, dir);
                if (t <= tMin || t > tMax) continue;
                if ((p - (origin + dir * t)).magnitude < 1e-4f) return true;
            }
            return false;
        }

        /// <summary>端子のサブメッシュ（2 つ目）の頂点を、重複なしで集める</summary>
        private static List<Vector3> ConnectorVertices(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            var used = new HashSet<int>(mesh.GetTriangles(1));
            var result = new List<Vector3>();
            foreach (int index in used) result.Add(vertices[index]);
            return result;
        }

        /// <summary>端子のサブメッシュの面が、どれも表向き（面の向きと頂点法線が同じ側）か確かめる</summary>
        private static void AssertConnectorFacesOutward(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            int[] triangles = mesh.GetTriangles(1);
            Assert.That(triangles.Length, Is.GreaterThan(300));
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]];
                Vector3 b = vertices[triangles[i + 1]];
                Vector3 c = vertices[triangles[i + 2]];
                Vector3 face = Vector3.Cross(b - a, c - a);
                if (face.magnitude < 1e-12f) continue;
                Vector3 average = normals[triangles[i]] + normals[triangles[i + 1]] + normals[triangles[i + 2]];
                Assert.That(Vector3.Dot(face / face.magnitude, average.normalized), Is.GreaterThan(0.5f), "裏返った面がある: " + i / 3);
            }
        }

        [Test]
        public void LPlug_WithDirection_CableLeavesAlongTheYellowLine()
        {
            CableData data = CreateData(Vector3.zero, new Vector3(1, 0, 0), 1.5f, 5);
            const CableConnectorType TYPE = CableConnectorType.DcPlugL;
            data.settings.diameter = 0.004f;
            data.settings.endConnector = TYPE;
            data.settings.endConnectorRoll = 0f;
            CableControlPoint end = data.controlPoints[1];
            end.position.y = data.settings.Radius;
            end.useDirection = true;
            end.direction = new Vector3(0f, 0f, -1f);
            Mesh mesh = null;
            try
            {
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                Vector3[] positions = data.positions;
                Vector3 endpoint = end.position;
                Assert.That(Vector3.Distance(positions[positions.Length - 1], endpoint), Is.LessThan(1e-4f));

                float radius = data.settings.WireRadius;
                float seat = CableConnectorBuilder.GetSeatLength(TYPE, 1f, radius);
                float arm = CableConnectorBuilder.GetLArmLength(TYPE, 1f, radius);
                Vector3 axis = -end.direction.normalized;
                Vector3 corner = endpoint - axis * seat;
                Vector3 exit = CableConnectorBuilder.LExitDirection(axis, 0f);
                // 端点から角まで挿す向きの逆へ進み、角から黄色い線の向きへまっすぐ出る
                Assert.IsTrue(HasPointOnRay(positions, corner, exit, arm * 0.9f, 0.2f), "黄色い線の上に点がない");

                CableMeshStats stats;
                mesh = CablePipeline.BuildMesh(data, null, false, out stats);
                Assert.AreEqual(2, mesh.subMeshCount);
                Assert.AreEqual(1, stats.connectorCount);
                List<Vector3> vertices = ConnectorVertices(mesh);
                float tip = float.MinValue, back = float.MinValue;
                foreach (Vector3 v in vertices)
                {
                    tip = Mathf.Max(tip, Vector3.Dot(v - endpoint, axis));
                    back = Mathf.Max(back, Vector3.Dot(v - corner, exit));
                }
                Assert.That(tip, Is.GreaterThan(0.008f), "筒の先が端点より先へ出ていない");
                Assert.That(back, Is.GreaterThanOrEqualTo(arm * 0.9f), "腕がケーブルの出る向きへ伸びていない");
                AssertConnectorFacesOutward(mesh);

                // 回転を 90 度回すと、ケーブルの出る向きも 90 度回る
                data.settings.endConnectorRoll = 90f;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                Vector3 turned = CableConnectorBuilder.LExitDirection(axis, 90f);
                Assert.That(Vector3.Angle(exit, turned), Is.EqualTo(90f).Within(0.1f));
                Assert.IsTrue(HasPointOnRay(data.positions, corner, turned, arm * 0.9f, 0.2f), "回したあとの線の上に点がない");
            }
            finally
            {
                if (mesh != null) Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void LPlug_LyingEnd_HeadIsHorizontal()
        {
            CableData data = CreateData(Vector3.zero, new Vector3(0.6f, 0, 0), 1f, 5);
            data.settings.diameter = 0.004f;
            data.settings.endConnector = CableConnectorType.MiniPhoneL;
            data.settings.endConnectorRoll = 0f;
            foreach (CableControlPoint cp in data.controlPoints) cp.position.y = data.settings.Radius;
            Mesh mesh = null;
            try
            {
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                Assert.IsFalse(data.controlPoints[1].useDirection);
                CableMeshStats stats;
                mesh = CablePipeline.BuildMesh(data, null, false, out stats);
                Assert.AreEqual(2, mesh.subMeshCount);
                Assert.AreEqual(1, stats.connectorCount);
                var bounds = new Bounds(data.controlPoints[1].position, Vector3.zero);
                foreach (Vector3 v in ConnectorVertices(mesh)) bounds.Encapsulate(v);
                // 頭は床と平行（高さは頭の太さほど）で、腕と頭で水平にある程度の広がりがある
                Assert.That(bounds.size.y, Is.LessThan(0.012f));
                Assert.That(Mathf.Sqrt(bounds.size.x * bounds.size.x + bounds.size.z * bounds.size.z), Is.GreaterThan(0.03f));
                AssertConnectorFacesOutward(mesh);
            }
            finally
            {
                if (mesh != null) Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Router_LPlug_KeepsItsOwnRoll_WhenLinked()
        {
            CableData data = CreateData(new Vector3(60, 0, 60), new Vector3(61, 0, 60), 1.5f, 5);
            data.settings.endConnector = CableConnectorType.DcPlugL;
            data.settings.endConnectorRoll = -90f;
            CableControlPoint end = data.controlPoints[1];
            end.useDirection = true;
            end.direction = Vector3.forward;
            var terminal = new GameObject("TestLTerminal");
            try
            {
                // つなぐ先の上はワールドの上（回転 0 度）。ケーブルは横（-90 度）へ出したい
                terminal.transform.position = end.position;
                terminal.transform.rotation = Quaternion.LookRotation(end.direction, Vector3.up);
                Assert.IsTrue(CableAutoRouter.MeasureEnd(data, false, terminal.transform).Matches);

                // L字のプラグは丸いので、つなぐ先に合わせても回転（ケーブルの出る向き）は変えない
                Assert.IsFalse(CableAutoRouter.ApplyTerminal(data, false, terminal.transform));
                Assert.AreEqual(-90f, data.settings.endConnectorRoll, 1e-4f);

                // つなぐ先を軸のまわりに回しても、一致のまま
                terminal.transform.rotation = Quaternion.AngleAxis(90f, end.direction) * terminal.transform.rotation;
                Assert.IsTrue(CableAutoRouter.MeasureEnd(data, false, terminal.transform).Matches);
                CableAutoRouter.ApplyTerminal(data, false, terminal.transform);
                Assert.AreEqual(-90f, data.settings.endConnectorRoll, 1e-4f);

                // 直線の端子は、今までどおりつなぐ先の上の向きに合わせる
                data.settings.endConnector = CableConnectorType.DcPlug;
                data.settings.endConnectorRoll = 30f;
                Assert.IsTrue(CableAutoRouter.ApplyTerminal(data, false, terminal.transform));
                Assert.AreEqual(CableConnectorBuilder.ComputeRoll(-terminal.transform.forward, terminal.transform.up), data.settings.endConnectorRoll, 1e-3f);
            }
            finally
            {
                Object.DestroyImmediate(terminal);
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void LPlug_ExitButtons_TurnTheCableToTheChosenSide()
        {
            // 上下左右のボタンは、ComputeRoll で回転を求め、LExitDirection がその向きになること
            Vector3 axis = Vector3.back;
            Vector3 right = Vector3.Cross(Vector3.up, axis).normalized;
            foreach (Vector3 target in new[] { Vector3.up, Vector3.down, -right, right })
            {
                float roll = CableConnectorBuilder.ComputeRoll(axis, target);
                Vector3 exit = CableConnectorBuilder.LExitDirection(axis, roll);
                Assert.That(Vector3.Dot(exit, target), Is.GreaterThan(0.999f), $"target={target} exit={exit}");
            }
        }

        [Test]
        public void Presets_FindMatchingType_IgnoresColorAndRoll()
        {
            var settings = new CableSettings();
            int index = System.Array.FindIndex(CablePresets.TYPES, t => t.name.Contains("DC プラグ L字"));
            Assert.That(index, Is.GreaterThanOrEqualTo(0));
            CablePresets.TYPES[index].Apply(settings);
            // 種類が決めない値（色・回転）を変えても、同じ種類とみなす
            settings.color = CableColor.White;
            settings.endConnectorRoll = -90f;
            Assert.AreEqual(index, CablePresets.FindMatchingType(settings));
            // 種類が決める値を変えたら、カスタム
            settings.diameter += 0.001f;
            Assert.AreEqual(-1, CablePresets.FindMatchingType(settings));
        }

        [Test]
        public void Penetration_FindsACableThroughADeskTop_ButNotOneLyingOnIt()
        {
            var desk = GameObject.CreatePrimitive(PrimitiveType.Cube);
            desk.name = "TestDeskTop";
            desk.transform.position = new Vector3(70f, 0.75f, 70f);
            desk.transform.localScale = new Vector3(1f, 0.04f, 1f);
            try
            {
                var settings = new CableSettings();
                settings.diameter = 0.006f;
                // 床から天板の上へ、まっすぐ突き抜ける線
                var through = new Vector3[21];
                for (int i = 0; i <= 20; i++) through[i] = new Vector3(70f, 0.4f + 0.7f * i / 20f, 70f);
                List<CablePenetrationCheck.Hit> hits = CablePenetrationCheck.Find(through, settings, 0.05f, 0.05f);
                Assert.AreEqual(1, hits.Count);
                Assert.AreEqual("TestDeskTop", hits[0].objectName);
                Assert.That(Mathf.Abs(hits[0].position.y - 0.75f), Is.LessThan(0.03f));
                StringAssert.Contains("TestDeskTop", CablePenetrationCheck.Describe(hits, true));
                // なじませる前は、まずなじませるよう勧める。なじませたあとは、固定の中間点を勧める
                StringAssert.Contains("重力でなじませる", CablePenetrationCheck.Describe(hits, false));
                StringAssert.Contains("中間点を足す", CablePenetrationCheck.Describe(hits, true));

                // 天板の上に載っている線（中心は面から半径ぶん上）は、突き抜けではない
                float top = 0.75f + 0.02f + settings.Radius;
                var lying = new[] { new Vector3(69.7f, top, 70f), new Vector3(70f, top, 70f), new Vector3(70.3f, top, 70f) };
                Assert.AreEqual(0, CablePenetrationCheck.Find(lying, settings, 0.01f, 0.01f).Count);
                Assert.IsNull(CablePenetrationCheck.Describe(new List<CablePenetrationCheck.Hit>(), true));

                // 端から除く長さの中なら、数えない（端子は機材の面に挿さっているのが正しい）
                Assert.AreEqual(0, CablePenetrationCheck.Find(through, settings, 0.5f, 0.05f).Count);
            }
            finally
            {
                Object.DestroyImmediate(desk);
            }
        }

        [Test]
        public void Penetration_IgnoresACableDrapedOverTheEdge_ForBoxAndMeshColliders()
        {
            var settings = new CableSettings();
            settings.diameter = 0.006f;
            float r = settings.Radius;
            foreach (bool useMesh in new[] { false, true })
            {
                var desk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                desk.name = "TestDeskTop";
                desk.transform.position = new Vector3(70f, 0.75f, 70f);
                desk.transform.localScale = new Vector3(1f, 0.04f, 1f);
                if (useMesh)
                {
                    // 凸でないメッシュの Collider（ワールドの家具に多い）
                    Object.DestroyImmediate(desk.GetComponent<BoxCollider>());
                    var mesh = desk.AddComponent<MeshCollider>();
                    mesh.sharedMesh = desk.GetComponent<MeshFilter>().sharedMesh;
                    mesh.convex = false;
                }
                try
                {
                    string label = useMesh ? "MeshCollider" : "BoxCollider";
                    // 天板（上面 0.77、縁 x = 70.5）の上を進み、縁をまたいで垂れる。粒子は 2 cm おきで、面から半径ぶん離れている。
                    // 縁の前後の粒子を結んだ線は、角を 2 mm ほどかすめるが、突き抜けではない
                    var draped = new List<Vector3>();
                    for (float x = 70.29f; x < 70.495f; x += 0.02f) draped.Add(new Vector3(x, 0.77f + r, 70f));
                    for (float y = 0.77f - 0.0065f; y > 0.5f; y -= 0.02f) draped.Add(new Vector3(70.5f + r, y, 70f));
                    Assert.AreEqual(0, CablePenetrationCheck.Find(draped.ToArray(), settings, 0.01f, 0.01f).Count, label + " の縁をまたいだ線");

                    // 床から天板の上へ、まっすぐ突き抜ける線は見つける
                    var through = new Vector3[21];
                    for (int i = 0; i <= 20; i++) through[i] = new Vector3(70f, 0.4f + 0.7f * i / 20f, 70f);
                    List<CablePenetrationCheck.Hit> hits = CablePenetrationCheck.Find(through, settings, 0.05f, 0.05f);
                    Assert.AreEqual(1, hits.Count, label + " を突き抜ける線");
                    Assert.AreEqual("TestDeskTop", hits[0].objectName);

                    // 上に載っているだけの線は数えない
                    float top = 0.77f + r;
                    var lying = new[] { new Vector3(69.7f, top, 70f), new Vector3(70f, top, 70f), new Vector3(70.3f, top, 70f) };
                    Assert.AreEqual(0, CablePenetrationCheck.Find(lying, settings, 0.01f, 0.01f).Count, label + " の上に載った線");
                }
                finally
                {
                    Object.DestroyImmediate(desk);
                }
            }
        }

        /// <summary>端子だけを、根元を原点、先端を +Z、上を +Y にして作る（頂点の x・y が、そのまま端子の右・上になる）</summary>
        private static List<Vector3> AppendConnectorAlone(CableConnectorType type)
        {
            var vertices = new List<Vector3>();
            CableConnectorBuilder.Append(type, vertices, new List<Vector3>(), new List<Vector4>(), new List<Vector2>(),
                new List<int>(), Vector3.zero, Vector3.forward, 0.003f, 1f);
            return vertices;
        }

        /// <summary>
        /// 面を 1 点に閉じた所（ピンの先、穴の中心）は、同じ位置に頂点が重なる。先端寄りで、軸から離れたものを集める。
        /// </summary>
        private static List<Vector2> ClosedPointsNearTip(List<Vector3> vertices, float minZ)
        {
            var counts = new Dictionary<Vector3Int, int>();
            foreach (Vector3 v in vertices)
            {
                if (v.z < minZ) continue;
                var key = new Vector3Int(Mathf.RoundToInt(v.x * 1e5f), Mathf.RoundToInt(v.y * 1e5f), Mathf.RoundToInt(v.z * 1e5f));
                int count;
                counts.TryGetValue(key, out count);
                counts[key] = count + 1;
            }
            var found = new List<Vector2>();
            foreach (KeyValuePair<Vector3Int, int> pair in counts)
            {
                var point = new Vector2(pair.Key.x * 1e-5f, pair.Key.y * 1e-5f);
                // 円（13 点以上）を閉じた所だけ数える。ツメなどの四角い断面（10 点）は数えない
                if (pair.Value >= 12 && point.magnitude > 0.001f) found.Add(point);
            }
            return found;
        }

        [Test]
        public void Xlr_FemaleNose_FitsIntoMaleShell_AndHolesMeetPins()
        {
            var pairs = new[]
            {
                new[] { CableConnectorType.XlrMale, CableConnectorType.XlrFemale },
                new[] { CableConnectorType.Xlr5Male, CableConnectorType.Xlr5Female },
            };
            foreach (CableConnectorType[] pair in pairs)
            {
                string label = pair[0] + " と " + pair[1];
                List<Vector3> male = AppendConnectorAlone(pair[0]);
                List<Vector3> female = AppendConnectorAlone(pair[1]);
                float seat = CableConnectorBuilder.GetSeatLength(pair[1], 1f, 0.003f);
                Assert.AreEqual(seat, CableConnectorBuilder.GetSeatLength(pair[0], 1f, 0.003f), 1e-6f, label);

                // オスの筒の内側の半径（先端の縁の、いちばん内側）
                float tip = 0f;
                foreach (Vector3 v in male) tip = Mathf.Max(tip, v.z);
                float inner = float.MaxValue;
                foreach (Vector3 v in male)
                {
                    if (v.z > tip - 1e-5f) inner = Mathf.Min(inner, new Vector2(v.x, v.y).magnitude);
                }
                Assert.That(inner, Is.InRange(0.007f, 0.009f), label);

                // メスは、機材の面より先がオスの筒に入る太さ（上のツメは、オスの窓に掛かるので別）
                float body = 0f;
                foreach (Vector3 v in female)
                {
                    float radius = new Vector2(v.x, v.y).magnitude;
                    if (v.z < seat - 0.002f) body = Mathf.Max(body, Mathf.Abs(v.x));
                    if (v.z > seat + 0.0005f && Mathf.Abs(v.x) > 0.002f) Assert.That(radius, Is.LessThan(inner), label + " メスの先が太い");
                }
                Assert.That(body, Is.GreaterThan(inner), label + " 胴は筒より太い");

                // メスの穴は、オスのピンと向かい合う位置（左右が逆）にある
                List<Vector2> pins = ClosedPointsNearTip(male, seat + 0.005f);
                List<Vector2> holes = ClosedPointsNearTip(female, seat + 0.005f);
                int expected = pair[0] == CableConnectorType.XlrMale ? 3 : 5;
                Assert.AreEqual(expected, pins.Count, label + " ピンの数");
                Assert.AreEqual(expected, holes.Count, label + " 穴の数");
                foreach (Vector2 pin in pins)
                {
                    float nearest = float.MaxValue;
                    foreach (Vector2 hole in holes) nearest = Mathf.Min(nearest, Vector2.Distance(hole, new Vector2(-pin.x, pin.y)));
                    Assert.That(nearest, Is.LessThan(0.0001f), label + " ピンと穴がずれている");
                }
            }
        }

        [Test]
        public void Bnc_Ring_StopsBeforeTheEquipmentFace()
        {
            // 輪は機材から突き出た受け口にかぶさるので、機材の面より先へは出ない
            float seat = CableConnectorBuilder.GetSeatLength(CableConnectorType.Bnc, 1f, 0.003f);
            foreach (Vector3 v in AppendConnectorAlone(CableConnectorType.Bnc)) Assert.That(v.z, Is.LessThanOrEqualTo(seat));
        }

        [Test]
        public void Connector_ReleasedTypes_KeepTheirSeatLength()
        {
            // 1.0.0 で出した端子は、端点（機材の面）から根元までの長さを変えない。変えると、作り直したケーブルの長さが変わる
            var expected = new Dictionary<CableConnectorType, float>
            {
                { CableConnectorType.Rca, 0.038f }, { CableConnectorType.UsbA, 0.038f }, { CableConnectorType.UsbB, 0.040f },
                { CableConnectorType.XlrMale, 0.047f }, { CableConnectorType.XlrFemale, 0.047f }, { CableConnectorType.Phone, 0.049f },
                { CableConnectorType.AcPlug2P, 0.040f }, { CableConnectorType.AcPlug2PE, 0.050f },
                { CableConnectorType.IecC13, 0.040f }, { CableConnectorType.CType30A, 0.090f },
            };
            foreach (KeyValuePair<CableConnectorType, float> pair in expected)
            {
                Assert.AreEqual(pair.Value, CableConnectorBuilder.GetSeatLength(pair.Key, 1f, 0.002f), 1e-6f, pair.Key.ToString());
            }
        }

        [Test]
        public void Connector_DifferentTypesAtEachEnd_ShareOneSubmesh()
        {
            CableMeshOptions options = ConnectorOptions(CableConnectorType.UsbA, CableConnectorType.UsbB);
            CableMeshStats stats;
            Mesh mesh = CableMeshBuilder.Build(new[] { Vector3.zero, new Vector3(0.5f, 0, 0) }, 2, options, null, out stats);
            try
            {
                Assert.AreEqual(2, mesh.subMeshCount);
                Assert.AreEqual(2, stats.connectorCount);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Connector_None_KeepsSingleSubmesh()
        {
            CableMeshOptions options = ConnectorOptions(CableConnectorType.None, CableConnectorType.None);
            CableMeshStats stats;
            Mesh mesh = CableMeshBuilder.Build(new[] { Vector3.zero, new Vector3(0.5f, 0, 0) }, 2, options, null, out stats);
            try
            {
                Assert.AreEqual(1, mesh.subMeshCount);
                Assert.AreEqual(0, stats.connectorCount);
                Assert.AreEqual(32, stats.triangleCount);
                Assert.AreEqual(0.5f, stats.length, 1e-5f);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Connector_CableShorterThanConnectors_IsSkipped()
        {
            CableMeshOptions options = ConnectorOptions(CableConnectorType.Rca, CableConnectorType.Rca);
            CableMeshStats stats;
            Mesh mesh = CableMeshBuilder.Build(new[] { Vector3.zero, new Vector3(0.05f, 0, 0) }, 2, options, null, out stats);
            try
            {
                Assert.AreEqual(1, mesh.subMeshCount);
                Assert.AreEqual(0, stats.connectorCount);
                Assert.AreEqual(0.05f, stats.length, 1e-5f);
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Connector_ThickCable_ScalesUpToFit()
        {
            // 半径 4mm のケーブルは倍率 1 の入口に通らないので、端子が自動で大きくなる
            float scale = CableConnectorBuilder.GetEffectiveScale(CableConnectorType.Rca, 1f, 0.004f);
            Assert.That(scale, Is.GreaterThan(1.1f));
            Assert.AreEqual(1f, CableConnectorBuilder.GetEffectiveScale(CableConnectorType.Rca, 1f, 0.0025f), 1e-6f);
            Assert.AreEqual(0f, CableConnectorBuilder.GetTrimLength(CableConnectorType.None, 1f, 0.004f));
        }

        // ---------- マテリアルの種類 ----------

        [Test]
        public void MaterialKind_Standard_ReturnsBundledMaterials()
        {
            Material cable = CableMaterialLibrary.GetCable(CableMaterialKind.Standard);
            Assert.IsNotNull(cable);
            Assert.AreEqual("Standard", cable.shader.name);
            Assert.AreSame(CableAssetBaker.GetStandardMaterial(), cable);
            Material connector = CableMaterialLibrary.GetConnector(CableMaterialKind.Standard, CableConnectorColor.Red);
            Assert.AreSame(CableConnectorTextures.GetStandardMaterial(CableConnectorColor.Red), connector);
            Assert.IsTrue(CableMaterialLibrary.IsToolMaterial(cable));
            Assert.IsTrue(CableMaterialLibrary.IsToolMaterial(connector));
        }

        [Test]
        public void MaterialKind_Resolve_FallsBackToStandardWhenShaderIsMissing()
        {
            foreach (CableMaterialKind kind in new[] { CableMaterialKind.LightVolumes, CableMaterialKind.Mochie })
            {
                CableMaterialKind expected = CableMaterialLibrary.IsAvailable(kind) ? kind : CableMaterialKind.Standard;
                Assert.AreEqual(expected, CableMaterialLibrary.Resolve(kind));
            }
            // 自動は、必ず使える種類になる
            Assert.IsTrue(CableMaterialLibrary.IsAvailable(CableMaterialLibrary.Resolve(CableMaterialKind.Auto)));
            Assert.AreNotEqual(CableMaterialKind.Auto, CableMaterialLibrary.Resolve(CableMaterialKind.Auto));
        }

        [Test]
        public void MaterialKind_Variants_UseTheirShader_AndKeepTextures()
        {
            Material standard = CableConnectorTextures.GetStandardMaterial(CableConnectorColor.Red);
            foreach (CableMaterialKind kind in new[] { CableMaterialKind.LightVolumes, CableMaterialKind.Mochie })
            {
                if (!CableMaterialLibrary.IsAvailable(kind)) continue;
                string shaderName = kind == CableMaterialKind.Mochie ? CableMaterialLibrary.MOCHIE_SHADER : CableMaterialLibrary.LIGHT_VOLUMES_SHADER;
                Material cable = CableMaterialLibrary.GetCable(kind);
                Assert.AreEqual(shaderName, cable.shader.name);
                Assert.AreNotSame(CableAssetBaker.GetStandardMaterial(), cable);
                Material connector = CableMaterialLibrary.GetConnector(kind, CableConnectorColor.Red);
                Assert.AreEqual(shaderName, connector.shader.name);
                Assert.AreSame(standard.GetTexture("_MainTex"), connector.GetTexture("_MainTex"));
                // 2 回目は同じアセットを返す（作り直さない）
                Assert.AreSame(connector, CableMaterialLibrary.GetConnector(kind, CableConnectorColor.Red));
                Assert.IsTrue(CableMaterialLibrary.IsToolMaterial(connector));
            }
        }

        [Test]
        public void MaterialKind_SwitchCables_LeavesCustomMaterialAlone()
        {
            var custom = new Material(Shader.Find("Standard"));
            var go = new GameObject("CustomCable", typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                go.GetComponent<MeshRenderer>().sharedMaterials = new[] { custom };
                Assert.IsFalse(CableMaterialLibrary.IsToolMaterial(custom));
                foreach (CableMaterialKind kind in new[] { CableMaterialKind.Standard, CableMaterialKind.LightVolumes, CableMaterialKind.Mochie })
                {
                    Assert.AreEqual(0, CableMaterialLibrary.CountSwitchable(new[] { go }, kind));
                    CableMaterialLibrary.SwitchCables(new[] { go }, kind);
                    Assert.AreSame(custom, go.GetComponent<MeshRenderer>().sharedMaterial);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(custom);
            }
        }

        [Test]
        public void MaterialKind_SwitchCables_ReplacesToolMaterials_AndBack()
        {
            var go = new GameObject("ToolCable", typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                var renderer = go.GetComponent<MeshRenderer>();
                Material cable = CableAssetBaker.GetStandardMaterial();
                Material connector = CableConnectorTextures.GetStandardMaterial(CableConnectorColor.White);
                renderer.sharedMaterials = new[] { cable, connector };
                Assert.AreEqual(0, CableMaterialLibrary.CountSwitchable(new[] { go }, CableMaterialKind.Standard));
                foreach (CableMaterialKind kind in new[] { CableMaterialKind.LightVolumes, CableMaterialKind.Mochie })
                {
                    if (!CableMaterialLibrary.IsAvailable(kind)) continue;
                    Assert.AreEqual(1, CableMaterialLibrary.CountSwitchable(new[] { go }, kind));
                    CableMaterialLibrary.SwitchCables(new[] { go }, kind);
                    Assert.AreSame(CableMaterialLibrary.GetCable(kind), renderer.sharedMaterials[0]);
                    Assert.AreSame(CableMaterialLibrary.GetConnector(kind, CableConnectorColor.White), renderer.sharedMaterials[1]);
                    CableMaterialLibrary.SwitchCables(new[] { go }, CableMaterialKind.Standard);
                    Assert.AreSame(cable, renderer.sharedMaterials[0]);
                    Assert.AreSame(connector, renderer.sharedMaterials[1]);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ---------- 色 ----------

        [Test]
        public void Color_Default_IsBlack_AndUsesTheOldMaterials()
        {
            var settings = new CableSettings();
            Assert.AreEqual(CableColor.Black, settings.color);
            // 黒は前の版と同じ名前（保存済みのケーブルの参照を変えない）
            Assert.AreEqual("Connector_Red", CableConnectorTextures.BaseName(CableConnectorColor.Red, CableColor.Black));
            Assert.AreEqual("CableRubber_Black", CablePaths.CableMaterialName(CableColor.Black));
            Assert.AreSame(CableAssetBaker.GetStandardMaterial(), CableMaterialLibrary.GetCable(CableMaterialKind.Standard, CableColor.Black));
            Assert.AreSame(CableConnectorTextures.GetStandardMaterial(CableConnectorColor.Red),
                CableMaterialLibrary.GetConnector(CableMaterialKind.Standard, CableConnectorColor.Red, CableColor.Black));
            // 色の数字は保存されるので変えない
            Assert.AreEqual(0, (int)CableColor.Black);
            Assert.AreEqual(1, (int)CableColor.White);
            Assert.AreEqual(6, (int)CableColor.Green);
        }

        [Test]
        public void Color_White_IsMadeOutsideThePackage_AndReused()
        {
            Material cable = CableMaterialLibrary.GetCable(CableMaterialKind.Standard, CableColor.White);
            Assert.IsNotNull(cable);
            string cablePath = AssetDatabase.GetAssetPath(cable);
            StringAssert.StartsWith("Assets/", cablePath);
            Assert.AreEqual("CableRubber_White", cable.name);
            Assert.Greater(cable.GetColor("_Color").grayscale, 0.5f);
            Assert.AreSame(cable, CableMaterialLibrary.GetCable(CableMaterialKind.Standard, CableColor.White));
            Assert.IsTrue(CableMaterialLibrary.IsToolMaterial(cable));

            Material connector = CableMaterialLibrary.GetConnector(CableMaterialKind.Standard, CableConnectorColor.Black, CableColor.White);
            Assert.IsNotNull(connector);
            StringAssert.StartsWith("Assets/", AssetDatabase.GetAssetPath(connector));
            StringAssert.StartsWith("Assets/", AssetDatabase.GetAssetPath(connector.GetTexture("_MainTex")));
            Assert.AreNotSame(CableConnectorTextures.GetStandardMaterial(CableConnectorColor.Black).GetTexture("_MainTex"), connector.GetTexture("_MainTex"));
            // ノーマルとメタリックは色によらないので、同梱のものを使う（Assets に写しを作らない）
            Material black = CableConnectorTextures.GetStandardMaterial(CableConnectorColor.Black);
            Assert.AreSame(black.GetTexture("_BumpMap"), connector.GetTexture("_BumpMap"));
            Assert.AreSame(black.GetTexture("_MetallicGlossMap"), connector.GetTexture("_MetallicGlossMap"));
            Assert.AreSame(connector, CableMaterialLibrary.GetConnector(CableMaterialKind.Standard, CableConnectorColor.Black, CableColor.White));
            Assert.IsTrue(CableMaterialLibrary.IsToolMaterial(connector));
        }

        [Test]
        public void Color_Resolve_RecolorsToolMaterials_ButNotCustomOnes()
        {
            Material black = CableMaterialLibrary.GetCable(CableMaterialKind.Standard, CableColor.Black);
            Material red = CableMaterialLibrary.GetCable(CableMaterialKind.Standard, CableColor.Red);
            Assert.AreSame(red, CableMaterialLibrary.ResolveCable(black, CableColor.Red));
            Assert.AreSame(black, CableMaterialLibrary.ResolveCable(red, CableColor.Black));
            Material ring = CableMaterialLibrary.GetConnector(CableMaterialKind.Standard, CableConnectorColor.Red, CableColor.Black);
            Assert.AreSame(CableMaterialLibrary.GetConnector(CableMaterialKind.Standard, CableConnectorColor.Red, CableColor.Blue),
                CableMaterialLibrary.ResolveConnector(ring, CableConnectorColor.Red, CableColor.Blue));

            // 名前だけ同じ独自のマテリアルは、ツールのものとみなさない
            var custom = new Material(Shader.Find("Standard")) { name = "CableRubber_Red" };
            try
            {
                Assert.IsFalse(CableMaterialLibrary.IsToolMaterial(custom));
                Assert.IsTrue(CableMaterialLibrary.IsCustomMaterial(custom));
                Assert.AreSame(custom, CableMaterialLibrary.ResolveCable(custom, CableColor.White));
                Assert.AreSame(custom, CableMaterialLibrary.ResolveConnector(custom, CableConnectorColor.Red, CableColor.White));
            }
            finally
            {
                Object.DestroyImmediate(custom);
            }
        }

        [Test]
        public void Color_RingColor_IsFixed_WhenNoConnectorHasARing()
        {
            var s = new CableSettings { connectorColor = CableConnectorColor.Yellow, color = CableColor.White };
            s.startConnector = CableConnectorType.Hdmi;
            s.endConnector = CableConnectorType.Hdmi;
            Assert.AreEqual(CableConnectorColor.Black, s.EffectiveRingColor);
            s.endConnector = CableConnectorType.Rca;
            Assert.AreEqual(CableConnectorColor.Yellow, s.EffectiveRingColor);
            // 黒は前の版のまま（色の輪の設定をそのまま使う）
            s.color = CableColor.Black;
            s.endConnector = CableConnectorType.Hdmi;
            Assert.AreEqual(CableConnectorColor.Yellow, s.EffectiveRingColor);
        }

        [Test]
        public void Color_Variants_SwitchAndBack()
        {
            var go = new GameObject("WhiteCable", typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                var renderer = go.GetComponent<MeshRenderer>();
                Material cable = CableMaterialLibrary.GetCable(CableMaterialKind.Standard, CableColor.White);
                Material connector = CableMaterialLibrary.GetConnector(CableMaterialKind.Standard, CableConnectorColor.Black, CableColor.White);
                renderer.sharedMaterials = new[] { cable, connector };
                foreach (CableMaterialKind kind in new[] { CableMaterialKind.LightVolumes, CableMaterialKind.Mochie })
                {
                    if (!CableMaterialLibrary.IsAvailable(kind)) continue;
                    CableMaterialLibrary.SwitchCables(new[] { go }, kind);
                    Assert.AreSame(CableMaterialLibrary.GetCable(kind, CableColor.White), renderer.sharedMaterials[0]);
                    Assert.AreSame(CableMaterialLibrary.GetConnector(kind, CableConnectorColor.Black, CableColor.White), renderer.sharedMaterials[1]);
                    CableMaterialLibrary.SwitchCables(new[] { go }, CableMaterialKind.Standard);
                    Assert.AreSame(cable, renderer.sharedMaterials[0]);
                    Assert.AreSame(connector, renderer.sharedMaterials[1]);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Color_Bake_Reload_KeepsColor_AndUpdateFollowsIt()
        {
            CableData data = CreateData(new Vector3(2, 0, 3), new Vector3(3, 0, 3), 1.5f, 5);
            data.settings.diameter = 0.005f;
            data.settings.startConnector = CableConnectorType.Hdmi;
            data.settings.endConnector = CableConnectorType.Hdmi;
            data.settings.color = CableColor.White;
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
            GameObject go = null;
            try
            {
                CableData asset;
                go = CableAssetBaker.BakeNew(data, TEMP_FOLDER, "TestColor", out asset);
                Assert.IsNotNull(go);
                var renderer = go.GetComponent<MeshRenderer>();
                CableMaterialKind kind = CableMaterialLibrary.Current;
                Assert.AreSame(CableMaterialLibrary.GetCable(kind, CableColor.White), renderer.sharedMaterials[0]);
                Assert.AreSame(CableMaterialLibrary.GetConnector(kind, CableConnectorColor.Black, CableColor.White), renderer.sharedMaterials[1]);

                var loaded = ScriptableObject.CreateInstance<CableData>();
                CableAssetBaker.LoadToWorking(asset, go, loaded);
                Assert.AreEqual(CableColor.White, loaded.settings.color);
                loaded.settings.color = CableColor.Black;
                Assert.IsTrue(CableAssetBaker.BakeUpdate(loaded, asset, go));
                Assert.AreSame(CableMaterialLibrary.GetCable(kind, CableColor.Black), renderer.sharedMaterials[0]);
                Assert.AreSame(CableMaterialLibrary.GetConnector(kind, loaded.settings.EffectiveRingColor, CableColor.Black), renderer.sharedMaterials[1]);
                Object.DestroyImmediate(loaded);
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                Object.DestroyImmediate(data);
            }
        }

        // ---------- カール ----------

        [Test]
        public void Coil_Mesh_WindsAroundTheCenterline_AndEndsStayStraight()
        {
            const float WIRE = 0.0015f, COIL = 0.0035f, PITCH = 0.006f, STRAIGHT = 0.15f;
            var options = new CableMeshOptions
            {
                radius = WIRE, radialSegments = 12, sampleSpacing = 0f, simplifyTolerance = 0.0004f, maxBendAngle = 8f, capRings = 0,
                coilRadius = COIL, coilPitch = PITCH, coilStraightLength = STRAIGHT, coilPointsPerTurn = 6, coilRadialSegments = 6,
                connectorScale = 1f,
            };
            var points = new[] { Vector3.zero, new Vector3(0.5f, 0, 0), new Vector3(1f, 0, 0) };
            CableMeshStats stats;
            Mesh mesh = CableMeshBuilder.Build(points, points.Length, options, null, out stats);
            try
            {
                // 1 巻き 6 点・線の周 6 分割（7 頂点）で、(1 - 0.3) / 0.006 ≒ 117 巻き
                int turnsPoints = Mathf.CeilToInt((1f - 2f * STRAIGHT) / PITCH * 6f);
                Assert.That(stats.vertexCount, Is.InRange(turnsPoints * 7, (turnsPoints + 60) * 7));
                Assert.That(stats.length, Is.GreaterThan(2f), "らせんに沿った長さは、見かけの長さより長い");

                Vector3[] vertices = mesh.vertices;
                float maxStraight = 0f, maxMiddle = 0f, maxAll = 0f;
                foreach (Vector3 v in vertices)
                {
                    float d = new Vector2(v.y, v.z).magnitude;
                    maxAll = Mathf.Max(maxAll, d);
                    if (v.x < STRAIGHT - 0.01f || v.x > 1f - STRAIGHT + 0.01f) maxStraight = Mathf.Max(maxStraight, d);
                    if (v.x > 0.4f && v.x < 0.6f) maxMiddle = Mathf.Max(maxMiddle, d);
                }
                // 両端のまっすぐな部分は、線の太さのまま中心線に沿う
                Assert.That(maxStraight, Is.LessThan(WIRE + 1e-4f));
                // 中ほどは外径まで巻く。外径（らせんの半径＋線の半径）を超えない
                Assert.That(maxMiddle, Is.GreaterThan(COIL + WIRE * 0.8f));
                Assert.That(maxAll, Is.LessThan(COIL + WIRE + 1e-4f));
                // 端の点は動かない
                Assert.AreEqual(0f, mesh.bounds.min.x, 1e-4f);
                Assert.AreEqual(1f, mesh.bounds.max.x, 1e-4f);

                // 側面に裏返った面がない
                Vector3[] normals = mesh.normals;
                int[] triangles = mesh.GetTriangles(0);
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    Vector3 a = vertices[triangles[i]];
                    Vector3 face = Vector3.Cross(vertices[triangles[i + 1]] - a, vertices[triangles[i + 2]] - a);
                    if (face.magnitude < 1e-12f) continue;
                    Vector3 average = normals[triangles[i]] + normals[triangles[i + 1]] + normals[triangles[i + 2]];
                    Assert.That(Vector3.Dot(face / face.magnitude, average.normalized), Is.GreaterThan(0f), "裏返った面がある: " + i / 3);
                }
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void Coil_Settings_DefaultIsOff_AndConnectorsFollowTheWire()
        {
            var s = new CableSettings();
            Assert.IsFalse(s.coil);
            CableMeshOptions off = s.ToMeshOptions();
            Assert.AreEqual(s.Radius, off.radius, 1e-7f);
            Assert.AreEqual(0f, off.coilRadius);

            s.diameter = 0.010f;
            s.coil = true;
            s.coilWireDiameter = 0.003f;
            s.endConnector = CableConnectorType.MiniPhone;
            s.Validate();
            CableMeshOptions on = s.ToMeshOptions();
            Assert.AreEqual(0.0015f, on.radius, 1e-7f);
            Assert.AreEqual(0.0035f, on.coilRadius, 1e-7f);
            // 端子の大きさは外径ではなく線の太さで決まる（外径 10mm ではミニプラグが大きくなってしまう）
            Assert.AreEqual(1f, CableConnectorBuilder.GetEffectiveScale(CableConnectorType.MiniPhone, 1f, on.radius), 1e-6f);
            Assert.AreEqual(CableConnectorBuilder.GetSeatLength(CableConnectorType.MiniPhone, 1f, 0.0015f), s.ConnectorSeatLength(false), 1e-6f);

            // 線は外径より細く、ピッチは線より長くする
            s.coilWireDiameter = 0.05f;
            s.coilPitch = 0.001f;
            s.Validate();
            Assert.That(s.coilWireDiameter, Is.LessThanOrEqualTo(s.diameter * 0.8f + 1e-6f));
            Assert.That(s.coilPitch, Is.GreaterThan(s.coilWireDiameter));
        }

        [Test]
        public void Coil_Presets_TurnItOn_AndOtherTypesTurnItOff()
        {
            var s = new CableSettings();
            CablePresets.Preset guitar = CablePresets.Find("ギターのカールシールド");
            CablePresets.Preset headphone = CablePresets.Find("ヘッドホンのカールコード");
            Assert.IsNotNull(guitar);
            Assert.IsNotNull(headphone);

            guitar.Apply(s);
            Assert.IsTrue(s.coil);
            Assert.AreEqual(CableConnectorType.Phone, s.startConnector);
            Assert.AreEqual(1f, CableConnectorBuilder.GetEffectiveScale(CableConnectorType.Phone, 1f, s.WireRadius), 1e-6f);

            headphone.Apply(s);
            Assert.IsTrue(s.coil);
            Assert.AreEqual(CableConnectorType.None, s.startConnector, "前の種類の端子が残らない");
            Assert.AreEqual(CableConnectorType.MiniPhone, s.endConnector);
            Assert.AreEqual(1f, CableConnectorBuilder.GetEffectiveScale(CableConnectorType.MiniPhone, 1f, s.WireRadius), 1e-6f);

            CablePresets.Find("延長コード・リール").Apply(s);
            Assert.IsFalse(s.coil);
            Assert.AreEqual(CableConnectorType.None, s.endConnector);

            // 置き方はカールと端子を変えない
            guitar.Apply(s);
            CablePresets.STYLES[0].Apply(s);
            Assert.IsTrue(s.coil);
            Assert.AreEqual(CableConnectorType.Phone, s.endConnector);
        }

        [Test]
        public void Coil_Bake_Reload_KeepsTheCoil()
        {
            CableData data = CreateData(new Vector3(2, 0, 3), new Vector3(3, 0, 3), 1.5f, 5);
            CablePresets.Find("ヘッドホンのカールコード").Apply(data.settings);
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
            GameObject go = null;
            try
            {
                CableData asset;
                go = CableAssetBaker.BakeNew(data, TEMP_FOLDER, "TestCoil", out asset);
                Assert.IsNotNull(go);
                Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(2, mesh.subMeshCount, "ミニプラグが付く");
                Assert.That(mesh.vertexCount, Is.GreaterThan(1000));

                var loaded = ScriptableObject.CreateInstance<CableData>();
                CableAssetBaker.LoadToWorking(asset, go, loaded);
                Assert.IsTrue(loaded.settings.coil);
                Assert.AreEqual(data.settings.coilWireDiameter, loaded.settings.coilWireDiameter, 1e-7f);
                Assert.AreEqual(data.settings.coilPitch, loaded.settings.coilPitch, 1e-7f);
                Object.DestroyImmediate(loaded);
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Bake_WithConnector_UsesTwoMaterials_AndUpdateFollowsSetting()
        {
            CableData data = CreateData(new Vector3(2, 0, 3), new Vector3(3, 0, 3), 1.5f, 5);
            data.settings.diameter = 0.005f;
            data.settings.startConnector = CableConnectorType.Rca;
            data.settings.endConnector = CableConnectorType.Rca;
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
            GameObject go = null;
            try
            {
                CableData asset;
                go = CableAssetBaker.BakeNew(data, TEMP_FOLDER, "TestConnector", out asset);
                Assert.IsNotNull(go);
                Assert.AreEqual(3, go.GetComponents<Component>().Length);
                var renderer = go.GetComponent<MeshRenderer>();
                Assert.AreEqual(2, go.GetComponent<MeshFilter>().sharedMesh.subMeshCount);
                Assert.AreEqual(2, renderer.sharedMaterials.Length);
                Assert.IsNotNull(renderer.sharedMaterials[1]);
                Assert.AreNotSame(renderer.sharedMaterials[0], renderer.sharedMaterials[1]);

                // 読み込み直しても端子の設定が残り、端子を外して上書きするとマテリアルは 1 個に戻る
                var loaded = ScriptableObject.CreateInstance<CableData>();
                CableAssetBaker.LoadToWorking(asset, go, loaded);
                Assert.AreEqual(CableConnectorType.Rca, loaded.settings.startConnector);
                loaded.settings.startConnector = CableConnectorType.None;
                loaded.settings.endConnector = CableConnectorType.None;
                Assert.IsTrue(CableAssetBaker.BakeUpdate(loaded, asset, go));
                Assert.AreEqual(1, go.GetComponent<MeshFilter>().sharedMesh.subMeshCount);
                Assert.AreEqual(1, renderer.sharedMaterials.Length);
                Object.DestroyImmediate(loaded);
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                Object.DestroyImmediate(data);
            }
        }

        // ---------- 折れの上限 ----------

        private static float MaxTurn(List<Vector3> line)
        {
            float max = 0f;
            for (int i = 1; i < line.Count - 1; i++)
            {
                max = Mathf.Max(max, Vector3.Angle(line[i] - line[i - 1], line[i + 1] - line[i]));
            }
            return max;
        }

        [Test]
        public void Mesh_MaxBendAngle_SplitsTightBends()
        {
            // 半径 2cm の半円。ずれだけで間引くと数点しか残らず、1 か所で大きく折れる
            var points = new Vector3[181];
            for (int i = 0; i <= 180; i++)
            {
                float a = i * Mathf.Deg2Rad;
                points[i] = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.02f;
            }
            var options = new CableMeshOptions { radius = 0.002f, radialSegments = 8, sampleSpacing = 0f, simplifyTolerance = 0.001f };
            List<Vector3> coarse = CableMeshBuilder.BuildCenterline(points, points.Length, options);
            options.maxBendAngle = 8f;
            List<Vector3> smooth = CableMeshBuilder.BuildCenterline(points, points.Length, options);
            Assert.That(MaxTurn(coarse), Is.GreaterThan(20f));
            Assert.That(MaxTurn(smooth), Is.LessThan(10f));
            Assert.That(smooth.Count, Is.GreaterThan(coarse.Count));
            Assert.That(smooth.Count, Is.LessThan(40), "必要以上に細かくしない");

            // まっすぐな所は増えない
            var straight = new Vector3[101];
            for (int i = 0; i <= 100; i++) straight[i] = new Vector3(i * 0.01f, 0, 0);
            Assert.AreEqual(2, CableMeshBuilder.BuildCenterline(straight, straight.Length, options).Count);
        }

        // ---------- 保存 ----------

        [Test]
        public void Bake_CreatesPlainObject_AndNeverOverwrites()
        {
            CableData data = CreateData(new Vector3(2, 0, 1), new Vector3(4, 0, 1), 3f, 11);
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
            GameObject go1 = null, go2 = null;
            try
            {
                CableData asset1, asset2;
                go1 = CableAssetBaker.BakeNew(data, TEMP_FOLDER, "TestCable", out asset1);
                go2 = CableAssetBaker.BakeNew(data, TEMP_FOLDER, "TestCable", out asset2);
                Assert.IsNotNull(go1);
                Assert.IsNotNull(go2);
                Assert.AreNotEqual(AssetDatabase.GetAssetPath(asset1), AssetDatabase.GetAssetPath(asset2), "既存のアセットを上書きした");

                // オブジェクトには Transform / MeshFilter / MeshRenderer だけ
                Component[] components = go1.GetComponents<Component>();
                Assert.AreEqual(3, components.Length);
                Assert.IsNotNull(go1.GetComponent<MeshFilter>().sharedMesh);
                Assert.IsNotNull(go1.GetComponent<MeshRenderer>().sharedMaterial);
                Assert.That(Vector3.Distance(go1.transform.position, data.controlPoints[0].position), Is.LessThan(1e-5f));

                // 動かしてから読み込み直すと、動かした先のワールド座標で戻る
                CableData found;
                Assert.IsTrue(CableAssetBaker.TryFindAsset(go1, out found));
                Assert.AreSame(asset1, found);
                go1.transform.position += new Vector3(1, 0, 0);
                var loaded = ScriptableObject.CreateInstance<CableData>();
                CableAssetBaker.LoadToWorking(found, go1, loaded);
                Assert.That(Vector3.Distance(loaded.positions[0], data.positions[0] + new Vector3(1, 0, 0)), Is.LessThan(1e-4f));
                Assert.AreEqual(data.settings.seed, loaded.settings.seed);
                Assert.AreEqual(data.controlPoints.Count, loaded.controlPoints.Count);

                // 上書き更新してもメッシュの参照は変わらない
                Mesh before = go1.GetComponent<MeshFilter>().sharedMesh;
                Assert.IsTrue(CableAssetBaker.BakeUpdate(loaded, found, go1));
                Assert.AreSame(before, go1.GetComponent<MeshFilter>().sharedMesh);
                Object.DestroyImmediate(loaded);
            }
            finally
            {
                if (go1 != null) Object.DestroyImmediate(go1);
                if (go2 != null) Object.DestroyImmediate(go2);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                Object.DestroyImmediate(data);
            }
        }

        // ---------- 長さの自動 ----------

        [Test]
        public void MinimumLength_IsEnoughForDirection()
        {
            CableData data = CreateData(new Vector3(0, 0, 0), new Vector3(1, 0, 0), 5f, 3);
            data.settings.startConnector = CableConnectorType.XlrFemale;
            data.settings.endConnector = CableConnectorType.CType30A;
            data.controlPoints[0].useDirection = true;
            data.controlPoints[0].direction = Vector3.up;
            data.controlPoints[1].useDirection = true;
            data.controlPoints[1].direction = Vector3.up;

            float minimum = CableShapeInitializer.MinimumLength(data.settings, data.controlPoints);
            Assert.That(minimum, Is.GreaterThan(CableShapeInitializer.RequiredLength(data.controlPoints)));
            data.settings.cableLength = minimum;
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
            Assert.That(message ?? "", Does.Not.Contain("向き指定を使っていません"), "最小の全長で向き指定が使えない");
            Object.DestroyImmediate(data);
        }

        [Test]
        public void AutoLength_AddsSlack_AndKeepsMinimum()
        {
            CableData data = CreateData(new Vector3(0, 0, 0), new Vector3(2, 0, 0), 9f, 3);
            // ガイドの中間点も経路の長さに入る
            data.controlPoints.Insert(1, new CableControlPoint { position = new Vector3(1, data.settings.Radius, 1), pinned = false });
            float route = CableShapeInitializer.RouteLength(data.controlPoints);
            Assert.That(route, Is.GreaterThan(2.8f));
            Assert.AreEqual(route * 1.5f, CableShapeInitializer.AutoLength(data.settings, data.controlPoints, 0.5f), 1e-4f);
            // 余り 0 でも、生成に要る長さは下回らない
            Assert.That(CableShapeInitializer.AutoLength(data.settings, data.controlPoints, 0f),
                Is.GreaterThanOrEqualTo(CableShapeInitializer.MinimumLength(data.settings, data.controlPoints)));

            // OFF なら全長を変えない
            data.autoLength = false;
            Assert.IsFalse(data.ApplyAutoLength());
            Assert.AreEqual(9f, data.settings.cableLength, 1e-6f);
            // ON なら決め直し、2 回目は変わらない
            data.autoLength = true;
            data.lengthSlack = 0.2f;
            Assert.IsTrue(data.ApplyAutoLength());
            Assert.That(data.settings.cableLength, Is.InRange(route * 1.2f - 1e-4f, route * 1.2f + 0.011f));
            Assert.IsFalse(data.ApplyAutoLength());
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
            Object.DestroyImmediate(data);
        }

        // ---------- 端子の回転・色 ----------

        [Test]
        public void ComputeRoll_RoundTrips()
        {
            Vector3[] axes = { Vector3.forward, Vector3.left, new Vector3(1, 0.5f, -1).normalized, Vector3.up, Vector3.down, new Vector3(0.1f, -0.99f, 0.05f).normalized };
            float[] rolls = { 0f, 30f, -75f, 120f, -170f };
            foreach (Vector3 axis in axes)
            {
                foreach (float roll in rolls)
                {
                    Vector3 up = Quaternion.AngleAxis(roll, axis) * CableConnectorBuilder.RollBaseUp(axis);
                    Assert.AreEqual(0f, Mathf.DeltaAngle(roll, CableConnectorBuilder.ComputeRoll(axis, up)), 0.01f, $"axis={axis} roll={roll}");
                }
            }
            // 軸と同じ向きの up は決められないので 0
            Assert.AreEqual(0f, CableConnectorBuilder.ComputeRoll(Vector3.forward, Vector3.forward));
        }

        [Test]
        public void ColorRing_OnlyOnRoundAudioConnectors()
        {
            Assert.IsTrue(CableConnectorBuilder.UsesColorRing(CableConnectorType.Rca));
            Assert.IsTrue(CableConnectorBuilder.UsesColorRing(CableConnectorType.XlrMale));
            Assert.IsTrue(CableConnectorBuilder.UsesColorRing(CableConnectorType.XlrFemale));
            Assert.IsTrue(CableConnectorBuilder.UsesColorRing(CableConnectorType.Phone));
            Assert.IsFalse(CableConnectorBuilder.UsesColorRing(CableConnectorType.None));
            Assert.IsFalse(CableConnectorBuilder.UsesColorRing(CableConnectorType.UsbA));
            Assert.IsFalse(CableConnectorBuilder.UsesColorRing(CableConnectorType.IecC13));
            // 5 ピンの XLR も、3 ピンと同じ胴なので色の輪がある
            Assert.IsTrue(CableConnectorBuilder.UsesColorRing(CableConnectorType.Xlr5Male));
            Assert.IsTrue(CableConnectorBuilder.UsesColorRing(CableConnectorType.Xlr5Female));
            Assert.IsFalse(CableConnectorBuilder.UsesColorRing(CableConnectorType.MiniPhone));
            Assert.IsFalse(CableConnectorBuilder.UsesColorRing(CableConnectorType.Hdmi));
        }

        [Test]
        public void ConnectorType_NumbersAndNames_StayAsSaved()
        {
            // 保存済みのケーブルは番号で、スクリプトで作ったケーブルの記録は名前で端子を覚えている。どちらも変えない
            var expected = new Dictionary<string, int>
            {
                { "None", 0 }, { "Rca", 1 }, { "UsbA", 2 }, { "UsbB", 3 }, { "XlrMale", 4 }, { "XlrFemale", 5 },
                { "Phone", 6 }, { "AcPlug2P", 7 }, { "AcPlug2PE", 8 }, { "IecC13", 9 }, { "CType30A", 10 },
                { "Hdmi", 11 }, { "UsbC", 12 }, { "Rj45", 13 }, { "MiniPhone", 14 }, { "Speakon", 15 },
                { "Xlr5Male", 16 }, { "Xlr5Female", 17 }, { "Bnc", 18 }, { "IecC14", 19 }, { "DcPlug", 20 },
                { "Vga", 21 }, { "Dvi", 22 }, { "DSub25", 23 }, { "Centronics36", 24 },
                { "DcPlugL", 25 }, { "MiniPhoneL", 26 },
                { "Custom", 100 },
            };
            foreach (KeyValuePair<string, int> pair in expected)
            {
                Assert.IsTrue(System.Enum.IsDefined(typeof(CableConnectorType), pair.Key), pair.Key);
                Assert.AreEqual(pair.Value, (int)System.Enum.Parse(typeof(CableConnectorType), pair.Key), pair.Key);
            }
            // 足した種類にも、画面に出す名前が付いている
            foreach (CableConnectorType type in System.Enum.GetValues(typeof(CableConnectorType)))
            {
                Assert.That(CableConnectorBuilder.DisplayName(type), Is.Not.EqualTo(type.ToString()), type.ToString());
            }
        }

        [Test]
        public void Presets_AddedTypes_SetTheirConnectors()
        {
            var cases = new Dictionary<string, CableConnectorType[]>
            {
                { "HDMI ケーブル", new[] { CableConnectorType.Hdmi, CableConnectorType.Hdmi } },
                { "USB Type-C ケーブル", new[] { CableConnectorType.UsbC, CableConnectorType.UsbC } },
                { "LAN ケーブル", new[] { CableConnectorType.Rj45, CableConnectorType.Rj45 } },
                { "ミニプラグ ケーブル", new[] { CableConnectorType.MiniPhone, CableConnectorType.MiniPhone } },
                { "スピーカーケーブル", new[] { CableConnectorType.Speakon, CableConnectorType.Speakon } },
                { "DMX ケーブル", new[] { CableConnectorType.Xlr5Female, CableConnectorType.Xlr5Male } },
                { "BNC ケーブル", new[] { CableConnectorType.Bnc, CableConnectorType.Bnc } },
                { "電源の延長ケーブル", new[] { CableConnectorType.IecC14, CableConnectorType.IecC13 } },
                // 1.0.0 からある「〜ケーブル」の種類にも、1.1.0 で端子を付けた
                { "電源ケーブル（標準）", new[] { CableConnectorType.AcPlug2PE, CableConnectorType.IecC13 } },
                { "電源ケーブル（太・硬い）", new[] { CableConnectorType.AcPlug2PE, CableConnectorType.IecC13 } },
                { "マイク・音響ケーブル", new[] { CableConnectorType.XlrFemale, CableConnectorType.Phone } },
                { "細いケーブル", new[] { CableConnectorType.UsbA, CableConnectorType.UsbC } },
                { "太い多芯ケーブル", new[] { CableConnectorType.Speakon, CableConnectorType.Speakon } },
                { "AC アダプターのコード", new[] { CableConnectorType.None, CableConnectorType.DcPlug } },
                { "VGA ケーブル", new[] { CableConnectorType.Vga, CableConnectorType.Vga } },
                { "DVI ケーブル", new[] { CableConnectorType.Dvi, CableConnectorType.Dvi } },
                { "プリンターのケーブル", new[] { CableConnectorType.DSub25, CableConnectorType.Centronics36 } },
                { "AC アダプターのコード（DC プラグ L字）", new[] { CableConnectorType.None, CableConnectorType.DcPlugL } },
            };
            foreach (KeyValuePair<string, CableConnectorType[]> pair in cases)
            {
                CablePresets.Preset preset = CablePresets.Find(pair.Key);
                Assert.IsNotNull(preset, pair.Key);
                var s = new CableSettings();
                preset.apply(s);
                Assert.AreEqual(pair.Value[0], s.startConnector, pair.Key);
                Assert.AreEqual(pair.Value[1], s.endConnector, pair.Key);
                // 種類の太さのケーブルが、倍率を上げずに端子へ入る
                foreach (CableConnectorType type in pair.Value)
                {
                    if (type == CableConnectorType.None) continue;
                    Assert.AreEqual(1f, CableConnectorBuilder.GetEffectiveScale(type, 1f, s.diameter * 0.5f), 1e-6f, pair.Key + " " + type);
                }
            }
            // 前からある種類は、足した種類より前に並んだまま
            Assert.AreEqual("電源ケーブル（標準）", CablePresets.TYPES[0].name);
            Assert.AreEqual("太い多芯ケーブル", CablePresets.TYPES[11].name);
        }

        // ---------- プリセット・設定 ----------

        [Test]
        public void TypeMenu_GroupsEveryTypeByCategory_WithoutChangingTypeOrder()
        {
            int[] typeOfItem;
            string[] items = CablePresets.BuildTypeMenu(out typeOfItem);
            Assert.AreEqual(items.Length, typeOfItem.Length);
            Assert.AreEqual("カスタム", items[0]);
            Assert.AreEqual(-1, typeOfItem[0]);
            // どの種類も、ちょうど 1 回、決めた分類の下に出る
            Assert.AreEqual(CablePresets.TYPES.Length + 1, items.Length);
            for (int i = 0; i < CablePresets.TYPES.Length; i++)
            {
                CablePresets.Preset type = CablePresets.TYPES[i];
                Assert.IsTrue(CablePresets.HasCategory(type), "分類が無い: " + type.name);
                int at = System.Array.IndexOf(typeOfItem, i);
                Assert.That(at, Is.GreaterThan(0), type.name);
                Assert.AreEqual(CablePresets.CategoryOf(type) + "/" + type.MenuLabel, items[at]);
            }
            // 分類は決めた順に並ぶ
            int last = -1;
            for (int k = 1; k < items.Length; k++)
            {
                int order = System.Array.IndexOf(CablePresets.CATEGORIES, items[k].Substring(0, items[k].IndexOf('/')));
                Assert.That(order, Is.GreaterThanOrEqualTo(last), items[k]);
                last = order;
            }
            // 種類の並び（保存した番号）は変えない
            Assert.AreEqual("電源ケーブル（標準）", CablePresets.TYPES[0].name);
        }

        [Test]
        public void Presets_SplitIntoTypesAndStyles()
        {
            Assert.AreEqual(CablePresets.ALL.Length, CablePresets.TYPES.Length + CablePresets.STYLES.Length);
            Assert.AreEqual(3, CablePresets.STYLES.Length);
            foreach (CablePresets.Preset style in CablePresets.STYLES)
            {
                Assert.IsFalse(string.IsNullOrEmpty(style.shortName));
                // 置き方は、太さ・硬さ・端子を変えない
                var s = new CableSettings { diameter = 0.0123f, bendStiffness = 0.11f, startConnector = CableConnectorType.Phone };
                style.apply(s);
                Assert.AreEqual(0.0123f, s.diameter);
                Assert.AreEqual(0.11f, s.bendStiffness);
                Assert.AreEqual(CableConnectorType.Phone, s.startConnector);
            }
            // スクリプトの接続指定は、名前の前方一致でプリセットを引く
            Assert.IsNotNull(CablePresets.Find("機材の電源ケーブル"));
            Assert.IsNotNull(CablePresets.Find("RCA ケーブル"));
            Assert.IsNull(CablePresets.Find("ないプリセット"));
            Assert.IsNull(CablePresets.Find(""));
        }

        [Test]
        public void Presets_KeepRecordedNames_AndOldStyleName()
        {
            // スクリプト（CableConnection.preset）は、種類を名前の先頭で呼ぶ。一覧の表記を足しても、名前は変えない
            foreach (string recorded in new[] { "RCA ケーブル", "マイク・音響ケーブル", "延長コード・リール", "機材の電源ケーブル", "電源ケーブル（標準）" })
            {
                CablePresets.Preset found = CablePresets.Find(recorded);
                Assert.IsNotNull(found, recorded);
                Assert.IsFalse(found.isStyle, recorded);
                Assert.That(found.MenuLabel, Does.StartWith(found.name));
            }
            // 一覧に出す文字に「/」があると、Unity のドロップダウンが階層に分けてしまう
            foreach (CablePresets.Preset type in CablePresets.TYPES) Assert.That(type.MenuLabel, Does.Not.Contain("/"), type.name);
            // 端子を入れない種類は、一覧でそれが分かる
            foreach (CablePresets.Preset type in CablePresets.TYPES)
            {
                var s = new CableSettings();
                type.apply(s);
                if (!s.HasConnector) Assert.That(type.MenuLabel, Does.Contain("端子なし"), type.name);
            }
            // 以前の置き方の名前でも引ける
            CablePresets.Preset gather = CablePresets.Find("置き方: 余りを巻いて置いた");
            Assert.IsNotNull(gather);
            Assert.AreEqual("輪にして置く", gather.shortName);
            Assert.AreSame(gather, CablePresets.Find("置き方: 余りを束ねて置いた"));
            foreach (CablePresets.Preset style in CablePresets.STYLES) Assert.IsFalse(string.IsNullOrEmpty(style.summary), style.name);
        }

        [Test]
        public void Connector_DisplayName_SaysWhichSide()
        {
            Assert.AreEqual("なし", CableConnectorBuilder.DisplayName(CableConnectorType.None));
            Assert.That(CableConnectorBuilder.DisplayName(CableConnectorType.AcPlug2P), Does.Contain("コンセント"));
            Assert.That(CableConnectorBuilder.DisplayName(CableConnectorType.IecC13), Does.Contain("機材"));
            Assert.AreEqual("RCA", CableConnectorBuilder.DisplayName(CableConnectorType.Rca));
        }

        [Test]
        public void Shape_NearTableEdge_KeepsLength()
        {
            // 机の上の 2 台を RCA でつなぐ。端子は机の縁を向いていて、縁まで 7 cm しかない。
            // うねりが縁を越えると床まで落ちる計算になるので、越えない形を選べないと、まっすぐで短い形になってしまう
            foreach (float edge in new[] { 0.2f, 0.35f })
            {
                for (int seed = 1; seed <= 20; seed++)
                {
                    var data = ScriptableObject.CreateInstance<CableData>();
                    try
                    {
                        data.autoLength = true;
                        CablePresets.Find("RCA ケーブル").apply(data.settings);
                        data.settings.seed = seed;
                        data.controlPoints.Add(new CableControlPoint { position = new Vector3(0.46f, 0.805f, 0.13f), pinned = true, useDirection = true, direction = Vector3.forward });
                        data.controlPoints.Add(new CableControlPoint { position = new Vector3(-0.44f, 0.795f, 0.13f), pinned = true, useDirection = true, direction = Vector3.forward });
                        data.ApplyAutoLength();
                        float tableEdge = edge;
                        CableShapeInitializer.GroundSampler ground = (Vector3 position, float fromY, out float groundY) =>
                        {
                            groundY = position.z < tableEdge && fromY > 0.75f ? 0.75f : 0f;
                            return true;
                        };
                        var result = CableShapeInitializer.Generate(data.settings, data.controlPoints, ground);
                        Assert.IsNotNull(result.positions, result.warning);
                        float actual = CableMath.PolylineLength(result.positions, result.positions.Length);
                        Assert.AreEqual(data.settings.cableLength, actual, data.settings.cableLength * 0.05f, $"縁 {edge} m、種 {seed}：{result.warning}");
                        Assert.IsTrue(string.IsNullOrEmpty(result.warning), result.warning);
                    }
                    finally
                    {
                        Object.DestroyImmediate(data);
                    }
                }
            }
        }

        [Test]
        public void Terminal_FindOnRay_ConnectsAPortOfAPropWithoutCollider()
        {
            // 同梱の電源タップと同じ：Collider が無く、差し込み口は上面（床から 4.2 cm）にある。光線は床に当たる
            var strip = new GameObject("__CableTerminalRayStrip");
            try
            {
                strip.transform.position = new Vector3(70f, 300f, 70f);
                Transform outlet = new GameObject("Port_Outlet1").transform;
                outlet.SetParent(strip.transform, false);
                outlet.localPosition = new Vector3(0f, 0.042f, 0f);
                Transform back = new GameObject("Port_Back").transform;
                back.SetParent(strip.transform, false);
                back.localPosition = new Vector3(0.3f, 0.042f, 0.4f);
                Vector3 floor = strip.transform.position;
                float limit = CableSceneHandles.TERMINAL_SNAP_DISTANCE;

                // 斜め上から差し込み口を狙う。床に当たった点は差し込み口から 4 cm より遠い
                Vector3 eye = outlet.position + new Vector3(0f, 1f, -1f);
                var ray = new Ray(eye, outlet.position - eye);
                float enter = (floor.y - eye.y) / ray.direction.y;
                Vector3 hit = ray.GetPoint(enter);
                Assert.Greater(Vector3.Distance(hit, outlet.position), 0.04f);
                Assert.IsNull(CableSceneHandles.FindNearbyTerminal(strip, hit, limit));
                Assert.AreSame(outlet, CableSceneHandles.FindTerminalOnRay(strip, ray, hit, limit));

                // 光線から 3 cm より離れていれば、つながない
                var aside = new Ray(eye + new Vector3(0.05f, 0f, 0f), ray.direction);
                Assert.IsNull(CableSceneHandles.FindTerminalOnRay(strip, aside, hit + new Vector3(0.05f, 0f, 0f), limit));

                // 当たった面より奥にある目印（機材の裏側など）は、光線の近くでも選ばない
                Vector3 eyeBack = back.position + new Vector3(0f, 0f, -1f);
                var throughFront = new Ray(eyeBack, Vector3.forward);
                Vector3 frontFace = back.position + new Vector3(0f, 0f, -0.3f);
                Assert.IsNull(CableSceneHandles.FindTerminalOnRay(strip, throughFront, frontFace, limit));
                Assert.IsNull(CableSceneHandles.FindTerminalOnRay(null, ray, hit, limit));
            }
            finally
            {
                Object.DestroyImmediate(strip);
            }
        }

        [Test]
        public void Terminal_FindAround_ShowsThePortsOfTheDeviceUnderTheMouse()
        {
            var device = new GameObject("__CableTerminalAroundDevice");
            var other = new GameObject("__CableTerminalAroundOther");
            try
            {
                device.transform.position = new Vector3(90f, 300f, 90f);
                other.transform.position = new Vector3(90f, 300f, 95f);
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
                body.transform.SetParent(device.transform, false);
                Transform a = new GameObject("Port_A").transform;
                a.SetParent(device.transform, false);
                a.localPosition = new Vector3(0.1f, 0f, 0.5f);
                Transform b = new GameObject("Port_B").transform;
                b.SetParent(device.transform, false);
                b.localPosition = new Vector3(-0.2f, 0f, 0.5f);
                // 部品の付いた子は目印ではない
                var lamp = new GameObject("Lamp", typeof(Light));
                lamp.transform.SetParent(device.transform, false);
                lamp.transform.localPosition = new Vector3(0f, 0f, 0.5f);
                // 別の機材の目印は、マウスの下の物の側から見つからない
                Transform elsewhere = new GameObject("Port_Other").transform;
                elsewhere.SetParent(other.transform, false);

                var shown = new List<Transform>();
                Vector3 onFace = device.transform.position + new Vector3(0f, 0f, 0.5f);
                // 押す前に、機材の差し込み口をすべて見せる（つながる 3 cm より外にあっても）
                CableSceneHandles.FindTerminalsAround(body, onFace, CableSceneHandles.TERMINAL_REVEAL_DISTANCE, shown);
                CollectionAssert.AreEquivalent(new[] { a, b }, shown);
                Assert.IsNull(CableSceneHandles.FindNearbyTerminal(body, onFace, CableSceneHandles.TERMINAL_SNAP_DISTANCE));
                // 離れた所では見せない
                CableSceneHandles.FindTerminalsAround(body, onFace + new Vector3(0f, 0f, 2f), CableSceneHandles.TERMINAL_REVEAL_DISTANCE, shown);
                Assert.AreEqual(0, shown.Count);
                CableSceneHandles.FindTerminalsAround(null, onFace, CableSceneHandles.TERMINAL_REVEAL_DISTANCE, shown);
                Assert.AreEqual(0, shown.Count);
            }
            finally
            {
                Object.DestroyImmediate(device);
                Object.DestroyImmediate(other);
            }
        }

        [Test]
        public void Terminal_FindNearby_PicksClosestEmptyChild()
        {
            var device = new GameObject("__CableTerminalTestDevice");
            try
            {
                device.transform.position = new Vector3(80f, 300f, 80f);
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
                body.transform.SetParent(device.transform, false);
                Transform near = new GameObject("Port_Near").transform;
                near.SetParent(device.transform, false);
                near.localPosition = new Vector3(0.1f, 0f, 0.5f);
                Transform far = new GameObject("Port_Far").transform;
                far.SetParent(device.transform, false);
                far.localPosition = new Vector3(-0.2f, 0f, 0.5f);
                // 部品の付いた子（ライトなど）は、目印ではない
                var lamp = new GameObject("Lamp", typeof(Light));
                lamp.transform.SetParent(device.transform, false);
                lamp.transform.localPosition = new Vector3(0.3f, 0f, 0.5f);

                Vector3 origin = device.transform.position;
                float limit = CableSceneHandles.TERMINAL_SNAP_DISTANCE;
                // クリックしたのは本体のメッシュ。目印はその兄弟なので、親を 1 段上がって見つける
                Assert.AreSame(near, CableSceneHandles.FindNearbyTerminal(body, origin + new Vector3(0.12f, 0.01f, 0.5f), limit));
                Assert.AreSame(far, CableSceneHandles.FindNearbyTerminal(body, origin + new Vector3(-0.21f, 0f, 0.5f), limit));
                // 4 cm 離れていれば、つながない
                Assert.IsNull(CableSceneHandles.FindNearbyTerminal(body, origin + new Vector3(0.14f, 0f, 0.5f), limit));
                Assert.IsNull(CableSceneHandles.FindNearbyTerminal(body, origin + new Vector3(0.3f, 0f, 0.5f), limit));
                Assert.IsNull(CableSceneHandles.FindNearbyTerminal(null, origin, limit));
            }
            finally
            {
                Object.DestroyImmediate(device);
            }
        }

        /// <summary>上から見た向きが、始点から終点までに回った合計（ラジアン、符号つき）</summary>
        private static float NetWinding(Vector3[] p)
        {
            float total = 0f;
            for (int i = 1; i < p.Length - 1; i++)
            {
                Vector2 u = new Vector2(p[i].x - p[i - 1].x, p[i].z - p[i - 1].z);
                Vector2 v = new Vector2(p[i + 1].x - p[i].x, p[i + 1].z - p[i].z);
                if (u.sqrMagnitude < 1e-12f || v.sqrMagnitude < 1e-12f) continue;
                total += Vector2.SignedAngle(u, v) * Mathf.Deg2Rad;
            }
            return total;
        }

        [Test]
        public void GatherLoops_CoilsExcessInOnePlace()
        {
            var settings = new CableSettings { cableLength = 3f, diameter = 0.005f, segmentLength = 0.01f, bendStiffness = 0.3f };
            CablePresets.Find("置き方: 余りを巻いて置いた").apply(settings);
            settings.loopRadius = 0.06f;
            Assert.IsTrue(settings.gatherLoops);
            float r = settings.Radius;
            var points = new List<CableControlPoint>
            {
                new CableControlPoint { position = new Vector3(-0.6f, r, 0), pinned = true },
                new CableControlPoint { position = new Vector3(0.6f, r, 0), pinned = true },
            };
            CableShapeInitializer.GroundSampler ground = (Vector3 position, float fromY, out float groundY) =>
            {
                groundY = 0f;
                return true;
            };
            var result = CableShapeInitializer.Generate(settings, points, ground);
            Assert.IsNotNull(result.positions, result.warning);
            Vector3[] p = result.positions;

            // 同じ向きに 2 巻き以上している（ばらばらの輪は向きがまちまちで、蛇行は差し引きほぼ 0）
            Assert.That(Mathf.Abs(NetWinding(p)), Is.GreaterThan(4f * Mathf.PI * 0.9f));
            // 両端は指定した位置のまま
            Assert.That(Vector3.Distance(p[0], points[0].position), Is.LessThan(1e-3f));
            Assert.That(Vector3.Distance(p[p.Length - 1], points[1].position), Is.LessThan(1e-3f));
            // 巻いた所は、広がる範囲の中に収まる
            foreach (Vector3 q in p) Assert.That(Mathf.Abs(q.z), Is.LessThan(settings.spreadWidth + 0.05f));
        }

        [Test]
        public void GatherLoops_OnlyCoilStyleTurnsItOn()
        {
            foreach (CablePresets.Preset style in CablePresets.STYLES)
            {
                // ほかの置き方を選んだら、巻く設定は外れる
                var s = new CableSettings { gatherLoops = true };
                style.apply(s);
                Assert.AreEqual(style.shortName == "輪にして置く", s.gatherLoops, style.name);
            }
            Assert.IsFalse(new CableSettings().gatherLoops);
        }

        [Test]
        public void ControlPoint_LaysOnFloor_AndStandsOnDemand()
        {
            const float RADIUS = 0.004f;
            // 床（上向きの面）に置いた点
            var cp = new CableControlPoint { surfaceNormal = Vector3.up, surfacePoint = new Vector3(1f, 0f, 2f) };
            Assert.IsTrue(cp.SurfaceFacesUp);
            cp.LayOnSurface(RADIUS);
            Assert.IsFalse(cp.useDirection, "寝かせたら向きは指定しない");
            Assert.AreEqual(RADIUS, cp.position.y, 1e-6f, "半径ぶん浮かせる");

            // 「面に垂直」で立たせる（端子つきは面の上に置く）
            cp.StandOnSurface(RADIUS, true);
            Assert.IsTrue(cp.useDirection);
            Assert.AreEqual(Vector3.up, cp.direction);
            Assert.AreEqual(0f, cp.position.y, 1e-6f, "端子が面に挿さる位置");

            // 端子なしで立たせるときは、浮かせたまま
            cp.StandOnSurface(RADIUS, false);
            Assert.AreEqual(RADIUS, cp.position.y, 1e-6f);

            // 壁は上向きではない
            var wall = new CableControlPoint { surfaceNormal = Vector3.forward, surfacePoint = Vector3.zero };
            Assert.IsFalse(wall.SurfaceFacesUp);

            // 面が分からない点は、何もしない
            var free = new CableControlPoint { position = Vector3.one, useDirection = false };
            free.StandOnSurface(RADIUS, true);
            Assert.IsFalse(free.useDirection);
            Assert.AreEqual(Vector3.one, free.position);
        }

        [Test]
        public void Validate_ClampsScriptValues()
        {
            var s = new CableSettings
            {
                bendStiffness = 3f, shapeMemory = -1f, loopAmount = 2f, curlStrength = -0.5f, meanderStrength = 9f,
                friction = 5f, damping = 2f, capHeight = 4f, startConnectorRoll = 400f, endConnectorRoll = -400f,
            };
            s.Validate();
            Assert.AreEqual(1f, s.bendStiffness);
            Assert.AreEqual(0f, s.shapeMemory);
            Assert.AreEqual(1f, s.loopAmount);
            Assert.AreEqual(0f, s.curlStrength);
            Assert.AreEqual(1f, s.meanderStrength);
            Assert.AreEqual(1.5f, s.friction);
            Assert.AreEqual(1f, s.damping);
            Assert.AreEqual(1f, s.capHeight);
            Assert.AreEqual(180f, s.startConnectorRoll);
            Assert.AreEqual(-180f, s.endConnectorRoll);
        }

        [Test]
        public void EffectiveSampleSpacing_IsLimitedByRadius()
        {
            var s = new CableSettings();
            // 既定（直径 8 mm、折れの上限あり）では、半径 4 mm より粗くならない
            Assert.AreEqual(0.004f, s.EffectiveMeshSampleSpacing, 1e-6f);
            s.maxBendAngle = 0f;
            Assert.AreEqual(s.meshSampleSpacing, s.EffectiveMeshSampleSpacing, 1e-6f);
        }

        // ---------- つなぐ先 ----------

        [Test]
        public void TerminalPath_RoundTrips_WithSameNameSiblings()
        {
            var root = new GameObject("__CableTerminalTestRoot");
            try
            {
                var a = new GameObject("Port");
                var b = new GameObject("Port");
                var c = new GameObject("Other");
                a.transform.SetParent(root.transform);
                c.transform.SetParent(root.transform);
                b.transform.SetParent(root.transform);
                var deep = new GameObject("Deep");
                deep.transform.SetParent(b.transform);

                Assert.AreEqual("__CableTerminalTestRoot/Port", CableAutoRouter.GetPath(a.transform));
                Assert.AreEqual("__CableTerminalTestRoot/Port[1]/Deep", CableAutoRouter.GetPath(deep.transform));
                Assert.AreSame(a.transform, CableAutoRouter.FindByPath(CableAutoRouter.GetPath(a.transform)));
                Assert.AreSame(b.transform, CableAutoRouter.FindByPath(CableAutoRouter.GetPath(b.transform)));
                Assert.AreSame(deep.transform, CableAutoRouter.FindByPath(CableAutoRouter.GetPath(deep.transform)));
                Assert.IsNull(CableAutoRouter.GetPath(null));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ApplyTerminal_SetsPositionDirectionAndRoll()
        {
            CableData data = CreateData(new Vector3(0, 0, 0), new Vector3(1, 0, 0), 3f, 3);
            data.settings.startConnector = CableConnectorType.UsbA;
            var terminal = new GameObject("__CableTerminalTest");
            try
            {
                terminal.transform.position = new Vector3(0.3f, 0.8f, -0.2f);
                // +Z を横へ、+Y（端子の上）を斜めへ向ける
                terminal.transform.rotation = Quaternion.LookRotation(Vector3.right, new Vector3(0, 1, 1));
                Assert.IsTrue(CableAutoRouter.ApplyTerminal(data, true, terminal.transform));
                Assert.That(Vector3.Distance(terminal.transform.position, data.controlPoints[0].position), Is.LessThan(1e-6f));
                Assert.That(Vector3.Angle(Vector3.right, data.controlPoints[0].direction), Is.LessThan(0.01f));
                // 回転を当てた「端子の上」が、Transform の +Y と一致する
                Vector3 axis = -terminal.transform.forward;
                Vector3 up = Quaternion.AngleAxis(data.settings.startConnectorRoll, axis) * CableConnectorBuilder.RollBaseUp(axis);
                Assert.That(Vector3.Angle(terminal.transform.up, up), Is.LessThan(0.05f));
                // 同じ状態でもう一度呼んでも「変わっていない」
                Assert.IsFalse(CableAutoRouter.ApplyTerminal(data, true, terminal.transform));
                // 終点は端子なしなので、回転は触らない
                data.settings.endConnectorRoll = 12f;
                Assert.IsTrue(CableAutoRouter.ApplyTerminal(data, false, terminal.transform));
                Assert.AreEqual(12f, data.settings.endConnectorRoll);
            }
            finally
            {
                Object.DestroyImmediate(terminal);
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Regenerate_FollowsTerminals_FromWindowRecord()
        {
            var root = new GameObject("__CableRegenerateTestRoot");
            var from = new GameObject("PortA");
            var to = new GameObject("PortB");
            from.transform.SetParent(root.transform);
            to.transform.SetParent(root.transform);
            from.transform.position = new Vector3(20f, 0.3f, 20f);
            from.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            to.transform.position = new Vector3(21f, 0.3f, 20f);
            to.transform.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);

            CableData data = CreateData(from.transform.position, to.transform.position, 3f, 5);
            data.settings.maxSteps = 30;
            data.settings.startConnector = CableConnectorType.Rca;
            data.controlPoints[0].useDirection = true;
            data.controlPoints[1].useDirection = true;
            data.autoLength = true;
            data.lengthSlack = 0.5f;
            data.fromPath = CableAutoRouter.GetPath(from.transform);
            data.toPath = CableAutoRouter.GetPath(to.transform);
            CableAutoRouter.ApplyTerminal(data, true, from.transform);
            CableAutoRouter.ApplyTerminal(data, false, to.transform);
            data.ApplyAutoLength();
            float lengthBefore = data.settings.cableLength;

            GameObject go = null;
            try
            {
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                CableData asset;
                go = CableAssetBaker.BakeNew(data, TEMP_FOLDER, "TestLinked", out asset);
                Assert.IsNotNull(go);
                Assert.IsTrue(asset.HasTerminalLink);
                Assert.IsTrue(CableAutoRouter.CanRegenerate(asset));
                Assert.AreEqual(1, CableAutoRouter.CollectRegenerable(new[] { root, go }).Count);

                // 終点の機材を動かして作り直す
                to.transform.position = new Vector3(23f, 0.6f, 21f);
                CableBackup.RootFolder = BACKUP_FOLDER;
                string line = CableAutoRouter.Regenerate(go, out message, true);
                Assert.That(line, Does.Contain("作り直した"), line);

                var loaded = ScriptableObject.CreateInstance<CableData>();
                CableAssetBaker.LoadToWorking(asset, go, loaded);
                int last = loaded.controlPoints.Count - 1;
                Assert.That(Vector3.Distance(from.transform.position, loaded.controlPoints[0].position), Is.LessThan(1e-4f));
                Assert.That(Vector3.Distance(to.transform.position, loaded.controlPoints[last].position), Is.LessThan(1e-4f));
                Assert.That(Vector3.Distance(to.transform.position, loaded.positions[loaded.positions.Length - 1]), Is.LessThan(1e-3f));
                Assert.That(loaded.settings.cableLength, Is.GreaterThan(lengthBefore + 1f), "長さの自動が効いていない");
                Assert.IsTrue(loaded.autoLength);
                Assert.AreEqual(CableConnectorType.Rca, loaded.settings.startConnector);
                Object.DestroyImmediate(loaded);

                // 端子が見つからなければ失敗を返し、アセットは変えない
                Object.DestroyImmediate(to);
                line = CableAutoRouter.Regenerate(go, out message);
                Assert.That(line, Does.Contain("失敗"), line);
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(data);
                CleanBackup();
            }
        }

        // ---------- 作り直しの確認と、控えからの復元 ----------

        // テストの控えは本物（Library/TokageWorks/CableBackup）と別の場所に置く
        private const string BACKUP_FOLDER = "Temp/__CableBackupTest";

        private static void CleanBackup()
        {
            if (System.IO.Directory.Exists(BACKUP_FOLDER)) System.IO.Directory.Delete(BACKUP_FOLDER, true);
            CableBackup.RootFolder = null;
        }

        // ---------- 1.0.0 の保存先（Assets/GeneratedCables）からの移し替え ----------

        private const string MIGRATION_ROOT = "Assets/__CableMigrationTest";
        private const string MIGRATION_FROM = MIGRATION_ROOT + "/Old";
        private const string MIGRATION_TO = MIGRATION_ROOT + "/New/Cables";

        /// <summary>中身の無いケーブルのアセットを作る（移し替えでは、種類が CableData であることだけを見る）</summary>
        private static string CreateCableAsset(string folder, string name)
        {
            Assert.IsTrue(CableAssetBaker.EnsureFolder(folder));
            string path = folder + "/" + name + ".asset";
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<CableData>(), path);
            return AssetDatabase.AssetPathToGUID(path);
        }

        [Test]
        public void LegacyFolder_MovesTheWholeFolder_KeepingGuids()
        {
            try
            {
                string a = CreateCableAsset(MIGRATION_FROM, "CableA");
                string b = CreateCableAsset(MIGRATION_FROM + "/Sub", "CableB");

                string message = CableLegacyFolder.Migrate(MIGRATION_FROM, MIGRATION_TO);

                Assert.IsNotNull(message);
                Assert.That(message, Does.Contain("2 個"), message);
                Assert.IsFalse(AssetDatabase.IsValidFolder(MIGRATION_FROM));
                Assert.AreEqual(MIGRATION_TO + "/CableA.asset", AssetDatabase.GUIDToAssetPath(a));
                Assert.AreEqual(MIGRATION_TO + "/Sub/CableB.asset", AssetDatabase.GUIDToAssetPath(b));
            }
            finally
            {
                AssetDatabase.DeleteAsset(MIGRATION_ROOT);
            }
        }

        [Test]
        public void LegacyFolder_MergesIntoAnExistingFolder_AndLeavesNameClashes()
        {
            try
            {
                string kept = CreateCableAsset(MIGRATION_TO, "Cable");
                string clash = CreateCableAsset(MIGRATION_FROM, "Cable");
                string other = CreateCableAsset(MIGRATION_FROM, "Other");

                string message = CableLegacyFolder.Migrate(MIGRATION_FROM, MIGRATION_TO);

                Assert.IsNotNull(message);
                Assert.That(message, Does.Contain("1 個"), message);
                Assert.That(message, Does.Contain("Cable.asset"), message);
                Assert.AreEqual(MIGRATION_TO + "/Cable.asset", AssetDatabase.GUIDToAssetPath(kept));
                Assert.AreEqual(MIGRATION_FROM + "/Cable.asset", AssetDatabase.GUIDToAssetPath(clash));
                Assert.AreEqual(MIGRATION_TO + "/Other.asset", AssetDatabase.GUIDToAssetPath(other));
                Assert.IsTrue(AssetDatabase.IsValidFolder(MIGRATION_FROM), "移せなかったものがあるので、元のフォルダは残す");

                // 同じ名前が無くなれば、次に開いたときに残りも移り、元のフォルダは消える
                AssetDatabase.DeleteAsset(MIGRATION_TO + "/Cable.asset");
                message = CableLegacyFolder.Migrate(MIGRATION_FROM, MIGRATION_TO);
                Assert.That(message, Does.Contain("1 個"), message);
                Assert.AreEqual(MIGRATION_TO + "/Cable.asset", AssetDatabase.GUIDToAssetPath(clash));
                Assert.IsFalse(AssetDatabase.IsValidFolder(MIGRATION_FROM));
            }
            finally
            {
                AssetDatabase.DeleteAsset(MIGRATION_ROOT);
            }
        }

        [Test]
        public void LegacyFolder_LeavesFoldersWithoutCables()
        {
            try
            {
                Assert.IsTrue(CableAssetBaker.EnsureFolder(MIGRATION_FROM));
                AssetDatabase.CreateAsset(new Material(Shader.Find("Standard")), MIGRATION_FROM + "/NotACable.mat");

                Assert.IsNull(CableLegacyFolder.Migrate(MIGRATION_FROM, MIGRATION_TO));
                Assert.IsNull(CableLegacyFolder.Migrate(MIGRATION_ROOT + "/Missing", MIGRATION_TO));
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Material>(MIGRATION_FROM + "/NotACable.mat"));
                Assert.IsFalse(AssetDatabase.IsValidFolder(MIGRATION_TO));
            }
            finally
            {
                AssetDatabase.DeleteAsset(MIGRATION_ROOT);
            }
        }

        [Test]
        public void LegacyFolder_KeepsTheBackupRestorable()
        {
            try
            {
                string guid = CreateCableAsset(MIGRATION_FROM, "Cable");
                var asset = AssetDatabase.LoadAssetAtPath<CableData>(AssetDatabase.GUIDToAssetPath(guid));
                CableBackup.RootFolder = BACKUP_FOLDER;
                CableBackup.Begin("テスト");
                Assert.IsTrue(CableBackup.Add(asset));

                Assert.IsNotNull(CableLegacyFolder.Migrate(MIGRATION_FROM, MIGRATION_TO));

                string log = CableBackup.RestoreLast();
                Assert.That(log, Does.Contain(MIGRATION_TO + "/Cable.asset: 戻した"), log);
            }
            finally
            {
                AssetDatabase.DeleteAsset(MIGRATION_ROOT);
                CleanBackup();
            }
        }

        /// <summary>両端を端子につないで保存したケーブルを作る（床の上、長さは自動）</summary>
        private static GameObject BakeLinkedCable(string name, out GameObject root, out Transform from, out Transform to, out CableData asset)
        {
            root = new GameObject("__CableRegenerateTestRoot");
            from = new GameObject("PortA").transform;
            to = new GameObject("PortB").transform;
            from.SetParent(root.transform);
            to.SetParent(root.transform);
            from.position = new Vector3(40f, 0.3f, 40f);
            from.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            to.position = new Vector3(41.5f, 0.3f, 40f);
            to.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);

            CableData data = CreateData(from.position, to.position, 3f, 5);
            try
            {
                data.settings.maxSteps = 30;
                data.controlPoints[0].useDirection = true;
                data.controlPoints[1].useDirection = true;
                data.autoLength = true;
                data.fromPath = CableAutoRouter.GetPath(from);
                data.toPath = CableAutoRouter.GetPath(to);
                CableAutoRouter.ApplyTerminal(data, true, from);
                CableAutoRouter.ApplyTerminal(data, false, to);
                data.ApplyAutoLength();
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                return CableAssetBaker.BakeNew(data, TEMP_FOLDER, name, out asset);
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        private static byte[] ReadAssetFile(CableData asset)
        {
            return System.IO.File.ReadAllBytes(AssetDatabase.GetAssetPath(asset));
        }

        [Test]
        public void Regenerate_UnmovedTerminals_ChangesNothing()
        {
            GameObject root = null, go = null;
            try
            {
                CableBackup.RootFolder = BACKUP_FOLDER;
                Transform from, to;
                CableData asset;
                go = BakeLinkedCable("TestUnmoved", out root, out from, out to, out asset);
                byte[] before = ReadAssetFile(asset);

                CableAutoRouter.RegeneratePlan plan = CableAutoRouter.Plan(go);
                Assert.AreEqual(CableAutoRouter.RegenerateKind.Unchanged, plan.kind, plan.Describe());
                Assert.IsFalse(plan.NeedsConfirm);

                string message;
                string line = CableAutoRouter.Regenerate(go, out message);
                Assert.That(line, Does.Contain("変更なし"), line);
                // 確認なしで通しても、まとめて通しても、ファイルは 1 バイトも変わらない
                string all = CableAutoRouter.RegenerateAll(new List<GameObject> { go }, null);
                Assert.That(all, Does.Contain("変更なし"), all);
                CollectionAssert.AreEqual(before, ReadAssetFile(asset));
                Assert.IsFalse(CableBackup.HasBackup, "何も変えないのに控えを作っている");
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                if (root != null) Object.DestroyImmediate(root);
                CleanBackup();
            }
        }

        /// <summary>机の上で 2 台の機材をつないだケーブルを、機材を動かしてから合わせ直しても、机を突き抜けない</summary>
        [Test]
        public void RegenerateAll_OnADesk_AfterTheDeviceMoves_DoesNotGoThroughTheDesk()
        {
            GameObject root = null;
            var cables = new List<GameObject>();
            try
            {
                CableBackup.RootFolder = BACKUP_FOLDER;
                // 見本のシーンと同じ寸法の机と機材（天板の上面は高さ 0.74 m）
                Vector3 o = new Vector3(60f, 0f, 60f);
                root = new GameObject("__CableDeskRefitRoot");
                DeskBox("TestFloor", o + new Vector3(0f, -0.05f, 0f), new Vector3(30f, 0.1f, 30f), root.transform);
                DeskBox("TestDeskTop", o + new Vector3(0f, 0.72f, 0f), new Vector3(1.6f, 0.04f, 0.7f), root.transform);
                GameObject mixer = DeskBox("TestMixer", o + new Vector3(-0.36f, 0.79f, -0.04f), new Vector3(0.34f, 0.10f, 0.34f), root.transform);
                GameObject player = DeskBox("TestPlayer", o + new Vector3(0.34f, 0.80f, -0.04f), new Vector3(0.42f, 0.12f, 0.34f), root.transform);
                Transform mixerIn = DeskPort("Port_In", mixer, o + new Vector3(-0.44f, 0.795f, 0.13f));
                Transform playerOut = DeskPort("Port_Out", player, o + new Vector3(0.46f, 0.805f, 0.13f));
                Physics.SyncTransforms();

                var list = new[]
                {
                    new CableConnection
                    {
                        name = "TestDeskRca",
                        fromPath = CableAutoRouter.GetPath(playerOut),
                        toPath = CableAutoRouter.GetPath(mixerIn),
                        preset = "RCA ケーブル",
                        slack = 0.35f,
                        seed = 4,
                    },
                };
                string log = CableAutoRouter.ConnectAll(list, TEMP_FOLDER, root.transform, true);
                Assert.That(log, Does.Not.Contain("失敗"), log);
                GameObject go = root.transform.Find("TestDeskRca").gameObject;
                cables.Add(go);
                Assert.AreEqual(0, DeskHits(go).Count, "作った直後に机を突き抜けている: " + DescribeDeskHits(go));

                foreach (float dx in new[] { -0.16f, 0.10f, -0.05f })
                {
                    mixer.transform.position += new Vector3(dx, 0f, 0f);
                    Physics.SyncTransforms();
                    string all = CableAutoRouter.RegenerateAll(cables, text => true);
                    Assert.That(all, Does.Contain("作り直した").Or.Contain("端だけ寄せた"), all);
                    Assert.AreEqual(0, DeskHits(go).Count, $"機材を {dx:0.00} m 動かして合わせ直したら突き抜けた: " + DescribeDeskHits(go));
                }
            }
            finally
            {
                foreach (GameObject cable in cables) if (cable != null) Object.DestroyImmediate(cable);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                if (root != null) Object.DestroyImmediate(root);
                CleanBackup();
            }
        }

        private static GameObject DeskBox(string name, Vector3 position, Vector3 size, Transform parent)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = position;
            go.transform.localScale = size;
            go.transform.SetParent(parent, true);
            return go;
        }

        private static Transform DeskPort(string name, GameObject device, Vector3 position)
        {
            Transform port = new GameObject(name).transform;
            port.position = position;
            port.rotation = Quaternion.identity;
            port.SetParent(device.transform, true);
            return port;
        }

        private static List<CablePenetrationCheck.Hit> DeskHits(GameObject cable)
        {
            CableData asset;
            Assert.IsTrue(CableAssetBaker.TryFindAsset(cable, out asset));
            Matrix4x4 m = cable.transform.localToWorldMatrix;
            var world = new Vector3[asset.positions.Length];
            for (int i = 0; i < world.Length; i++) world[i] = m.MultiplyPoint3x4(asset.positions[i]);
            CableSettings s = asset.settings;
            return CablePenetrationCheck.Find(world, s, CableShapeInitializer.EndClearance(s, true), CableShapeInitializer.EndClearance(s, false));
        }

        private static string DescribeDeskHits(GameObject cable)
        {
            CableData asset;
            CableAssetBaker.TryFindAsset(cable, out asset);
            Matrix4x4 m = cable.transform.localToWorldMatrix;
            float lowest = float.MaxValue;
            int at = -1;
            for (int i = 0; i < asset.positions.Length; i++)
            {
                float y = m.MultiplyPoint3x4(asset.positions[i]).y;
                if (y < lowest) { lowest = y; at = i; }
            }
            var names = new List<string>();
            foreach (CablePenetrationCheck.Hit hit in DeskHits(cable)) names.Add(hit.objectName);
            return $"{string.Join(",", names)} lowestY={lowest:0.000} at {at}/{asset.positions.Length} length={asset.settings.cableLength:0.00} steps={asset.settings.maxSteps}";
        }

        [Test]
        public void FindTerminal_FindsThePortInTheSameGroup_AfterTheGroupIsMovedRenamedOrDuplicated()
        {
            GameObject root = null, go = null, holder = null, copy = null, decoyGroup = null;
            try
            {
                CableBackup.RootFolder = BACKUP_FOLDER;
                Transform from, to;
                CableData asset;
                go = BakeLinkedCable("TestRelative", out root, out from, out to, out asset);
                string rootName = root.name;

                // シーンのいちばん上にあるケーブル：今までどおり、階層パスで見つかる
                Assert.AreSame(from, CableAutoRouter.FindTerminal(go.transform, asset.fromPath));
                Assert.AreEqual(CableAutoRouter.RegenerateKind.Unchanged, CableAutoRouter.Plan(go).kind);

                // 機材とケーブルを 1 つの親にまとめる（プレハブにする形）
                go.transform.SetParent(root.transform, true);
                Assert.AreEqual(CableAutoRouter.RegenerateKind.Unchanged, CableAutoRouter.Plan(go).kind);

                // 複製して離れた所に置く：複製のケーブルは、複製の中のつなぐ先につながっている（元のほうではない）
                copy = Object.Instantiate(root);
                copy.transform.position += new Vector3(10f, 0f, 0f);
                GameObject copyCable = copy.GetComponentInChildren<MeshFilter>().gameObject;
                Transform copyFrom = copy.transform.Find("PortA");
                CableAutoRouter.RegeneratePlan copyPlan = CableAutoRouter.Plan(copyCable);
                Assert.AreSame(copyFrom, copyPlan.from, "複製のケーブルが、元の機材のつなぐ先を見ている");
                Assert.AreEqual(CableAutoRouter.RegenerateKind.Unchanged, copyPlan.kind, copyPlan.Describe());
                CollectionAssert.AreEquivalent(new[] { copyCable }, CablePort.CablesUsing(copyFrom));
                CollectionAssert.AreEquivalent(new[] { go }, CablePort.CablesUsing(from));
                Object.DestroyImmediate(copy);
                copy = null;

                // 別の親の下へ移し、名前も変え、場所も動かす：階層パスでは見つからないが、同じまとまりの中で見つかる
                holder = new GameObject("__CableRelativeHolder");
                root.transform.SetParent(holder.transform, true);
                root.name = "Renamed";
                holder.transform.position += new Vector3(3f, 0f, -2f);
                Assert.IsNull(CableAutoRouter.FindByPath(asset.fromPath));
                CableAutoRouter.RegeneratePlan moved = CableAutoRouter.Plan(go);
                Assert.AreSame(from, moved.from);
                Assert.AreSame(to, moved.to);
                Assert.AreEqual(CableAutoRouter.RegenerateKind.Unchanged, moved.kind, moved.Describe());

                // その中で機材（つなぐ先）だけを動かすと、合わせ直せる
                to.position += new Vector3(0.4f, 0f, 0.3f);
                CableAutoRouter.RegeneratePlan plan = CableAutoRouter.Plan(go);
                Assert.AreNotEqual(CableAutoRouter.RegenerateKind.Fail, plan.kind, plan.note);
                Assert.AreNotEqual(CableAutoRouter.RegenerateKind.Unchanged, plan.kind);
                string message;
                string line = CableAutoRouter.Regenerate(go, out message, true);
                Assert.That(line, Does.Not.Contain("失敗"), line);
                Assert.AreEqual(CableAutoRouter.RegenerateKind.Unchanged, CableAutoRouter.Plan(go).kind);

                // つなぐ先の名前を変えても、ケーブルの記録がついて来る
                Assert.AreEqual(1, CablePort.Rename(from, "PortRenamed"));
                Assert.AreSame(from, CableAutoRouter.FindTerminal(go.transform, asset.fromPath));

                // 元の場所へ戻す。ケーブルの親に、たまたま同じ名前の子があっても、端に近いほう（本物）を選ぶ
                root.name = rootName;
                root.transform.SetParent(null, true);
                go.transform.SetParent(null, true);
                decoyGroup = new GameObject("__CableRelativeDecoy");
                var decoy = new GameObject(to.name).transform;
                decoy.SetParent(decoyGroup.transform);
                decoy.position = to.position + new Vector3(0f, 0f, 5f);
                go.transform.SetParent(decoyGroup.transform, true);
                Assert.AreSame(to, CableAutoRouter.Plan(go).to);
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                if (copy != null) Object.DestroyImmediate(copy);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                if (root != null) Object.DestroyImmediate(root);
                if (holder != null) Object.DestroyImmediate(holder);
                if (decoyGroup != null) Object.DestroyImmediate(decoyGroup);
                CleanBackup();
            }
        }

        [Test]
        public void EditWindow_FindsTheLinkedPorts_AfterDevicesAndCablesAreTidiedIntoFolders()
        {
            // ヒエラルキーを片づける（機材を 1 つの親へ、ケーブルをその中の「cables」へ）と、
            // 編集で開いたときに「つなぐ先が見つかりません」と出た（開く処理が、ケーブルを知らないまま探していた）
            GameObject root = null, go = null, holder = null;
            CableGeneratorWindow window = null;
            Object before = Selection.activeObject;
            try
            {
                CableBackup.RootFolder = BACKUP_FOLDER;
                Transform from, to;
                CableData asset;
                go = BakeLinkedCable("TestTidied", out root, out from, out to, out asset);
                holder = new GameObject("__CableTidyHolder");
                var cables = new GameObject("cables");
                cables.transform.SetParent(holder.transform, true);
                root.transform.SetParent(holder.transform, true);
                go.transform.SetParent(cables.transform, true);
                Assert.IsNull(CableAutoRouter.FindByPath(asset.toPath), "場面の前提：階層パスでは見つからない");

                const System.Reflection.BindingFlags FLAGS = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                window = ScriptableObject.CreateInstance<CableGeneratorWindow>();
                System.Reflection.MethodInfo load = typeof(CableGeneratorWindow).GetMethod("LoadSelected", FLAGS);
                Assert.IsNotNull(load);
                load.Invoke(window, new object[] { go });
                Assert.AreSame(from, typeof(CableGeneratorWindow).GetField("startTerminal", FLAGS).GetValue(window));
                Assert.AreSame(to, typeof(CableGeneratorWindow).GetField("endTerminal", FLAGS).GetValue(window));
                Assert.IsFalse((bool)typeof(CableGeneratorWindow).GetField("holdStart", FLAGS).GetValue(window), "動かしていないのに、端が離れている扱いになった");
                Assert.IsFalse((bool)typeof(CableGeneratorWindow).GetField("holdEnd", FLAGS).GetValue(window));
            }
            finally
            {
                if (window != null) Object.DestroyImmediate(window);
                Selection.activeObject = before;
                if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                if (holder != null) Object.DestroyImmediate(holder);
                else if (root != null) Object.DestroyImmediate(root);
                CleanBackup();
            }
        }

        [Test]
        public void Reports_TellTheOutcomeWithoutReadingTheText()
        {
            GameObject root = null, go = null;
            try
            {
                CableBackup.RootFolder = BACKUP_FOLDER;
                Transform from, to;
                CableData asset;
                go = BakeLinkedCable("TestReports", out root, out from, out to, out asset);

                // 動いていない
                CableAutoRouter.Result same = CableAutoRouter.RegenerateReport(go, false);
                Assert.AreEqual(CableAutoRouter.ResultKind.Unchanged, same.kind);
                Assert.IsFalse(same.Changed);
                Assert.AreSame(go, same.cable);

                // 対象外（Bake 済みでない）
                CableAutoRouter.Result skipped = CableAutoRouter.RegenerateReport(root, true);
                Assert.AreEqual(CableAutoRouter.ResultKind.Skipped, skipped.kind);
                Assert.That(skipped.line, Does.Contain("スキップ"));

                // 大きく動いた：確認なしでは止める。まとめての入口は「やめた」
                to.position += Vector3.up * 1.3f;
                CableAutoRouter.Result held = CableAutoRouter.RegenerateReport(go, false);
                Assert.AreEqual(CableAutoRouter.ResultKind.Held, held.kind);
                Assert.IsFalse(held.Changed);
                CableAutoRouter.Report refused = CableAutoRouter.RegenerateAllReport(new List<GameObject> { go }, text => false);
                Assert.IsTrue(refused.cancelled);
                Assert.IsFalse(refused.Ok);
                Assert.AreEqual(0, refused.results.Count);
                Assert.AreEqual(CableAutoRouter.RegenerateAll(new List<GameObject> { go }, text => false), refused.text, "文字列で返す入口と同じ文");

                // 確かめたうえで作り直す
                CableAutoRouter.Report done = CableAutoRouter.RegenerateAllReport(new List<GameObject> { go, root }, text => true);
                Assert.IsFalse(done.cancelled);
                Assert.IsTrue(done.Ok, done.text);
                Assert.AreEqual(2, done.results.Count);
                Assert.AreEqual(CableAutoRouter.ResultKind.Rebuilt, done.results[0].kind);
                Assert.IsTrue(done.results[0].Changed);
                Assert.AreEqual(CableAutoRouter.ResultKind.Skipped, done.results[1].kind);
                Assert.AreEqual(done.results[0].line + System.Environment.NewLine + done.results[1].line + System.Environment.NewLine, done.text);

                // つなぐ先が無くなった：失敗
                string toPath = asset.toPath;
                Object.DestroyImmediate(to.gameObject);
                CableAutoRouter.Report failed = CableAutoRouter.RegenerateAllReport(new List<GameObject> { go }, text => true);
                Assert.IsTrue(failed.AnyFailed, failed.text);
                Assert.IsFalse(failed.Ok);
                Assert.That(failed.text, Does.Contain("失敗"));

                // 記録の書き換え：当たらなければ「変更なし」、当たれば「書き換えた」
                CableAutoRouter.Result none = CableAutoRouter.RewritePathsReport(go, "どこにも無い名前", "x");
                Assert.AreEqual(CableAutoRouter.ResultKind.Unchanged, none.kind);
                Assert.IsFalse(none.Changed);
                CableAutoRouter.Result rewritten = CableAutoRouter.RewritePathsReport(go, toPath, toPath + "_renamed", true);
                Assert.AreEqual(CableAutoRouter.ResultKind.Rewritten, rewritten.kind);
                Assert.IsTrue(rewritten.Changed);
                Assert.AreEqual(toPath + "_renamed", asset.toPath);
                Assert.AreEqual(CableAutoRouter.ResultKind.Skipped, CableAutoRouter.RewritePathsReport(root, "a", "b").kind);

                // 接続：指定が無いものは失敗
                CableAutoRouter.Report connect = CableAutoRouter.ConnectAllReport(new CableConnection[] { null }, TEMP_FOLDER, null, false);
                Assert.IsTrue(connect.AnyFailed);
                Assert.AreEqual(CableAutoRouter.ConnectAll(new CableConnection[] { null }, TEMP_FOLDER, null, false), connect.text);
                Assert.IsTrue(CableAutoRouter.ConnectAllReport(null, TEMP_FOLDER, null, false).AnyFailed);
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                if (root != null) Object.DestroyImmediate(root);
                CleanBackup();
            }
        }

        [Test]
        public void PresetMenu_GivesTheLabelWithoutTheCategory()
        {
            int[] typeOfItem;
            string[] labels;
            string[] names = CablePresets.BuildTypeMenu(out typeOfItem, out labels);
            Assert.AreEqual(names.Length, labels.Length);
            Assert.AreEqual("カスタム", labels[0]);
            for (int i = 0; i < names.Length; i++)
            {
                Assert.AreEqual(names[i].Substring(names[i].LastIndexOf('/') + 1), labels[i], "これまで「/」で切って出していた名前と同じ");
            }
        }

        [Test]
        public void ConnectorShortName_DropsTheNoteInBrackets()
        {
            foreach (CableConnectorType type in System.Enum.GetValues(typeof(CableConnectorType)))
            {
                string full = CableConnectorBuilder.DisplayName(type, null);
                int paren = full.IndexOf('（');
                Assert.AreEqual(paren > 0 ? full.Substring(0, paren) : full, CableConnectorBuilder.ShortName(type, null), type.ToString());
            }
            Assert.AreEqual("電源プラグ 平行 2P", CableConnectorBuilder.ShortName(CableConnectorType.AcPlug2P, null));
        }

        [Test]
        public void Regenerate_LargeMove_NeedsConfirm_AndBackupRestoresFile()
        {
            GameObject root = null, go = null;
            try
            {
                CableBackup.RootFolder = BACKUP_FOLDER;
                Transform from, to;
                CableData asset;
                go = BakeLinkedCable("TestLargeMove", out root, out from, out to, out asset);
                string path = AssetDatabase.GetAssetPath(asset);
                byte[] before = ReadAssetFile(asset);

                // 端子だけが 1.3 m 上にある（保存した端とずれている）
                to.position += Vector3.up * 1.3f;
                CableAutoRouter.RegeneratePlan plan = CableAutoRouter.Plan(go);
                Assert.AreEqual(CableAutoRouter.RegenerateKind.Rebuild, plan.kind);
                Assert.IsTrue(plan.NeedsConfirm);
                Assert.That(plan.end.distance, Is.EqualTo(1.3f).Within(1e-3f));
                Assert.That(plan.Describe(), Does.Contain("終点が 130 cm 動きます"), plan.Describe());

                // 確認なしでは上書きしない（1 本ずつの入口も、まとめての入口も）
                string message;
                string line = CableAutoRouter.Regenerate(go, out message);
                Assert.That(line, Does.Contain("止めた"), line);
                CollectionAssert.AreEqual(before, ReadAssetFile(asset));
                string all = CableAutoRouter.RegenerateAll(new List<GameObject> { go }, null);
                Assert.That(all, Does.Contain("やめました"), all);
                string refused = CableAutoRouter.RegenerateAll(new List<GameObject> { go }, text => false);
                Assert.That(refused, Does.Contain("やめました"), refused);
                CollectionAssert.AreEqual(before, ReadAssetFile(asset));
                Assert.IsFalse(CableBackup.HasBackup);

                // 確かめたうえでなら上書きする。保存後は、端と端子が一致している
                string asked = null;
                string done = CableAutoRouter.RegenerateAll(new List<GameObject> { go }, text => { asked = text; return true; });
                Assert.That(asked, Does.Contain("130 cm"), asked);
                Assert.That(done, Does.Contain("作り直した"), done);
                CollectionAssert.AreNotEqual(before, ReadAssetFile(asset));
                Assert.AreEqual(CableAutoRouter.RegenerateKind.Unchanged, CableAutoRouter.Plan(go).kind);

                // 控えから戻すと、ファイルは元と完全に一致する
                Assert.IsTrue(CableBackup.HasBackup);
                string restored = CableBackup.RestoreLast();
                Assert.That(restored, Does.Contain("戻した"), restored);
                CollectionAssert.AreEqual(before, System.IO.File.ReadAllBytes(path));
                Assert.IsFalse(CableBackup.HasBackup);
                // 読み直したあとも、シーンのオブジェクトからアセットを引ける（メッシュの参照が生きている）
                CableData again;
                Assert.IsTrue(CableAssetBaker.TryFindAsset(go, out again));
                Assert.AreEqual(CableAutoRouter.RegenerateKind.Rebuild, CableAutoRouter.Plan(go).kind);
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                if (root != null) Object.DestroyImmediate(root);
                CleanBackup();
            }
        }

        [Test]
        public void Regenerate_SmallMove_NudgesEnd_AndKeepsShape()
        {
            GameObject root = null, go = null;
            CableData before = null, after = null;
            try
            {
                CableBackup.RootFolder = BACKUP_FOLDER;
                Transform from, to;
                CableData asset;
                go = BakeLinkedCable("TestNudge", out root, out from, out to, out asset);
                before = ScriptableObject.CreateInstance<CableData>();
                CableAssetBaker.LoadToWorking(asset, go, before);

                // 3 cm のずれは、形を残して端だけ寄せる
                to.position += new Vector3(0f, 0f, 0.03f);
                CableAutoRouter.RegeneratePlan plan = CableAutoRouter.Plan(go);
                Assert.AreEqual(CableAutoRouter.RegenerateKind.Nudge, plan.kind);
                Assert.IsTrue(plan.NeedsConfirm, "1 cm 以上動くので確認は出す");
                string message;
                string line = CableAutoRouter.Regenerate(go, out message, true);
                Assert.That(line, Does.Contain("端だけ寄せた"), line);

                after = ScriptableObject.CreateInstance<CableData>();
                CableAssetBaker.LoadToWorking(asset, go, after);
                int n = before.positions.Length;
                Assert.AreEqual(n, after.positions.Length);
                Assert.That(Vector3.Distance(after.positions[n - 1], to.position), Is.LessThan(1e-3f));
                Assert.That(Vector3.Distance(after.controlPoints[after.controlPoints.Count - 1].position, to.position), Is.LessThan(1e-4f));
                // 始点の側と真ん中は動かない
                Assert.That(Vector3.Distance(after.positions[0], before.positions[0]), Is.LessThan(1e-4f));
                Assert.That(Vector3.Distance(after.positions[n / 2], before.positions[n / 2]), Is.LessThan(1e-4f));
                Assert.AreEqual(CableAutoRouter.RegenerateKind.Unchanged, CableAutoRouter.Plan(go).kind);
            }
            finally
            {
                if (before != null) Object.DestroyImmediate(before);
                if (after != null) Object.DestroyImmediate(after);
                if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                if (root != null) Object.DestroyImmediate(root);
                CleanBackup();
            }
        }

        [Test]
        public void MoveTerminalToEnd_MakesTerminalMatchCable()
        {
            GameObject root = null, go = null;
            CableData world = null;
            try
            {
                Transform from, to;
                CableData asset;
                go = BakeLinkedCable("TestMoveTerminal", out root, out from, out to, out asset);
                byte[] before = ReadAssetFile(asset);
                Vector3 savedEnd = to.position;
                to.position += Vector3.up * 1.3f;
                to.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);

                world = ScriptableObject.CreateInstance<CableData>();
                CableAssetBaker.LoadToWorking(asset, go, world);
                Assert.IsFalse(CableAutoRouter.MeasureEnd(world, false, to).Matches);
                CableAutoRouter.MoveTerminalToEnd(world, false, to);
                // つなぐ先がケーブルの端へ戻り、ケーブルのファイルは変わらない
                Assert.That(Vector3.Distance(to.position, savedEnd), Is.LessThan(1e-4f));
                Assert.IsTrue(CableAutoRouter.MeasureEnd(world, false, to).Matches);
                Assert.AreEqual(CableAutoRouter.RegenerateKind.Unchanged, CableAutoRouter.Plan(go).kind);
                CollectionAssert.AreEqual(before, ReadAssetFile(asset));
            }
            finally
            {
                if (world != null) Object.DestroyImmediate(world);
                if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                if (root != null) Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ApplyTerminal_ShortCableWithDirectionOff_FollowsTerminalRotation()
        {
            // 古いケーブルの再現：向き指定が OFF で、全長も向きを使うには足りない。このままだと、つなぐ先を回しても形が変わらない
            CableData data = CreateData(new Vector3(40, 0, 40), new Vector3(40.36f, 0, 40), 0.40f, 5);
            data.settings.startConnector = CableConnectorType.UsbA;
            var port = new GameObject("TestPort");
            try
            {
                port.transform.position = data.controlPoints[0].position;
                port.transform.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);
                Assert.IsFalse(data.controlPoints[0].useDirection);
                CableAutoRouter.ApplyTerminal(data, true, port.transform);
                Assert.IsTrue(data.controlPoints[0].useDirection, "つなぐ先に従う端は、向き指定が ON になる");
                Assert.That(CableShapeInitializer.DirectionShortage(data.settings, data.controlPoints), Is.GreaterThan(0f));

                float before;
                Assert.IsTrue(CableAutoRouter.EnsureLengthForTerminals(data, out before));
                Assert.AreEqual(0.40f, before, 1e-5f);
                Assert.AreEqual(0f, CableShapeInitializer.DirectionShortage(data.settings, data.controlPoints));
                // 足りていれば、もう延ばさない
                Assert.IsFalse(CableAutoRouter.EnsureLengthForTerminals(data, out before));

                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                Vector3 tangent = (data.positions[1] - data.positions[0]).normalized;
                Assert.That(Vector3.Angle(tangent, port.transform.forward), Is.LessThan(1f));

                // つなぐ先を回すと、ケーブルの出ていく向きが付いてくる
                port.transform.rotation = Quaternion.LookRotation(new Vector3(1f, 0f, 1f), Vector3.up);
                Assert.IsFalse(CableAutoRouter.MeasureEnd(data, true, port.transform).Matches);
                Assert.IsTrue(CableAutoRouter.ApplyTerminal(data, true, port.transform));
                CableAutoRouter.EnsureLengthForTerminals(data, out before);
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                tangent = (data.positions[1] - data.positions[0]).normalized;
                Assert.That(Vector3.Angle(tangent, port.transform.forward), Is.LessThan(1f));
            }
            finally
            {
                Object.DestroyImmediate(port);
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Presets_CableNamedTypes_HaveConnectorsAtBothEnds()
        {
            // 「〜ケーブル」という種類なら、両端に端子が付く（コード・幹線など、片側だけの種類は名前で分かる）
            foreach (CablePresets.Preset type in CablePresets.TYPES)
            {
                if (!type.name.Contains("ケーブル")) continue;
                var s = new CableSettings();
                type.Apply(s);
                Assert.AreNotEqual(CableConnectorType.None, s.startConnector, type.name);
                Assert.AreNotEqual(CableConnectorType.None, s.endConnector, type.name);
            }
        }

        [Test]
        public void Regenerate_ScriptCable_KeepsSavedSettings_NotThePreset()
        {
            GameObject root = null, go = null;
            try
            {
                CableBackup.RootFolder = BACKUP_FOLDER;
                root = new GameObject("__CableRegenerateTestRoot");
                Transform from = new GameObject("PortA").transform;
                Transform to = new GameObject("PortB").transform;
                from.SetParent(root.transform);
                to.SetParent(root.transform);
                from.position = new Vector3(40f, 0.3f, 40f);
                from.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
                to.position = new Vector3(41.5f, 0.3f, 40f);
                to.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
                var c = new CableConnection
                {
                    name = "TestScriptKeep",
                    fromPath = CableAutoRouter.GetPath(from),
                    toPath = CableAutoRouter.GetPath(to),
                    preset = "RCA ケーブル",
                    color = "Red",
                };
                string message;
                go = CableAutoRouter.Connect(c, TEMP_FOLDER, null, out message);
                Assert.IsNotNull(go, message);
                CableData asset;
                Assert.IsTrue(CableAssetBaker.TryFindAsset(go, out asset));
                Assert.AreEqual(CableConnectorType.Rca, asset.settings.endConnector);

                // 作ったあとでプリセットの中身が変わったときと同じ状態：保存した設定がプリセットと違う
                asset.settings.diameter = 0.0042f;
                asset.settings.endConnector = CableConnectorType.None;
                EditorUtility.SetDirty(asset);

                // 形を作り直すほど動かしても、太さ・端子・色は保存したまま。プリセットを当て直さない
                to.position += Vector3.up * 1.3f;
                string line = CableAutoRouter.Regenerate(go, out message, true);
                Assert.That(line, Does.Contain("作り直した"), line);
                Assert.IsTrue(CableAssetBaker.TryFindAsset(go, out asset));
                Assert.AreEqual(0.0042f, asset.settings.diameter, 1e-6f);
                Assert.AreEqual(CableConnectorType.Rca, asset.settings.startConnector);
                Assert.AreEqual(CableConnectorType.None, asset.settings.endConnector);
                Assert.AreEqual(CableColor.Red, asset.settings.color);
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                if (root != null) Object.DestroyImmediate(root);
                CleanBackup();
            }
        }

        [Test]
        public void Regenerate_SkipsCableWithoutRecord()
        {
            CableData data = CreateData(new Vector3(30, 0, 30), new Vector3(31, 0, 30), 2f, 5);
            GameObject go = null;
            try
            {
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                CableData asset;
                go = CableAssetBaker.BakeNew(data, TEMP_FOLDER, "TestPlain", out asset);
                Assert.IsFalse(CableAutoRouter.CanRegenerate(asset));
                Assert.That(CableAutoRouter.Regenerate(go, out message), Does.Contain("スキップ"));
                Assert.AreEqual(0, CableAutoRouter.CollectRegenerable(new[] { go }).Count);
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                Object.DestroyImmediate(data);
            }
        }

        // ---------- 同梱の小物 ----------

        [Test]
        public void Props_Prefabs_HaveMeshMaterialsAndNamedPorts()
        {
            var expectedPorts = new Dictionary<string, int> { { "PowerStrip", 7 }, { "HomePowerStrip", 7 }, { "CableReel", 5 } };
            foreach (CableProps.Entry entry in CableProps.ENTRIES)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CableProps.PrefabPath(entry));
                Assert.IsNotNull(prefab, CableProps.PrefabPath(entry));
                // 残るのは Transform・MeshFilter・MeshRenderer だけ
                foreach (Component component in prefab.GetComponentsInChildren<Component>(true))
                {
                    Assert.IsNotNull(component, entry.prefab + " に Missing のコンポーネントがある");
                    Assert.IsTrue(component is Transform || component is MeshFilter || component is MeshRenderer, entry.prefab + ": " + component.GetType().Name);
                }
                var filter = prefab.GetComponentInChildren<MeshFilter>(true);
                Assert.IsNotNull(filter);
                Assert.IsNotNull(filter.sharedMesh, entry.prefab + " のメッシュが無い");
                foreach (Material material in prefab.GetComponentInChildren<MeshRenderer>(true).sharedMaterials)
                {
                    Assert.IsNotNull(material, entry.prefab + " のマテリアルが無い");
                    Assert.AreEqual("Standard", material.shader.name);
                    Assert.IsTrue(CableMaterialLibrary.IsToolMaterial(material), material.name);
                    Assert.Contains(material.name, CableMaterialLibrary.PROP_MATERIAL_NAMES);
                }
                // つなぐ先の目印は Transform だけで、名前が重ならない
                var names = new HashSet<string>();
                foreach (Transform child in prefab.transform)
                {
                    if (!child.name.StartsWith("Port_")) continue;
                    Assert.AreEqual(1, child.GetComponents<Component>().Length, child.name);
                    Assert.IsTrue(names.Add(child.name), entry.prefab + " の目印の名前が重なっている: " + child.name);
                }
                Assert.AreEqual(expectedPorts[entry.prefab], names.Count, entry.prefab + " の目印の数");
                Assert.IsTrue(names.Contains("Port_Cord"));
                Assert.IsTrue(names.Contains("Port_Outlet1"));
            }
        }

        [Test]
        public void Props_Place_UsesSelectedKind_AndUniqueNames()
        {
            var placed = new List<GameObject>();
            try
            {
                foreach (CableMaterialKind kind in new[] { CableMaterialKind.Standard, CableMaterialKind.LightVolumes, CableMaterialKind.Mochie })
                {
                    if (!CableMaterialLibrary.IsAvailable(kind)) continue;
                    GameObject go = CableProps.Place(CableProps.ENTRIES[0], new Vector3(40f, 0f, 40f), kind);
                    Assert.IsNotNull(go);
                    placed.Add(go);
                    Assert.That(Vector3.Distance(new Vector3(40f, 0f, 40f), go.transform.position), Is.LessThan(1e-5f));
                    foreach (Material material in go.GetComponentInChildren<MeshRenderer>().sharedMaterials)
                    {
                        string shaderName = kind == CableMaterialKind.Mochie ? CableMaterialLibrary.MOCHIE_SHADER
                            : kind == CableMaterialKind.LightVolumes ? CableMaterialLibrary.LIGHT_VOLUMES_SHADER : "Standard";
                        Assert.AreEqual(shaderName, material.shader.name);
                        Assert.IsTrue(CableMaterialLibrary.IsToolMaterial(material));
                    }
                }
                GameObject second = CableProps.Place(CableProps.ENTRIES[0], Vector3.zero, CableMaterialKind.Standard);
                placed.Add(second);
                // ケーブルはつなぐ先をパスで覚えるので、2 つ置いても別のパスになる
                var paths = new HashSet<string>();
                foreach (GameObject go in placed)
                {
                    Transform port = go.transform.Find("Port_Outlet1");
                    Assert.IsNotNull(port);
                    string path = CableAutoRouter.GetPath(port);
                    Assert.IsTrue(paths.Add(path), path);
                    Assert.That(path, Does.Not.Contain("["));
                    Assert.AreSame(port, CableAutoRouter.FindByPath(path));
                }
            }
            finally
            {
                foreach (GameObject go in placed) Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Props_Outlet_WorksAsTerminal()
        {
            CableData data = CreateData(new Vector3(0, 0, 0), new Vector3(1, 0, 0), 3f, 3);
            GameObject strip = CableProps.Place(CableProps.ENTRIES[0], new Vector3(41f, 0.5f, 41f), CableMaterialKind.Standard);
            try
            {
                Transform port = strip.transform.Find("Port_Outlet1");
                Assert.IsTrue(CableAutoRouter.ApplyTerminal(data, true, port));
                Assert.That(Vector3.Distance(port.position, data.controlPoints[0].position), Is.LessThan(1e-6f));
                // 差し込み口は上を向いている。ケーブルは真上へ出る
                Assert.That(Vector3.Angle(Vector3.up, data.controlPoints[0].direction), Is.LessThan(0.5f));
                // 天面より上、ケースの上の端より下（穴の位置）
                Assert.That(port.localPosition.y, Is.InRange(0.03f, 0.05f));
                // タップを動かすと、目印も付いてくる
                strip.transform.position += new Vector3(0.5f, 0f, 0f);
                Assert.IsTrue(CableAutoRouter.ApplyTerminal(data, true, port));
                Assert.That(Vector3.Distance(port.position, data.controlPoints[0].position), Is.LessThan(1e-6f));
            }
            finally
            {
                Object.DestroyImmediate(strip);
                Object.DestroyImmediate(data);
            }
        }

        // 置いた小物にはケーブル用の Collider が付く。差し込み口に挿したケーブルが、それで押し出されて崩れないこと、
        // 小物をまたいだケーブルが小物の上に乗ること
        [Test]
        public void Props_PlacedStrip_PluggedCableSettlesWithoutPenetration_AndRestsOnTheStrip()
        {
            GameObject strip = CableProps.Place(CableProps.ENTRIES[0], new Vector3(43f, 0f, 43f), CableMaterialKind.Standard);
            CableData plugged = CreateData(new Vector3(43f, 0f, 43f), new Vector3(43.9f, 0f, 43.5f), 1.4f, 5);
            CableData across = CreateData(new Vector3(43f, 0f, 42.6f), new Vector3(43f, 0f, 43.4f), 1.0f, 6);
            try
            {
                Physics.SyncTransforms();
                foreach (CableData data in new[] { plugged, across }) data.settings.environmentCollision = true;
                Transform port = strip.transform.Find("Port_Outlet1");
                Assert.IsTrue(CableAutoRouter.ApplyTerminal(plugged, true, port));
                string message;
                Assert.IsTrue(CablePipeline.Generate(plugged, out message), message);
                CablePipeline.SimulateBlocking(plugged);
                Assert.That(Vector3.Distance(port.position, plugged.positions[0]), Is.LessThan(0.002f), "挿した端は、差し込み口から動かない");
                List<CablePenetrationCheck.Hit> hits = CablePenetrationCheck.Find(plugged.positions, plugged.settings,
                    CableShapeInitializer.EndClearance(plugged.settings, true), CableShapeInitializer.EndClearance(plugged.settings, false));
                Assert.AreEqual(0, hits.Count, "挿したケーブルは、小物を突き抜けない");
                foreach (Vector3 position in plugged.positions) Assert.Greater(position.y, -0.01f, "床（仮の床）を抜けない");

                // 小物をまたぐケーブル：まん中は小物の上（ケースの高さは 3 cm ほど）に乗る
                Assert.IsTrue(CablePipeline.Generate(across, out message), message);
                CablePipeline.SimulateBlocking(across);
                float highest = 0f;
                foreach (Vector3 position in across.positions) highest = Mathf.Max(highest, position.y);
                Assert.Greater(highest, 0.02f, "小物の上に乗る（すり抜けて床に寝ない）");
                Assert.AreEqual(0, CablePenetrationCheck.Find(across.positions, across.settings, 0.02f, 0.02f).Count);
            }
            finally
            {
                Object.DestroyImmediate(strip);
                Object.DestroyImmediate(plugged);
                Object.DestroyImmediate(across);
            }
        }

        [Test]
        public void Props_Switch_ReplacesToolMaterials_AndLeavesCustomAlone()
        {
            GameObject reel = CableProps.Place(CableProps.ENTRIES[CableProps.ENTRIES.Length - 1], new Vector3(42f, 0f, 42f), CableMaterialKind.Standard);
            var custom = new Material(Shader.Find("Standard"));
            var other = new GameObject("CustomProp", typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                other.GetComponent<MeshRenderer>().sharedMaterials = new[] { custom };
                List<GameObject> found = CableProps.FindInScene();
                Assert.Contains(reel, found);
                Assert.IsFalse(found.Contains(other));
                var renderer = reel.GetComponentInChildren<MeshRenderer>();
                Material[] before = renderer.sharedMaterials;
                Assert.AreEqual(0, CableMaterialLibrary.CountSwitchable(new[] { reel }, CableMaterialKind.Standard));
                foreach (CableMaterialKind kind in new[] { CableMaterialKind.LightVolumes, CableMaterialKind.Mochie })
                {
                    if (!CableMaterialLibrary.IsAvailable(kind)) continue;
                    Assert.AreEqual(1, CableMaterialLibrary.CountSwitchable(new[] { reel }, kind));
                    CableMaterialLibrary.SwitchCables(new[] { reel, other }, kind);
                    for (int i = 0; i < before.Length; i++)
                    {
                        Assert.AreSame(CableMaterialLibrary.GetProp(before[i].name, kind), renderer.sharedMaterials[i]);
                    }
                    Assert.AreSame(custom, other.GetComponent<MeshRenderer>().sharedMaterial);
                    CableMaterialLibrary.SwitchCables(new[] { reel }, CableMaterialKind.Standard);
                    CollectionAssert.AreEqual(before, renderer.sharedMaterials);
                }
            }
            finally
            {
                Object.DestroyImmediate(reel);
                Object.DestroyImmediate(other);
                Object.DestroyImmediate(custom);
            }
        }

        [Test]
        public void Props_EmissiveMaterial_KeepsEmissionInVariants()
        {
            Material standard = CableMaterialLibrary.GetProp("PowerStrip_Accent", CableMaterialKind.Standard);
            Assert.IsNotNull(standard);
            Assert.IsTrue(standard.IsKeywordEnabled("_EMISSION"));
            Assert.IsNull(CableMaterialLibrary.GetProp("NoSuchMaterial", CableMaterialKind.Standard));
            foreach (CableMaterialKind kind in new[] { CableMaterialKind.LightVolumes, CableMaterialKind.Mochie })
            {
                if (!CableMaterialLibrary.IsAvailable(kind)) continue;
                Material variant = CableMaterialLibrary.GetProp("PowerStrip_Accent", kind);
                Assert.AreNotSame(standard, variant);
                Assert.AreSame(standard.GetTexture("_EmissionMap"), variant.GetTexture("_EmissionMap"));
                Assert.That(variant.GetColor("_EmissionColor").maxColorComponent, Is.GreaterThan(0f));
            }
        }

        // ---------- 棒への巻きつけ ----------

        /// <summary>点から、棒の軸（a〜b を通る直線）までの距離</summary>
        private static float AxisDistance(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 axis = (b - a).normalized;
            return Vector3.ProjectOnPlane(p - a, axis).magnitude;
        }

        /// <summary>床から立つ棒に巻きつけて、棒の上で終わるケーブル</summary>
        private static CableData CreateWrapData(float jitter, out CableControlPoint wrap)
        {
            CableData data = CreateData(new Vector3(60f, 0f, 60f), new Vector3(60.6f, 1.6f, 60f), 3f, 5);
            data.controlPoints[1].position = new Vector3(60.6f, 1.6f, 60f);
            wrap = CableWrap.Create(new Vector3(60.5f, 0.3f, 60f), new Vector3(60.5f, 1.5f, 60f), 0.015f, data.controlPoints[0].position);
            wrap.wrapTurns = 6f;
            wrap.wrapJitter = jitter;
            data.controlPoints.Insert(1, wrap);
            data.autoLength = true;
            data.lengthSlack = 0.2f;
            data.ApplyAutoLength();
            return data;
        }

        [Test]
        public void AutoLength_DoesNotAddSlackToTheWrappedPart()
        {
            CableControlPoint wrap;
            CableData data = CreateWrapData(0f, out wrap);
            try
            {
                float route = CableShapeInitializer.RouteLength(data.controlPoints, data.settings);
                float wrapped = CableShapeInitializer.WrappedLength(data.controlPoints, data.settings);
                // 螺旋は経路の大半を占める（6 巻き）
                Assert.That(wrapped, Is.GreaterThan(0.5f));
                Assert.That(wrapped, Is.LessThan(route));
                // たるみは、螺旋を除いた長さにだけ掛かる
                float expected = (route - wrapped) * 1.5f + wrapped;
                Assert.AreEqual(Mathf.Max(expected, CableShapeInitializer.MinimumLength(data.settings, data.controlPoints)),
                    CableShapeInitializer.AutoLength(data.settings, data.controlPoints, 0.5f), 1e-4f);
                // 巻きつけの無いケーブルでは、今までと同じ
                CableData plain = CreateData(new Vector3(0, 0, 0), new Vector3(2, 0, 0), 3f, 3);
                Assert.AreEqual(0f, CableShapeInitializer.WrappedLength(plain.controlPoints, plain.settings), 1e-6f);
                Object.DestroyImmediate(plain);
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Wrap_Path_FollowsRodSurface()
        {
            var cp = CableWrap.Create(new Vector3(1f, 0.2f, 2f), new Vector3(1f, 1.2f, 2f), 0.02f, new Vector3(0f, 0f, 2f));
            cp.wrapTurns = 4f;
            cp.wrapJitter = 0f;
            const float cableRadius = 0.004f;
            List<Vector3> path = CableWrap.BuildPath(cp, cableRadius, 1);

            // 棒の表面からケーブルの半径ぶん外を通り、軸方向には進み続ける
            float turned = 0f;
            for (int i = 0; i < path.Count; i++)
            {
                Assert.AreEqual(0.024f, AxisDistance(path[i], cp.position, cp.wrapEnd), 1e-5f);
                if (i == 0) continue;
                Assert.That(path[i].y, Is.GreaterThanOrEqualTo(path[i - 1].y));
                Vector3 a = Vector3.ProjectOnPlane(path[i - 1] - cp.position, Vector3.up);
                Vector3 b = Vector3.ProjectOnPlane(path[i] - cp.position, Vector3.up);
                turned += Vector3.SignedAngle(a, b, Vector3.up);
            }
            Assert.AreEqual(4f * 360f, turned, 0.5f);
            Assert.AreEqual(0.2f, path[0].y, 1e-5f);
            Assert.AreEqual(1.2f, path[path.Count - 1].y, 1e-5f);
            // 巻き始めは、ケーブルが来る側（-X）を向く
            Assert.That(Vector3.Angle(Vector3.left, path[0] - cp.position), Is.LessThan(0.1f));
            // 長さは螺旋の式どおり
            float expected = Mathf.Sqrt(1f + Mathf.Pow(2f * Mathf.PI * 0.024f * 4f, 2f));
            Assert.AreEqual(expected, CableMath.PolylineLength(path), expected * 0.005f);

            // 逆回り
            cp.wrapTurns = -4f;
            path = CableWrap.BuildPath(cp, cableRadius, 1);
            Vector3 first = Vector3.ProjectOnPlane(path[0] - cp.position, Vector3.up);
            Vector3 second = Vector3.ProjectOnPlane(path[1] - cp.position, Vector3.up);
            Assert.That(Vector3.SignedAngle(first, second, Vector3.up), Is.LessThan(0f));
        }

        [Test]
        public void Wrap_Jitter_StaysOutsideRod_AndIsRepeatable()
        {
            var cp = CableWrap.Create(new Vector3(0f, 0f, 0f), new Vector3(0.3f, 1f, 0.1f), 0.02f, new Vector3(-1f, 0f, 0f));
            cp.wrapTurns = 5.5f;
            cp.wrapJitter = 1f;
            const float cableRadius = 0.004f;
            List<Vector3> a = CableWrap.BuildPath(cp, cableRadius, 7);
            List<Vector3> b = CableWrap.BuildPath(cp, cableRadius, 7);
            List<Vector3> c = CableWrap.BuildPath(cp, cableRadius, 8);
            Vector3 axis = (cp.wrapEnd - cp.position).normalized;
            float lastAlong = -1f;
            bool differs = false;
            float lifted = 0f;
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i], b[i]);
                if ((a[i] - c[i]).sqrMagnitude > 1e-8f) differs = true;
                float d = AxisDistance(a[i], cp.position, cp.wrapEnd);
                Assert.That(d, Is.GreaterThanOrEqualTo(0.024f - 1e-5f), "棒にめり込んでいる");
                Assert.That(d, Is.LessThanOrEqualTo(0.024f + cableRadius * 2f));
                lifted = Mathf.Max(lifted, d - 0.024f);
                float along = Vector3.Dot(a[i] - cp.position, axis);
                Assert.That(along, Is.GreaterThanOrEqualTo(lastAlong - 1e-5f), "軸方向に戻っている");
                lastAlong = along;
            }
            Assert.IsTrue(differs, "seed を変えても形が変わらない");
            Assert.That(lifted, Is.GreaterThan(0.0005f), "ばらつきを付けても浮いていない");
        }

        [Test]
        public void Wrap_Generate_PinsHelix_AndSimulationKeepsIt()
        {
            CableControlPoint wrap;
            CableData data = CreateWrapData(0f, out wrap);
            try
            {
                data.settings.maxSteps = 200;
                float r = wrap.wrapRadius + data.settings.Radius;
                float helix = CableMath.PolylineLength(CableWrap.BuildPath(wrap, data.settings.Radius, 0));
                Assert.That(CableShapeInitializer.RequiredLength(data.controlPoints, data.settings), Is.GreaterThan(helix));
                Assert.That(data.settings.cableLength, Is.GreaterThan(helix * 1.1f));

                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                Assert.IsTrue(string.IsNullOrEmpty(message), message);

                // 固定された粒子のうち、両端以外が巻きつけ。棒の表面にあり、巻き始めから巻き終わりまで続いている
                var indices = new List<int>();
                for (int i = 1; i < data.positions.Length - 1; i++) if (data.anchorPinned[i]) indices.Add(i);
                Assert.That(indices.Count, Is.GreaterThan(6 * 6), "巻きつけの粒子が少なすぎる");
                Assert.AreEqual(indices.Count - 1, indices[indices.Count - 1] - indices[0], "巻きつけが途切れている");
                foreach (int i in indices)
                {
                    Assert.AreEqual(r, AxisDistance(data.positions[i], wrap.position, wrap.wrapEnd), 1e-4f);
                }
                Assert.AreEqual(0.3f, data.positions[indices[0]].y, 1e-4f);
                Assert.AreEqual(1.5f, data.positions[indices[indices.Count - 1]].y, 1e-4f);

                // なじませても、巻きつけは動かない
                var before = (Vector3[])data.positions.Clone();
                CablePipeline.SimulateBlocking(data);
                foreach (int i in indices) Assert.AreEqual(before[i], data.positions[i]);
                Assert.That(Vector3.Distance(before[indices[0] - 3], data.positions[indices[0] - 3]), Is.GreaterThan(1e-4f), "巻きの手前まで動いていない");

                CableMeshStats stats;
                Mesh mesh = CablePipeline.BuildMesh(data, null, false, out stats);
                Assert.That(stats.vertexCount, Is.GreaterThan(0));
                Object.DestroyImmediate(mesh);
            }
            finally
            {
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Wrap_SurvivesBake_Move_AndReload()
        {
            CableControlPoint wrap;
            CableData data = CreateWrapData(0.5f, out wrap);
            GameObject go = null;
            CableData loaded = null;
            try
            {
                data.settings.maxSteps = 30;
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                CableData asset;
                go = CableAssetBaker.BakeNew(data, TEMP_FOLDER, "TestWrap", out asset);
                Assert.IsNotNull(go);

                // 保存したケーブルを動かして回し、大きさも変える。読み込むと、巻きつけも一緒に付いてくる
                go.transform.position += new Vector3(1f, 0.5f, -2f);
                go.transform.rotation = Quaternion.Euler(0f, 90f, 20f);
                go.transform.localScale = Vector3.one * 2f;
                loaded = ScriptableObject.CreateInstance<CableData>();
                CableAssetBaker.LoadToWorking(asset, go, loaded);
                CableControlPoint cp = loaded.controlPoints[1];
                Assert.IsTrue(cp.wrap);
                Assert.AreEqual(6f, cp.wrapTurns);
                Assert.AreEqual(0.5f, cp.wrapJitter);
                Assert.AreEqual(wrap.wrapRadius * 2f, cp.wrapRadius, 1e-5f);
                Assert.AreEqual(1.2f * 2f, Vector3.Distance(cp.position, cp.wrapEnd), 1e-4f);

                // 保存した形の巻きつけの粒子は、読み込んだ螺旋の上にある（太さは変わらないので、棒との間が直径の半分だけ空く）
                Matrix4x4 m = go.transform.localToWorldMatrix;
                Vector3 origin = data.controlPoints[0].position;
                float expected = (wrap.wrapRadius + data.settings.Radius) * 2f;
                int count = 0;
                for (int i = 1; i < data.positions.Length - 1; i++)
                {
                    if (!data.anchorPinned[i]) continue;
                    Assert.That(Vector3.Distance(loaded.positions[i], m.MultiplyPoint3x4(data.positions[i] - origin)), Is.LessThan(1e-4f));
                    float d = AxisDistance(loaded.positions[i], cp.position, cp.wrapEnd);
                    Assert.That(d, Is.InRange(expected - 1e-4f, expected + data.settings.diameter * 2f * 2f));
                    count++;
                }
                Assert.That(count, Is.GreaterThan(20));

                // 読み込んだデータから作り直しても、巻きつけが残る（2 倍に広げたので、長さは決め直す）
                Assert.IsTrue(loaded.ApplyAutoLength());
                Assert.IsTrue(CablePipeline.Generate(loaded, out message), message);
                int pinnedCount = 0;
                for (int i = 1; i < loaded.positions.Length - 1; i++) if (loaded.anchorPinned[i]) pinnedCount++;
                Assert.That(pinnedCount, Is.GreaterThan(20));
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                if (loaded != null) Object.DestroyImmediate(loaded);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Wrap_Regenerate_KeepsWrap()
        {
            GameObject root = new GameObject("__CableWrapTestRoot");
            Transform from = new GameObject("PortA").transform;
            Transform to = new GameObject("PortB").transform;
            from.SetParent(root.transform);
            to.SetParent(root.transform);
            from.position = new Vector3(60f, 0.3f, 60f);
            from.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            to.position = new Vector3(60.7f, 1.6f, 60f);
            to.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);

            CableControlPoint wrap;
            CableData data = CreateWrapData(0f, out wrap);
            GameObject go = null;
            CableData loaded = null;
            try
            {
                data.settings.maxSteps = 30;
                data.fromPath = CableAutoRouter.GetPath(from);
                data.toPath = CableAutoRouter.GetPath(to);
                CableAutoRouter.ApplyTerminal(data, true, from);
                CableAutoRouter.ApplyTerminal(data, false, to);
                data.ApplyAutoLength();
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                CableData asset;
                go = CableAssetBaker.BakeNew(data, TEMP_FOLDER, "TestWrapLinked", out asset);
                Assert.IsNotNull(go);

                // 始点の機材を動かして合わせ直す。巻きつけは元の棒に残る
                from.position = new Vector3(59.2f, 0.3f, 60.4f);
                CableBackup.RootFolder = BACKUP_FOLDER;
                string line = CableAutoRouter.Regenerate(go, out message, true);
                Assert.That(line, Does.Contain("作り直した"), line);

                loaded = ScriptableObject.CreateInstance<CableData>();
                CableAssetBaker.LoadToWorking(asset, go, loaded);
                Assert.That(Vector3.Distance(from.position, loaded.controlPoints[0].position), Is.LessThan(1e-4f));
                CableControlPoint cp = loaded.controlPoints[1];
                Assert.IsTrue(cp.wrap);
                Assert.That(Vector3.Distance(cp.position, new Vector3(60.5f, 0.3f, 60f)), Is.LessThan(1e-4f));
                Assert.That(Vector3.Distance(cp.wrapEnd, new Vector3(60.5f, 1.5f, 60f)), Is.LessThan(1e-4f));
                float r = wrap.wrapRadius + loaded.settings.Radius;
                int count = 0;
                for (int i = 1; i < loaded.positions.Length - 1; i++)
                {
                    if (!loaded.anchorPinned[i]) continue;
                    float y = loaded.positions[i].y;
                    if (y < 0.3f - 1e-4f || y > 1.5f + 1e-4f) continue; // 端子の根元のまっすぐな区間
                    if (Mathf.Abs(AxisDistance(loaded.positions[i], cp.position, cp.wrapEnd) - r) < 1e-4f) count++;
                }
                Assert.That(count, Is.GreaterThan(6 * 6));
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                if (loaded != null) Object.DestroyImmediate(loaded);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(data);
                CleanBackup();
            }
        }

        [Test]
        public void Wrap_PickRod_RejectsWalls_AcceptsSquarePoles()
        {
            // 厚さ 10 cm の壁は、厚みはあっても棒ではない。4 cm 角の角柱は、面の端に寄った所をクリックしても棒
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                wall.name = "__CableWrapTestWall";
                wall.transform.position = new Vector3(90f, 301f, 90f);
                wall.transform.localScale = new Vector3(3f, 3f, 0.1f);
                pole.name = "__CableWrapTestPole";
                pole.transform.position = new Vector3(95f, 301f, 90f);
                pole.transform.localScale = new Vector3(0.04f, 2f, 0.04f);
                Physics.SyncTransforms();
                var settings = new CableSettings();
                Vector3 axisPoint, surfacePoint;
                float radius;
                foreach (bool useMesh in new[] { true, false })
                {
                    string how = useMesh ? "メッシュ" : "Collider";
                    // 壁の真ん中と、端から 20 cm の所
                    foreach (float x in new[] { 90.3f, 91.3f })
                    {
                        var toWall = new Ray(new Vector3(x, 301.2f, 89f), Vector3.forward);
                        Assert.IsFalse(CableSceneHandles.TryPickRod(toWall, useMesh ? wall : null, settings, out axisPoint, out radius, out surfacePoint),
                            $"{how}：壁を棒として受け取った（x={x}）");
                    }
                    foreach (float x in new[] { 95f, 95.014f, 94.985f })
                    {
                        var toPole = new Ray(new Vector3(x, 301.2f, 89f), Vector3.forward);
                        Assert.IsTrue(CableSceneHandles.TryPickRod(toPole, useMesh ? pole : null, settings, out axisPoint, out radius, out surfacePoint),
                            $"{how}：角柱を測れない（x={x}）");
                        Assert.AreEqual(0.02f, radius, 0.002f);
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(wall);
                Object.DestroyImmediate(pole);
            }
        }

        [Test]
        public void Wrap_PickRod_MeasuresAxisAndRadius()
        {
            // 直径 6 cm、高さ 2 m の棒。メッシュの面からでも、Collider の面からでも、軸と半径が分かる
            GameObject rod = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            try
            {
                rod.name = "__CableWrapTestRod";
                rod.transform.position = new Vector3(70f, 301f, 70f);
                rod.transform.localScale = new Vector3(0.06f, 1f, 0.06f);
                Physics.SyncTransforms();
                var settings = new CableSettings();
                // 軸からずれた所を狙う
                var ray = new Ray(new Vector3(70.012f, 301.2f, 69.5f), Vector3.forward);
                foreach (GameObject picked in new[] { rod, null })
                {
                    Vector3 axisPoint, surfacePoint;
                    float radius;
                    Assert.IsTrue(CableSceneHandles.TryPickRod(ray, picked, settings, out axisPoint, out radius, out surfacePoint),
                        picked != null ? "メッシュから測れない" : "Collider から測れない");
                    Assert.AreEqual(0.03f, radius, 0.004f);
                    Assert.That(AxisDistance(axisPoint, rod.transform.position, rod.transform.position + Vector3.up), Is.LessThan(0.006f));
                    Assert.AreEqual(301.2f, axisPoint.y, 0.005f);
                    Assert.That(surfacePoint.z, Is.LessThan(70f));
                }

                // 2 か所から中間点を足すと、巻きの中ほどにいちばん近い区間に入り、巻き始めは前の点を向く。
                // クリックの順が逆（始点から遠いほうが先）でも、始点に近いほうが巻き始めになる
                foreach (bool reversed in new[] { false, true })
                {
                    CableData ordered = CreateData(new Vector3(69f, 300f, 70f), new Vector3(70.2f, 302f, 70f), 5f, 1);
                    try
                    {
                        var low = new Vector3(70f, 300.2f, 70f);
                        var high = new Vector3(70f, 301.8f, 70f);
                        int at = CableSceneHandles.AddWrap(ordered, reversed ? high : low, reversed ? low : high, 0.03f);
                        Assert.That(Vector3.Distance(low, ordered.controlPoints[at].position), Is.LessThan(1e-4f), reversed ? "逆の順" : "そのままの順");
                        Assert.That(Vector3.Distance(high, ordered.controlPoints[at].wrapEnd), Is.LessThan(1e-4f));
                    }
                    finally
                    {
                        Object.DestroyImmediate(ordered);
                    }
                }
                CableData data = CreateData(new Vector3(69f, 300f, 70f), new Vector3(70.2f, 302f, 70f), 5f, 1);
                try
                {
                    int index = CableSceneHandles.AddWrap(data, new Vector3(70f, 300.2f, 70f), new Vector3(70f, 301.8f, 70f), 0.03f);
                    Assert.AreEqual(1, index);
                    CableControlPoint cp = data.controlPoints[1];
                    Assert.IsTrue(CableWrap.IsValid(cp));
                    Assert.AreEqual(Mathf.Round(1.6f / CableWrap.DEFAULT_PITCH), cp.wrapTurns);
                    Assert.That(Vector3.Angle(Vector3.left, CableWrap.StartDirection(cp)), Is.LessThan(0.1f));
                    CableWrap.SetStartAngle(cp, 40f);
                    Assert.AreEqual(40f, CableWrap.GetStartAngle(cp), 1e-3f);
                }
                finally
                {
                    Object.DestroyImmediate(data);
                }
            }
            finally
            {
                Object.DestroyImmediate(rod);
            }
        }
        [Test]
        public void Router_WaypointFastener_IsKeptOnRegenerate_AndOldRouteHasNone()
        {
            GameObject root = null, go = null;
            try
            {
                CableBackup.RootFolder = BACKUP_FOLDER;
                root = new GameObject("__CableFastenRouteTestRoot");
                Transform from = new GameObject("PortA").transform;
                Transform to = new GameObject("PortB").transform;
                from.SetParent(root.transform);
                to.SetParent(root.transform);
                from.position = new Vector3(60f, 0.02f, 60f);
                from.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
                to.position = new Vector3(63f, 0.02f, 60.3f);
                to.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
                var c = new CableConnection
                {
                    name = "TestScriptFasten",
                    fromPath = CableAutoRouter.GetPath(from),
                    toPath = CableAutoRouter.GetPath(to),
                    waypoints = new[] { new Vector3(60.5f, 0f, 60f), new Vector3(61f, 0f, 60f), new Vector3(61.5f, 0f, 60f), new Vector3(62f, 0f, 60.2f) },
                    waypointFastener = new[] { "Tape", "Clip", "tape" },
                    waypointNormal = new[] { Vector3.up, Vector3.up },
                };
                // 項目を足す前に書いた接続指定（JSON）は、留める点なしとして読める
                var old = JsonUtility.FromJson<CableConnection>("{\"name\":\"Old\",\"waypoints\":[{\"x\":1,\"y\":0,\"z\":0}]}");
                Assert.IsTrue(old.waypointFastener == null || old.waypointFastener.Length == 0);

                string message;
                go = CableAutoRouter.Connect(c, TEMP_FOLDER, null, out message);
                Assert.IsNotNull(go, message);
                CableData asset;
                Assert.IsTrue(CableAssetBaker.TryFindAsset(go, out asset));
                Assert.AreEqual(6, asset.controlPoints.Count);
                Assert.AreEqual(CableFastenerType.Tape, asset.controlPoints[1].fastener);
                Assert.AreEqual(CableFastenerType.Clip, asset.controlPoints[2].fastener);
                Assert.AreEqual(CableFastenerType.Tape, asset.controlPoints[3].fastener, "大文字・小文字は区別しない");
                Assert.AreEqual(CableFastenerType.None, asset.controlPoints[4].fastener, "指定の無い中間点は、今までどおり");
                Assert.AreEqual(2, asset.bakedMesh.subMeshCount, "留め具のサブメッシュ");

                to.position += new Vector3(0f, 0f, 0.6f);
                string line = CableAutoRouter.Regenerate(go, out message, true);
                Assert.That(line, Does.Contain("作り直した"), line);
                Assert.IsTrue(CableAssetBaker.TryFindAsset(go, out asset));
                Assert.AreEqual(6, asset.controlPoints.Count);
                Assert.AreEqual(CableFastenerType.Clip, asset.controlPoints[2].fastener, "作り直しても留める点は残る");
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                if (root != null) Object.DestroyImmediate(root);
                CleanBackup();
            }
        }
    }
}
#endif
