#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>ほかのケーブルと束ねて留める（留める点を横にずらして写す）の EditMode テスト</summary>
    public class CableBundleTests
    {
        private static CableData Leader(Vector3 start, Vector3 end)
        {
            var data = ScriptableObject.CreateInstance<CableData>();
            CablePresets.Find("機材の電源ケーブル").Apply(data.settings);
            data.settings.seed = 3;
            data.settings.environmentCollision = true;
            data.settings.useFloorPlane = false;
            data.EnsureEndpoints(start, end);
            data.autoLength = true;
            data.lengthSlack = 0.05f;
            return data;
        }

        private static void Pin(CableData data, Vector3 surfacePoint, Vector3 normal)
        {
            data.controlPoints.Insert(data.controlPoints.Count - 1, CableFasten.Create(surfacePoint, normal, data.settings.Radius, CableFastenerType.Clip));
        }

        private static List<CableBundle.Occupied> Occupied(params CableData[] cables)
        {
            var list = new List<CableBundle.Occupied>();
            foreach (CableData c in cables) CableBundle.CollectOccupied(c.controlPoints, Matrix4x4.identity, c.settings, list);
            return list;
        }

        // 床をまっすぐ留めたケーブルの横に、太さぶんずれて並ぶ。並ぶのは、端のある側
        [Test]
        public void Bundle_PutsPinsBesideTheLeader_OnTheSideOfTheEnds()
        {
            CableData leader = Leader(new Vector3(-1f, 0.004f, 0f), new Vector3(1f, 0.004f, 0f));
            try
            {
                foreach (float x in new[] { -0.5f, 0f, 0.5f }) Pin(leader, new Vector3(x, 0f, 0f), Vector3.up);
                float r = leader.settings.Radius;
                foreach (float endZ in new[] { 0.3f, -0.3f })
                {
                    List<CableControlPoint> pins;
                    string error;
                    Assert.IsTrue(CableBundle.TryBuild(leader.controlPoints, Matrix4x4.identity, leader.settings, r, r,
                        new Vector3(-1f, 0.004f, endZ), new Vector3(1f, 0.004f, endZ), Occupied(leader), null, out pins, out error), error);
                    Assert.AreEqual(3, pins.Count);
                    for (int i = 0; i < 3; i++)
                    {
                        Vector3 p = CableFasten.SurfacePoint(pins[i], r);
                        Assert.AreEqual(-0.5f + i * 0.5f, p.x, 1e-4f, "元の点の真横に並ぶ");
                        Assert.AreEqual(Mathf.Sign(endZ) * (2f * r + 0.0005f), p.z, 1e-4f, "太さぶんだけ、端のある側へずれる");
                        Assert.AreEqual(CableFastenerType.Clip, pins[i].fastener, "留め具は元の点と同じ");
                        // 留め具は、元のケーブルまでをまとめてまたぐ
                        Assert.AreEqual(-Mathf.Sign(endZ) * (2f * r + 0.0005f), pins[i].fastenCover.z, 1e-4f, "元のケーブルの中心までの向きと距離を持つ");
                        Assert.AreEqual(r, pins[i].fastenCoverRadius, 1e-5f);
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(leader);
            }
        }

        // 3 本目は、1 本目をクリックしても 2 本目の外に並ぶ（同じ場所に重ならない）
        [Test]
        public void Bundle_ThirdCable_GoesOutsideTheSecond()
        {
            CableData leader = Leader(new Vector3(-1f, 0.004f, 0f), new Vector3(1f, 0.004f, 0f));
            CableData second = Leader(new Vector3(-1f, 0.004f, 0.3f), new Vector3(1f, 0.004f, 0.3f));
            try
            {
                foreach (float x in new[] { -0.5f, 0f, 0.5f }) Pin(leader, new Vector3(x, 0f, 0f), Vector3.up);
                float r = leader.settings.Radius;
                List<CableControlPoint> pins;
                string error;
                Assert.IsTrue(CableBundle.TryBuild(leader.controlPoints, Matrix4x4.identity, leader.settings, r, r,
                    second.controlPoints[0].position, second.controlPoints[1].position, Occupied(leader), null, out pins, out error), error);
                second.controlPoints.InsertRange(1, pins);
                Assert.IsTrue(CableBundle.TryBuild(leader.controlPoints, Matrix4x4.identity, leader.settings, r, r,
                    new Vector3(-1f, 0.004f, 0.4f), new Vector3(1f, 0.004f, 0.4f), Occupied(leader, second), null, out pins, out error), error);
                foreach (CableControlPoint pin in pins)
                {
                    Assert.AreEqual(4f * r + 0.001f, CableFasten.SurfacePoint(pin, r).z, 2e-4f, "2 本目のさらに外（太さ 2 本ぶん）に並ぶ");
                    Assert.AreEqual(-(4f * r + 0.001f), pin.fastenCover.z, 2e-4f, "留め具は、1 本目までの 3 本をまたぐ");
                }
            }
            finally
            {
                Object.DestroyImmediate(leader);
                Object.DestroyImmediate(second);
            }
        }

        // 元のケーブルと逆向きに引くときは、留める点の並びも逆になる（行って戻る形にならない）
        [Test]
        public void Bundle_ReversedCable_GetsPinsInItsOwnOrder()
        {
            CableData leader = Leader(new Vector3(-1f, 0.004f, 0f), new Vector3(1f, 0.004f, 0f));
            try
            {
                foreach (float x in new[] { -0.5f, 0f, 0.5f }) Pin(leader, new Vector3(x, 0f, 0f), Vector3.up);
                float r = leader.settings.Radius;
                List<CableControlPoint> pins;
                string error;
                Assert.IsTrue(CableBundle.TryBuild(leader.controlPoints, Matrix4x4.identity, leader.settings, r, r,
                    new Vector3(1f, 0.004f, 0.3f), new Vector3(-1f, 0.004f, 0.3f), Occupied(leader), null, out pins, out error), error);
                Assert.Greater(pins[0].position.x, pins[2].position.x, "始点に近い点が先に来る");
            }
            finally
            {
                Object.DestroyImmediate(leader);
            }
        }

        // 留める点の無いケーブルには束ねられない（理由を返す）
        [Test]
        public void Bundle_LeaderWithoutPins_ReturnsReason()
        {
            CableData leader = Leader(new Vector3(-1f, 0.004f, 0f), new Vector3(1f, 0.004f, 0f));
            try
            {
                List<CableControlPoint> pins;
                string error;
                Assert.IsFalse(CableBundle.TryBuild(leader.controlPoints, Matrix4x4.identity, leader.settings, 0.004f, 0.004f,
                    Vector3.zero, Vector3.right, null, null, out pins, out error));
                StringAssert.Contains("留める点がありません", error);
            }
            finally
            {
                Object.DestroyImmediate(leader);
            }
        }

        // 机の脚 → 天板の縁 → 天板の上、と面が変わっても同じ側に並び、束ねた 2 本目も物の中を通らず、1 本目とよじれない
        [Test]
        public void Bundle_AroundTheDeskEdge_StaysOnOneSide_AndDoesNotCrossTheLeader()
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
            CableData leader = Leader(new Vector3(0.34f, 0.04f, 0.95f), new Vector3(-0.26f, 0.785f, 0.13f));
            CableData second = Leader(new Vector3(0.41f, 0.04f, 0.95f), new Vector3(-0.44f, 0.795f, 0.13f));
            try
            {
                Physics.SyncTransforms();
                const float x = -0.741f;
                Pin(leader, new Vector3(x, 0.105f, 0.315f), Vector3.forward);
                Pin(leader, new Vector3(x, 0.60f, 0.315f), Vector3.forward);
                Pin(leader, new Vector3(x, 0.72f, 0.35f), Vector3.forward);
                Pin(leader, new Vector3(x, 0.74f, 0.25f), Vector3.up);
                leader.ApplyAutoLength();
                // 全長の行では、留めた間で足したぶん（面をまたぐ曲がり）を「たるみ」と分けて出す
                float extra = leader.settings.cableLength - CableShapeInitializer.RouteLength(leader.controlPoints, leader.settings);
                Assert.That(CableShapeInitializer.FastenExtraLength(leader.settings, leader.controlPoints), Is.GreaterThan(0f).And.LessThanOrEqualTo(extra + 1e-4f), "面をまたぐ所の曲がりのぶん");
                Assert.AreEqual(0f, CableShapeInitializer.FastenExtraLength(second.settings, second.controlPoints), 1e-6f, "留めていなければ 0");
                string message;
                Assert.IsTrue(CablePipeline.Generate(leader, out message), message);
                CablePipeline.SimulateBlocking(leader);

                CableSettings s = second.settings;
                CableFasten.SurfaceProbe probe = (Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 hitNormal) =>
                {
                    RaycastHit hit;
                    bool found = Physics.Raycast(from, direction, out hit, distance);
                    point = hit.point;
                    hitNormal = hit.normal;
                    return found;
                };
                List<CableControlPoint> pins;
                string error;
                Assert.IsTrue(CableBundle.TryBuild(leader.controlPoints, Matrix4x4.identity, leader.settings, CableFollow.HalfWidth(s), s.Radius,
                    second.controlPoints[0].position, second.controlPoints[1].position, Occupied(leader), probe, out pins, out error), error);
                Assert.AreEqual(4, pins.Count);
                float offset = CableFasten.SurfacePoint(pins[0], s.Radius).x - x;
                Assert.AreEqual(2f * s.Radius, Mathf.Abs(offset), 1e-3f, "太さぶん横へ");
                foreach (CableControlPoint pin in pins)
                    Assert.AreEqual(offset, CableFasten.SurfacePoint(pin, s.Radius).x - x, 1e-3f, "面が変わっても、同じ側に同じだけずれる");

                second.controlPoints.InsertRange(1, pins);
                second.ApplyAutoLength();
                Assert.IsTrue(CablePipeline.Generate(second, out message), message);
                CablePipeline.SimulateBlocking(second);
                var hits = CablePenetrationCheck.Find(second.positions, s, CableShapeInitializer.EndClearance(s, true), CableShapeInitializer.EndClearance(s, false));
                Assert.AreEqual(0, hits.Count, "束ねたケーブルが物の中を通る");
                // 留め具のメッシュは、1 本目の向こうの端まで届く（まとめてまたぐ）
                CableMeshStats stats;
                Mesh mesh = CablePipeline.BuildMesh(second, null, false, out stats);
                float far = float.NegativeInfinity;
                foreach (Vector3 v in mesh.vertices)
                    if (Mathf.Abs(v.y - 0.60f) < 0.02f && v.z > 0.31f) far = Mathf.Max(far, (x - v.x) * Mathf.Sign(offset));
                Object.DestroyImmediate(mesh);
                Assert.Greater(far, leader.settings.Radius, "脚のクリップが、1 本目の向こうの端まで届いていない");
                // 脚から天板の上までの区間では、1 本目の同じ側にい続ける（よじれて交差しない）
                foreach (Vector3 p in second.positions)
                {
                    if (p.y < 0.12f || p.z < 0.26f || p.x > -0.6f) continue;
                    Assert.AreEqual(Mathf.Sign(offset), Mathf.Sign(p.x - x), $"1 本目の反対側へ出た所がある {p}");
                }
            }
            finally
            {
                Object.DestroyImmediate(leader);
                Object.DestroyImmediate(second);
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(top);
                Object.DestroyImmediate(leg);
            }
        }
    }
}
#endif
