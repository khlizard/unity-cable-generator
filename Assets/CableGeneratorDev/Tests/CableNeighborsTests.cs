#if UNITY_EDITOR
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>ほかの保存したケーブルとの衝突（あとから引いたケーブルが上に乗る）の EditMode テスト</summary>
    public class CableNeighborsTests
    {
        private const string TEMP_FOLDER = "Assets/__CableGeneratorTestTemp";

        private static CableData CreateData(Vector3 start, Vector3 end, float diameter, int seed)
        {
            var data = ScriptableObject.CreateInstance<CableData>();
            data.settings.seed = seed;
            data.settings.diameter = diameter;
            data.settings.environmentCollision = false;
            data.settings.useFloorPlane = true;
            data.settings.floorHeight = 0f;
            float r = data.settings.Radius;
            data.EnsureEndpoints(start + Vector3.up * r, end + Vector3.up * r);
            data.autoLength = true;
            data.lengthSlack = 0.05f;
            data.ApplyAutoLength();
            return data;
        }

        private static void Settle(CableData data, CableNeighbors neighbors)
        {
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
            int n = data.positions.Length;
            var pinned = new bool[n];
            for (int i = 0; i < n; i++) pinned[i] = data.IsPinned(i);
            var solver = new CableSimulationSolver(data.settings, data.positions, pinned, data.initialPositions, false, neighbors);
            try
            {
                while (!solver.Finished) solver.Step();
                data.positions = (Vector3[])solver.Pos.Clone();
            }
            finally
            {
                solver.Dispose();
            }
        }

        /// <summary>床に寝た 1 本目（X の向き）を作り、相手として返す</summary>
        private static CableNeighbors LyingCable(float diameter, out CableData first)
        {
            first = CreateData(new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f), diameter, 3);
            Settle(first, null);
            var neighbors = new CableNeighbors();
            neighbors.Add(first.positions, first.settings.Radius, first.settings.Radius);
            return neighbors;
        }

        [TestCase(0.004f, 0.010f, TestName = "Neighbors_Crossing_ThinRidesOverThick")]
        [TestCase(0.010f, 0.004f, TestName = "Neighbors_Crossing_ThickRidesOverThin")]
        [TestCase(0.006f, 0.006f, TestName = "Neighbors_Crossing_SameSizeRidesOver")]
        public void Neighbors_Crossing_RidesOver(float newDiameter, float oldDiameter)
        {
            CableData first;
            CableNeighbors neighbors = LyingCable(oldDiameter, out first);
            CableData through = CreateData(new Vector3(0.03f, 0f, -0.4f), new Vector3(-0.03f, 0f, 0.4f), newDiameter, 7);
            CableData over = CreateData(new Vector3(0.03f, 0f, -0.4f), new Vector3(-0.03f, 0f, 0.4f), newDiameter, 7);
            try
            {
                Settle(through, null);
                Settle(over, neighbors);
                float r = over.settings.Radius;
                int index;
                float before = neighbors.MinClearance(through.positions, through.positions.Length, r, out index);
                Assert.That(before, Is.LessThan(-0.5f * Mathf.Min(r, first.settings.Radius)), "相手にしなければ、交わる所で重なるはず（テストの前提）");

                float after = neighbors.MinClearance(over.positions, over.positions.Length, r, out index);
                Assert.That(after, Is.GreaterThan(-0.15f * r), $"相手のケーブルに重なったまま（深さ {-after * 1000f:0.0} mm）");
                // 交わる所では、相手の上にある
                Vector3 top = (over.positions[index] + over.positions[index + 1]) * 0.5f;
                Assert.That(top.y, Is.GreaterThan(first.settings.Radius * 2f + r * 0.5f), "相手の上に乗っていない");
                // 床には潜らない
                foreach (Vector3 p in over.positions) Assert.That(p.y, Is.GreaterThan(r * 0.5f), "床に潜った");
                // 長さは変わらない
                Assert.That(CableMath.PolylineLength(over.positions, over.positions.Length), Is.EqualTo(over.settings.cableLength).Within(over.settings.cableLength * 0.02f));
            }
            finally
            {
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(through);
                Object.DestroyImmediate(over);
            }
        }

        [Test]
        public void Neighbors_FarAway_ChangeNothing()
        {
            var far = new CableNeighbors();
            far.Add(new[] { new Vector3(-0.5f, 0.003f, 5f), new Vector3(0f, 0.003f, 5f), new Vector3(0.5f, 0.003f, 5f) }, 0.003f, 0.003f);
            CableData a = CreateData(new Vector3(0f, 0f, -0.4f), new Vector3(0f, 0f, 0.4f), 0.006f, 7);
            CableData b = CreateData(new Vector3(0f, 0f, -0.4f), new Vector3(0f, 0f, 0.4f), 0.006f, 7);
            try
            {
                Settle(a, null);
                Settle(b, far);
                Assert.AreEqual(a.positions.Length, b.positions.Length);
                for (int i = 0; i < a.positions.Length; i++) Assert.AreEqual(a.positions[i], b.positions[i], "離れたケーブルがあるだけで形が変わった");
            }
            finally
            {
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(b);
            }
        }

        [Test]
        public void Neighbors_TripleCord_IsThreeLinesSideBySide()
        {
            var path = new[] { new Vector3(-0.5f, 0.003f, 0f), new Vector3(0f, 0.003f, 0f), new Vector3(0.5f, 0.003f, 0f) };
            var single = new CableNeighbors();
            single.Add(path, 0.003f, 0.003f);
            var triple = new CableNeighbors();
            triple.Add(path, 0.003f, 0.009f);
            Assert.AreEqual(2, single.Count);
            Assert.AreEqual(6, triple.Count);
            // 横へ 1 本ぶん（6 mm）離れた所を通る線は、1 本には当たらず、3 本並びには重なる
            var beside = new[] { new Vector3(-0.2f, 0.003f, 0.006f), new Vector3(0.2f, 0.003f, 0.006f) };
            int index;
            Assert.That(single.MinClearance(beside, 2, 0.003f, out index), Is.GreaterThan(-1e-5f));
            Assert.That(triple.MinClearance(beside, 2, 0.003f, out index), Is.LessThan(-0.005f));
        }

        [Test]
        public void Neighbors_Collect_FindsSavedCables_SkipsSelf_AndFollowsTheSetting()
        {
            CableData first = CreateData(new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f), 0.008f, 3);
            CableData second = CreateData(new Vector3(0.03f, 0f, -0.4f), new Vector3(-0.03f, 0f, 0.4f), 0.006f, 7);
            CableData off = CreateData(new Vector3(0.03f, 0f, -0.4f), new Vector3(-0.03f, 0f, 0.4f), 0.006f, 7);
            GameObject go = null;
            try
            {
                Settle(first, null);
                CableData asset;
                go = CableAssetBaker.BakeNew(first, TEMP_FOLDER, "TestNeighbor", out asset);
                Assert.IsNotNull(go);
                Assert.AreEqual(3, go.GetComponents<Component>().Length, "保存したケーブルに Collider などを付けない");

                string message;
                Assert.IsTrue(CablePipeline.Generate(second, out message), message);
                CableNeighbors found = CableNeighbors.Collect(second.positions, second.settings, null);
                Assert.IsNotNull(found, "保存したケーブルを見つけられない");
                Assert.That(found.Count, Is.GreaterThan(10));
                Assert.IsNull(CableNeighbors.Collect(second.positions, second.settings, go), "編集中のケーブル自身を相手にした");
                Assert.IsNull(CableNeighbors.Collect(second.positions, second.settings, asset), "作り直すケーブル自身を相手にした");
                CableNeighbors.ignored.Add(go);
                Assert.IsNull(CableNeighbors.Collect(second.positions, second.settings, null), "相手にしない指定が効いていない");
                CableNeighbors.ignored.Remove(go);

                // 窓やスクリプトと同じ入り口で解くと、上に乗る
                CablePipeline.SimulateBlocking(second);
                float r = second.settings.Radius;
                int index;
                float clearance = found.MinClearance(second.positions, second.positions.Length, r, out index);
                Assert.That(clearance, Is.GreaterThan(-0.15f * r), $"保存したケーブルに重なったまま（深さ {-clearance * 1000f:0.0} mm）");

                // 「ケーブル同士の衝突」を切ると、前と同じに通り抜ける
                off.settings.selfCollision = false;
                Assert.IsTrue(CablePipeline.Generate(off, out message), message);
                CablePipeline.SimulateBlocking(off);
                Assert.That(found.MinClearance(off.positions, off.positions.Length, r, out index), Is.LessThan(-0.5f * r));
                Assert.AreEqual(3, go.GetComponents<Component>().Length, "なじませたあとに、保存したケーブルへ何かが残った");
            }
            finally
            {
                CableNeighbors.ignored.Clear();
                if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
                Object.DestroyImmediate(off);
            }
        }
    }
}
#endif
