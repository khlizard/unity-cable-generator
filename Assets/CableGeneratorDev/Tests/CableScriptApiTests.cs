#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// スクリプトから指定できること（CableConnection）のうち、1.2.0 で足したもの：
    /// 棒への巻きつけ、留める間隔、テープの色、ほかのケーブルと束ねる。
    /// 作り直しても、作ったときの指定のまま残ることも見る。
    /// </summary>
    public class CableScriptApiTests
    {
        private const string TEMP_FOLDER = "Assets/__CableScriptApiTestTemp";
        private const string BACKUP_FOLDER = "Temp/__CableScriptApiBackupTest";

        private GameObject root;
        private GameObject floor;
        private readonly List<GameObject> made = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            CableBackup.RootFolder = BACKUP_FOLDER;
            root = new GameObject("__CableScriptApiTestRoot");
            // 面を探す処理（留める点を足す・束ねる）が当たる床
            floor = new GameObject("__CableScriptApiTestFloor");
            var box = floor.AddComponent<BoxCollider>();
            floor.transform.position = new Vector3(81.5f, -0.5f, 80f);
            box.size = new Vector3(20f, 1f, 20f);
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in made) if (go != null) Object.DestroyImmediate(go);
            made.Clear();
            AssetDatabase.DeleteAsset(TEMP_FOLDER);
            if (root != null) Object.DestroyImmediate(root);
            if (floor != null) Object.DestroyImmediate(floor);
            if (System.IO.Directory.Exists(BACKUP_FOLDER)) System.IO.Directory.Delete(BACKUP_FOLDER, true);
            CableBackup.RootFolder = null;
        }

        private Transform Port(string name, Vector3 position, Vector3 forward)
        {
            Transform t = new GameObject(name).transform;
            t.SetParent(root.transform);
            t.position = position;
            t.rotation = Quaternion.LookRotation(forward, Vector3.up);
            return t;
        }

        private CableConnection Between(string name, Transform from, Transform to)
        {
            return new CableConnection
            {
                name = name,
                fromPath = CableAutoRouter.GetPath(from),
                toPath = CableAutoRouter.GetPath(to),
            };
        }

        private GameObject Connect(CableConnection c, out CableData asset)
        {
            string message;
            GameObject go = CableAutoRouter.Connect(c, TEMP_FOLDER, null, out message);
            Assert.IsNotNull(go, message);
            made.Add(go);
            Assert.IsTrue(CableAssetBaker.TryFindAsset(go, out asset));
            return go;
        }

        private static void AssertFails(CableConnection c)
        {
            CableAutoRouter.Report report = CableAutoRouter.ConnectAllReport(new[] { c }, TEMP_FOLDER, null, false);
            Assert.IsTrue(report.AnyFailed, report.text);
            Assert.AreEqual(1, report.results.Count);
            Assert.IsTrue(report.results[0].Failed);
            Assert.IsNull(report.results[0].cable, "失敗したときは、何も作らない");
        }

        private static List<CableControlPoint> Fasteners(CableData asset)
        {
            var list = new List<CableControlPoint>();
            for (int i = 1; i < asset.controlPoints.Count - 1; i++)
            {
                if (CableFasten.IsValid(asset.controlPoints, i)) list.Add(asset.controlPoints[i]);
            }
            return list;
        }

        /// <summary>床にテープで留めた、まっすぐなケーブル（束ねる相手）</summary>
        private GameObject Leader(out CableData asset)
        {
            Transform from = Port("LeaderA", new Vector3(80f, 0.02f, 80f), Vector3.right);
            Transform to = Port("LeaderB", new Vector3(83f, 0.02f, 80f), Vector3.left);
            CableConnection c = Between("ApiLeader", from, to);
            c.waypoints = new[] { new Vector3(80.5f, 0f, 80f), new Vector3(81.5f, 0f, 80f), new Vector3(82.5f, 0f, 80f) };
            c.waypointFastener = new[] { "Tape", "Tape", "Tape" };
            c.fastenTapeColor = "Silver";
            return Connect(c, out asset);
        }

        [Test]
        public void OldRoute_ReadsAsNothingAdded()
        {
            var old = JsonUtility.FromJson<CableConnection>("{\"name\":\"Old\",\"waypoints\":[{\"x\":1,\"y\":0,\"z\":0}]}");
            Assert.IsTrue(old.wraps == null || old.wraps.Length == 0);
            Assert.AreEqual(0f, old.fastenInterval);
            Assert.IsTrue(string.IsNullOrEmpty(old.fastenTapeColor));
            Assert.IsTrue(string.IsNullOrEmpty(old.bundleWithPath));
        }

        [Test]
        public void Wraps_AreMade_AndKeptOnRegenerate()
        {
            Transform from = Port("WrapA", new Vector3(80f, 0.02f, 82f), Vector3.right);
            Transform to = Port("WrapB", new Vector3(82f, 1.6f, 82f), Vector3.left);
            CableConnection c = Between("ApiWrap", from, to);
            c.slack = 0.1f;
            c.wraps = new[]
            {
                // 軸の 2 点は、ケーブルが来る側から遠いほうを先に書いても、来る側から巻き始める
                new CableWrapSpec { axisStart = new Vector3(81f, 1.4f, 82f), axisEnd = new Vector3(81f, 0.2f, 82f), rodRadius = 0.02f, turns = 4f, jitter = 0f },
            };
            CableData asset;
            GameObject go = Connect(c, out asset);
            Assert.AreEqual(3, asset.controlPoints.Count);
            CableControlPoint wrap = asset.controlPoints[1];
            Assert.IsTrue(CableWrap.IsValid(wrap));
            Assert.AreEqual(4f, wrap.wrapTurns, 1e-4f);
            Assert.AreEqual(0f, wrap.wrapJitter, 1e-4f);
            Assert.AreEqual(0.02f, wrap.wrapRadius, 1e-5f);
            Vector3 low = go.transform.TransformPoint(wrap.position);
            Vector3 high = go.transform.TransformPoint(wrap.wrapEnd);
            Assert.Less(low.y, high.y, "始点（下）に近い側から巻く");

            to.position += new Vector3(0f, 0f, 0.4f);
            CableAutoRouter.Result result = CableAutoRouter.RegenerateReport(go, true);
            Assert.IsFalse(result.Failed, result.line);
            Assert.IsTrue(CableAssetBaker.TryFindAsset(go, out asset));
            Assert.AreEqual(3, asset.controlPoints.Count);
            Assert.IsTrue(CableWrap.IsValid(asset.controlPoints[1]), "作り直しても巻きつけは残る");
            Assert.AreEqual(4f, asset.controlPoints[1].wrapTurns, 1e-4f);
        }

        [Test]
        public void Wraps_TurnsZero_IsDecidedFromHeight_AndShortAxisFails()
        {
            Transform from = Port("WrapC", new Vector3(80f, 0.02f, 84f), Vector3.right);
            Transform to = Port("WrapD", new Vector3(82f, 1.6f, 84f), Vector3.left);
            CableConnection c = Between("ApiWrapAuto", from, to);
            c.wraps = new[] { new CableWrapSpec { axisStart = new Vector3(81f, 0.2f, 84f), axisEnd = new Vector3(81f, 1.4f, 84f), rodRadius = 0.02f } };
            CableData asset;
            Connect(c, out asset);
            Assert.AreEqual(Mathf.Round(1.2f / CableWrap.DEFAULT_PITCH), asset.controlPoints[1].wrapTurns, 1e-4f);
            Assert.AreEqual(0.3f, asset.controlPoints[1].wrapJitter, 1e-4f, "ウィンドウで足したときと同じ不ぞろい");

            CableConnection bad = Between("ApiWrapBad", from, to);
            bad.wraps = new[] { new CableWrapSpec { axisStart = new Vector3(81f, 0.2f, 84f), axisEnd = new Vector3(81f, 0.2f, 84f), rodRadius = 0.02f } };
            AssertFails(bad);
        }

        [Test]
        public void FastenInterval_FillsBetweenFasteners_AndTapeColorIsSet()
        {
            Transform from = Port("FastenA", new Vector3(80f, 0.02f, 78f), Vector3.right);
            Transform to = Port("FastenB", new Vector3(83f, 0.02f, 78f), Vector3.left);
            CableConnection c = Between("ApiFasten", from, to);
            c.waypoints = new[] { new Vector3(80.5f, 0f, 78f), new Vector3(82.5f, 0f, 78f) };
            c.waypointFastener = new[] { "Tape", "Tape" };
            c.fastenInterval = 0.5f;
            c.fastenTapeColor = "silver";
            CableData asset;
            GameObject go = Connect(c, out asset);
            Assert.AreEqual(5, Fasteners(asset).Count, "2 m を 0.5 m おきに留めるので、両端と間の 3 つ");
            Assert.AreEqual(CableFastenerColor.Silver, asset.settings.fastenTapeColor);

            to.position += new Vector3(0f, 0f, 0.3f);
            CableAutoRouter.Result result = CableAutoRouter.RegenerateReport(go, true);
            Assert.IsFalse(result.Failed, result.line);
            Assert.IsTrue(CableAssetBaker.TryFindAsset(go, out asset));
            Assert.AreEqual(5, Fasteners(asset).Count, "作り直しても同じ数");

            CableConnection plain = Between("ApiFastenPlain", from, to);
            plain.waypoints = c.waypoints;
            plain.waypointFastener = c.waypointFastener;
            plain.fastenTapeColor = "Purple";
            Connect(plain, out asset);
            Assert.AreEqual(2, Fasteners(asset).Count, "間隔を入れなければ、書いた点だけ");
            Assert.AreEqual(new CableSettings().fastenTapeColor, asset.settings.fastenTapeColor, "読めない色は使わない");
        }

        [Test]
        public void Bundle_PinsBesideLeader_AndStaysOnRegenerate()
        {
            CableData leaderAsset;
            GameObject leader = Leader(out leaderAsset);
            Transform from = Port("BundleA", new Vector3(80f, 0.02f, 80.4f), Vector3.right);
            Transform to = Port("BundleB", new Vector3(83f, 0.02f, 80.4f), Vector3.left);
            CableConnection c = Between("ApiBundle", from, to);
            c.bundleWithPath = CableAutoRouter.GetPath(leader.transform);
            c.waypoints = new[] { new Vector3(81f, 0.5f, 81f) };
            CableData asset;
            GameObject go = Connect(c, out asset);
            List<CableControlPoint> pins = Fasteners(asset);
            Assert.AreEqual(Fasteners(leaderAsset).Count, pins.Count, "相手の留める点と同じ数");
            Assert.AreEqual(pins.Count + 2, asset.controlPoints.Count, "waypoints は使わない");
            Assert.AreEqual(CableFastenerColor.Silver, asset.settings.fastenTapeColor, "テープは相手と同じ色");
            Vector3 first = go.transform.TransformPoint(pins[0].position);
            Assert.That(first.z, Is.GreaterThan(80.001f).And.LessThan(80.1f), "相手のすぐ横（自分の端のある側）");

            to.position += new Vector3(0f, 0f, 0.3f);
            CableAutoRouter.Result result = CableAutoRouter.RegenerateReport(go, true);
            Assert.IsFalse(result.Failed, result.line);
            Assert.IsTrue(CableAssetBaker.TryFindAsset(go, out asset));
            List<CableControlPoint> again = Fasteners(asset);
            Assert.AreEqual(pins.Count, again.Count);
            Vector3 after = go.transform.TransformPoint(again[0].position);
            Assert.That(Vector3.Distance(first, after), Is.LessThan(1e-3f), "作り直しても、自分の留める点をよけて外へずれない");
        }

        [Test]
        public void BundlePartner_NotFound_Fails()
        {
            CableData leaderAsset;
            GameObject leader = Leader(out leaderAsset);
            Transform from = Port("FailA", new Vector3(80f, 0.02f, 80.5f), Vector3.right);
            Transform to = Port("FailB", new Vector3(83f, 0.02f, 80.5f), Vector3.left);

            CableConnection missing = Between("ApiMissing", from, to);
            missing.bundleWithPath = "__NoSuchCable";
            AssertFails(missing);

            CableConnection notCable = Between("ApiNotCable", from, to);
            notCable.bundleWithPath = CableAutoRouter.GetPath(from);
            AssertFails(notCable);
        }
    }
}
#endif
