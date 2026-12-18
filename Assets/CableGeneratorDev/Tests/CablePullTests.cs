#if UNITY_EDITOR
using NUnit.Framework;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 「引き寄せる」中間点（CableControlPoint.pull）。ガイドと固定の間の強さで、なじませるあいだもケーブルを点へ引く。
    /// </summary>
    public class CablePullTests
    {
        private static readonly Vector3 START = new Vector3(80f, 1f, 80f);
        private static readonly Vector3 END = new Vector3(82f, 1f, 80f);
        // 宙に張ったケーブルの、真横へ外れた点。ガイドのままだと、ケーブルは垂れてここから離れる
        private static readonly Vector3 SIDE = new Vector3(81f, 1f, 80.6f);

        private static CableData Air(float pull, bool pinned = false, float length = 3f)
        {
            var data = ScriptableObject.CreateInstance<CableData>();
            data.settings.cableLength = length;
            data.settings.seed = 4;
            data.settings.environmentCollision = false;
            data.settings.useFloorPlane = false;
            data.controlPoints.Add(new CableControlPoint { position = START, pinned = true });
            data.controlPoints.Add(new CableControlPoint { position = SIDE, pinned = pinned, pull = pull });
            data.controlPoints.Add(new CableControlPoint { position = END, pinned = true });
            return data;
        }

        private static float SettledDistance(CableData data, Vector3 target)
        {
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
            Assert.That(CablePipeline.SimulateBlocking(data), Is.GreaterThan(0));
            float best = float.MaxValue;
            foreach (Vector3 p in data.positions) best = Mathf.Min(best, Vector3.Distance(p, target));
            return best;
        }

        [Test]
        public void Pull_Zero_IsAGuide()
        {
            CableData data = Air(0f);
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
            Assert.IsFalse(data.controlPoints[1].IsPulled);
            Assert.IsNull(CablePipeline.FindPulls(data), "強さ 0 の点は、なじませの計算に何も足さない");
            Object.DestroyImmediate(data);
        }

        [Test]
        public void Pull_OnlyPlainWaypoints()
        {
            Assert.IsTrue(new CableControlPoint { pinned = false, pull = 0.5f }.IsPulled);
            Assert.IsFalse(new CableControlPoint { pinned = false }.IsPulled, "強さ 0 はガイド");
            Assert.IsFalse(new CableControlPoint { pinned = true, pull = 0.5f }.IsPulled, "固定は固定のまま");
            Assert.IsFalse(new CableControlPoint { pinned = false, pull = 0.5f, wrap = true }.IsPulled, "巻きつけには効かない");
            Assert.IsFalse(new CableControlPoint { pinned = false, pull = 0.5f, fastener = CableFastenerType.Tape }.IsPulled, "留める点には効かない");
        }

        [Test]
        public void Pull_FindsTheNearestFreeParticle()
        {
            CableData data = Air(0.5f);
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
            CableSimulationSolver.Pull[] pulls = CablePipeline.FindPulls(data);
            Assert.AreEqual(1, pulls.Length);
            Assert.AreEqual(SIDE, pulls[0].target);
            Assert.AreEqual(0.5f, pulls[0].strength);
            Assert.IsFalse(data.IsPinned(pulls[0].particle));
            Assert.That(Vector3.Distance(data.initialPositions[pulls[0].particle], SIDE), Is.LessThan(0.15f), "はじめの形で、点のそばの粒子");
            Object.DestroyImmediate(data);
        }

        [Test]
        public void Pull_StrongerIsCloser_BetweenGuideAndFixed()
        {
            CableData guide = Air(0f), weak = Air(0.1f), middle = Air(0.5f), strong = Air(1f), pinned = Air(0f, true);
            float dGuide = SettledDistance(guide, SIDE);
            float dWeak = SettledDistance(weak, SIDE);
            float dMiddle = SettledDistance(middle, SIDE);
            float dStrong = SettledDistance(strong, SIDE);
            float dPinned = SettledDistance(pinned, SIDE);
            Debug.Log("PULL_DISTANCES guide=" + dGuide.ToString("0.000") + " weak=" + dWeak.ToString("0.000") + " middle=" + dMiddle.ToString("0.000") + " strong=" + dStrong.ToString("0.000") + " pinned=" + dPinned.ToString("0.000") +
                " length=" + CableMath.PolylineLength(guide.positions, guide.positions.Length).ToString("0.000") + "/" + CableMath.PolylineLength(strong.positions, strong.positions.Length).ToString("0.000"));
            Assert.That(dPinned, Is.LessThan(0.01f), "固定は必ず通る");
            Assert.That(dGuide, Is.GreaterThan(0.3f), "場面の前提：ガイドは、なじませると点から離れる");
            Assert.That(dWeak, Is.LessThan(dGuide - 0.05f), "弱くても、ガイドより近い");
            Assert.That(dMiddle, Is.LessThan(dWeak - 0.02f), "強さを上げるほど近い");
            Assert.That(dStrong, Is.LessThan(dMiddle), "強さを上げるほど近い");
            Assert.That(dStrong, Is.LessThan(0.05f), "いちばん強くすると、ほぼ点を通る");
            Assert.That(dMiddle, Is.InRange(0.08f, 0.3f), "初めの強さ（50 %）は、ガイドとも固定とも見分けがつく");
            Assert.That(dMiddle, Is.GreaterThan(dPinned), "引き寄せるは、固定ではない");
            foreach (CableData data in new[] { guide, weak, middle, strong, pinned })
            {
                // 宙に吊った区間は、引き寄せなくても重さで 2 % ほど伸びる。引き寄せても、それより伸びない
                Assert.AreEqual(3f, CableMath.PolylineLength(data.positions, data.positions.Length), 0.09f, "全長は変わらない");
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void Pull_DoesNotGoThroughTheFloor()
        {
            var data = ScriptableObject.CreateInstance<CableData>();
            data.settings.cableLength = 4f;
            data.settings.seed = 2;
            data.settings.environmentCollision = false;
            data.settings.useFloorPlane = true;
            data.settings.floorHeight = 0f;
            float r = data.settings.Radius;
            data.controlPoints.Add(new CableControlPoint { position = new Vector3(0f, r, 90f), pinned = true });
            // 床の下の点へ、いちばん強く引く
            data.controlPoints.Add(new CableControlPoint { position = new Vector3(1.5f, -0.3f, 90.4f), pinned = false, pull = 1f });
            data.controlPoints.Add(new CableControlPoint { position = new Vector3(3f, r, 90f), pinned = true });
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
            CablePipeline.SimulateBlocking(data);
            float minY = float.MaxValue;
            foreach (Vector3 p in data.positions) minY = Mathf.Min(minY, p.y);
            Debug.Log("PULL_FLOOR minY=" + minY.ToString("0.0000") + " r=" + r.ToString("0.0000"));
            Assert.That(minY, Is.GreaterThan(r - 0.0015f), "引き寄せても、床は抜けない");
            Assert.AreEqual(4f, CableMath.PolylineLength(data.positions, data.positions.Length), 0.05f);
            Object.DestroyImmediate(data);
        }

        [Test]
        public void Pull_OldDataHasNoPull()
        {
            // 前の版の保存には pull が無い。読むと 0（ガイド）になる
            var cp = JsonUtility.FromJson<CableControlPoint>("{\"position\":{\"x\":1,\"y\":2,\"z\":3},\"pinned\":false}");
            Assert.AreEqual(0f, cp.pull);
            Assert.IsFalse(cp.IsPulled);
        }
    }
}
#endif
