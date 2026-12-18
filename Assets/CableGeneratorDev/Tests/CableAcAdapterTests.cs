#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// AC アダプター：コンセントに挿す本体の端子（CableConnectorType.AcAdapter）と、途中に置く箱の小物。
    /// </summary>
    public class CableAcAdapterTests
    {
        private const CableConnectorType TYPE = CableConnectorType.AcAdapter;

        private static CableData CreateData(Vector3 start, Vector3 end, float length)
        {
            var data = ScriptableObject.CreateInstance<CableData>();
            CablePresets.Find("ac-adapter-wall").Apply(data.settings);
            data.settings.cableLength = length;
            data.settings.seed = 3;
            data.settings.environmentCollision = false;
            data.settings.useFloorPlane = true;
            data.settings.floorHeight = 0f;
            data.EnsureEndpoints(start, end);
            return data;
        }

        private static List<Vector3> ConnectorVertices(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            var used = new HashSet<int>(mesh.GetTriangles(1));
            var result = new List<Vector3>();
            foreach (int index in used) result.Add(vertices[index]);
            return result;
        }

        private static void AssertFacesOutward(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            int[] triangles = mesh.GetTriangles(1);
            Assert.That(triangles.Length, Is.GreaterThan(300));
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                Vector3 face = Vector3.Cross(b - a, c - a);
                if (face.magnitude < 1e-12f) continue;
                Vector3 average = normals[triangles[i]] + normals[triangles[i + 1]] + normals[triangles[i + 2]];
                Assert.That(Vector3.Dot(face / face.magnitude, average.normalized), Is.GreaterThan(0.5f), "裏返った面がある: " + i / 3);
            }
        }

        [Test]
        public void Preset_SetsTheAdapterAndTheDcPlug()
        {
            CablePresets.Preset preset = CablePresets.Find("ac-adapter-wall");
            Assert.IsNotNull(preset);
            Assert.AreSame(preset, CablePresets.TYPES[CablePresets.TYPES.Length - 1], "新しい種類は最後に足す");
            Assert.AreEqual("電源", preset.category);
            var s = new CableSettings();
            preset.Apply(s);
            Assert.AreEqual(TYPE, s.startConnector);
            Assert.AreEqual(CableConnectorType.DcPlug, s.endConnector);
            Assert.AreEqual(180f, s.startConnectorRoll, "コードが下へ出る向きから始める");
            Assert.AreEqual(0f, s.endConnectorRoll);

            // 向きを変えても、プリセットは選ばれたまま
            s.startConnectorRoll = 90f;
            Assert.AreEqual(CablePresets.TYPES.Length - 1, CablePresets.FindMatchingType(s));
            Assert.IsTrue(CablePresets.Matches(s, CablePresets.TYPES.Length - 1));

            // ほかの種類に替えると、回転はふつうの端子のはじめの値（0）に戻る
            CablePresets.Find("hdmi").Apply(s);
            Assert.AreEqual(0f, s.startConnectorRoll);
            // ふつうの端子どうしの替えでは、回転に触らない（今までどおり）
            s.startConnectorRoll = 30f;
            CablePresets.Find("usb-c").Apply(s);
            Assert.AreEqual(30f, s.startConnectorRoll);

            // 前からある名前の先頭での呼び方は、前と同じ種類を返す
            Assert.AreEqual("dc-adapter", CablePresets.Find("AC アダプター").id);
        }

        [Test]
        public void Connector_NameAndNumber()
        {
            Assert.AreEqual(27, (int)TYPE);
            Assert.AreEqual("AC アダプター（コンセントに挿す本体）", CableConnectorBuilder.SourceName(TYPE));
            Assert.IsTrue(CableConnectorBuilder.IsLShaped(TYPE));
            Assert.IsTrue(CableConnectorBuilder.LExitFollowsPort(TYPE));
            Assert.IsFalse(CableConnectorBuilder.LExitFollowsPort(CableConnectorType.DcPlugL));
            Assert.That(CableConnectorBuilder.GetSeatLength(TYPE, 1f, 0.00175f), Is.EqualTo(0.021f).Within(1e-6f));
        }

        [Test]
        public void Port_ForPowerPlugs_AcceptsTheAdapter()
        {
            var outlet = new GameObject("Port_Outlet [電源プラグ]");
            try
            {
                CableConnectorType expected;
                string label;
                Assert.IsFalse(CablePort.Mismatch(outlet.transform, TYPE, out expected, out label));
                Assert.IsTrue(CablePort.Mismatch(outlet.transform, CableConnectorType.DcPlug, out expected, out label));
                Assert.AreEqual(CableConnectorType.AcPlug2P, expected, "合わないときに勧める端子は、今までどおり");
            }
            finally
            {
                Object.DestroyImmediate(outlet);
            }
        }

        [Test]
        public void PluggedIntoAWallOutlet_CordLeavesDownward()
        {
            // 壁のコンセント：手前（-Z）を向き、上はワールドの上
            var outlet = new GameObject("Port_Wall [電源プラグ]");
            outlet.transform.position = new Vector3(50f, 0.3f, 50f);
            outlet.transform.rotation = Quaternion.LookRotation(Vector3.back, Vector3.up);
            CableData data = CreateData(outlet.transform.position, new Vector3(50.8f, 0.002f, 49.5f), 1.4f);
            Mesh mesh = null;
            try
            {
                data.settings.startConnectorRoll = 40f;
                Assert.IsTrue(CableAutoRouter.ApplyTerminal(data, true, outlet.transform));
                Vector3 axis = -outlet.transform.forward;
                Vector3 exit = CableConnectorBuilder.LExitDirection(axis, data.settings.startConnectorRoll);
                Assert.That(Vector3.Angle(exit, Vector3.down), Is.LessThan(0.1f), "コードはコンセントの下へ出る");
                Assert.IsFalse(CableAutoRouter.ApplyTerminal(data, true, outlet.transform), "合わせたあとは、変わらない");

                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                CableMeshStats stats;
                mesh = CablePipeline.BuildMesh(data, null, false, out stats);
                Assert.AreEqual(2, stats.connectorCount);
                AssertFacesOutward(mesh);

                // 本体のまわり（コンセントから 10 cm 以内）の頂点だけを見る
                Vector3 port = outlet.transform.position;
                float into = float.MinValue, outOf = float.MinValue, below = float.MinValue, above = float.MinValue, side = 0f;
                foreach (Vector3 v in ConnectorVertices(mesh))
                {
                    Vector3 d = v - port;
                    if (d.magnitude > 0.1f) continue;
                    into = Mathf.Max(into, Vector3.Dot(d, axis));
                    outOf = Mathf.Max(outOf, -Vector3.Dot(d, axis));
                    below = Mathf.Max(below, -d.y);
                    above = Mathf.Max(above, d.y);
                    side = Mathf.Max(side, Mathf.Abs(d.x));
                }
                Assert.That(into, Is.EqualTo(0.017f).Within(0.001f), "刃が、コンセントの中へ 17 mm 入る");
                Assert.That(outOf, Is.EqualTo(0.026f).Within(0.001f), "箱の奥行きは 26 mm");
                Assert.That(side, Is.EqualTo(0.020f).Within(0.001f), "箱の幅は 40 mm");
                Assert.That(above, Is.EqualTo(0.018f).Within(0.001f), "刃は箱の上寄り");
                Assert.That(below, Is.GreaterThan(0.034f), "箱は下へ長く、その下にブッシュが出る");

                // ケーブルは、箱の下から出てから曲がる
                float arm = CableConnectorBuilder.GetLArmLength(TYPE, 1f, data.settings.WireRadius);
                Vector3 corner = port - axis * CableConnectorBuilder.GetSeatLength(TYPE, 1f, data.settings.WireRadius);
                bool found = false;
                foreach (Vector3 p in data.positions)
                {
                    Vector3 d = p - corner;
                    float along = Vector3.Dot(d, Vector3.down);
                    if (along > arm * 0.9f && (d - Vector3.down * along).magnitude < 0.002f) found = true;
                }
                Assert.IsTrue(found, "箱の下の線の上に、ケーブルの点がない");
            }
            finally
            {
                if (mesh != null) Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(data);
                Object.DestroyImmediate(outlet);
            }
        }

        [Test]
        public void Brick_HasAnInletForThePowerCable_AndAnOutletForTheDcCord()
        {
            CableProps.Entry entry = System.Array.Find(CableProps.ENTRIES, e => e.prefab == "AcAdapterBrick");
            Assert.AreEqual("AcAdapterBrick", CableProps.ENTRIES[CableProps.ENTRIES.Length - 1].prefab, "新しい小物は最後に足す");
            GameObject brick = CableProps.Place(entry, new Vector3(54f, 0f, 54f), CableMaterialKind.Standard);
            CableData power = null, cord = null;
            try
            {
                Assert.IsNotNull(brick);
                Physics.SyncTransforms();
                Transform ac = brick.transform.Find("Port_AC [IEC C13]");
                Transform dc = brick.transform.Find("Port_DC");
                Assert.IsNotNull(ac);
                Assert.IsNotNull(dc);
                // 両端から、箱の外へ向かって出る。箱は床の上（底が y = 0）
                Assert.That(Vector3.Angle(ac.forward, Vector3.left), Is.LessThan(0.1f));
                Assert.That(Vector3.Angle(dc.forward, Vector3.right), Is.LessThan(0.1f));
                Bounds bounds = brick.GetComponent<MeshRenderer>().bounds;
                Assert.That(bounds.min.y, Is.EqualTo(0f).Within(1e-4f));
                Assert.That(bounds.size.x, Is.EqualTo(0.124f).Within(0.002f), "箱 110 mm ＋ ブッシュ 14 mm");
                Assert.That(Mathf.Abs(ac.position.x - bounds.min.x), Is.LessThan(0.001f), "AC の口は、箱の端の面");
                Assert.That(Mathf.Abs(dc.position.x - bounds.max.x), Is.LessThan(0.001f), "DC の口は、ブッシュの先");

                // AC の口には IEC C13 が合う。DC の口は、何も決めていない
                CableConnectorType expected;
                string label;
                Assert.IsFalse(CablePort.Mismatch(ac, CableConnectorType.IecC13, out expected, out label));
                Assert.IsTrue(CablePort.Mismatch(ac, CableConnectorType.Hdmi, out expected, out label));
                Assert.AreEqual(CableConnectorType.IecC13, expected);
                Assert.IsFalse(CablePort.Mismatch(dc, CableConnectorType.Hdmi, out expected, out label));

                // いまある 2 つのプリセットで、コンセント → 箱 → 機材 とつなげる
                power = ScriptableObject.CreateInstance<CableData>();
                CablePresets.Find("power-standard").Apply(power.settings);
                power.settings.cableLength = 1.2f;
                power.settings.useFloorPlane = true;
                power.EnsureEndpoints(new Vector3(53.2f, power.settings.Radius, 54.3f), ac.position);
                Assert.IsTrue(CableAutoRouter.ApplyTerminal(power, false, ac));
                string message;
                Assert.IsTrue(CablePipeline.Generate(power, out message), message);
                Assert.That(Vector3.Distance(power.positions[power.positions.Length - 1], ac.position), Is.LessThan(1e-4f));

                cord = ScriptableObject.CreateInstance<CableData>();
                CablePresets.Find("dc-adapter").Apply(cord.settings);
                cord.settings.cableLength = 1.2f;
                cord.settings.useFloorPlane = true;
                cord.EnsureEndpoints(dc.position, new Vector3(54.9f, cord.settings.Radius, 54.2f));
                Assert.IsTrue(CableAutoRouter.ApplyTerminal(cord, true, dc));
                Assert.IsTrue(CablePipeline.Generate(cord, out message), message);
                Assert.That(Vector3.Distance(cord.positions[0], dc.position), Is.LessThan(1e-4f));
                Assert.That(Vector3.Dot((cord.positions[1] - cord.positions[0]).normalized, Vector3.right), Is.GreaterThan(0.99f), "コードは、ブッシュの先からまっすぐ出る");
            }
            finally
            {
                if (power != null) Object.DestroyImmediate(power);
                if (cord != null) Object.DestroyImmediate(cord);
                if (brick != null) Object.DestroyImmediate(brick);
            }
        }

        [Test]
        public void LyingOnTheFloor_BladesPointUp_AndTheBoxStaysOnTheFloor()
        {
            CableData data = CreateData(new Vector3(52f, 0.00175f, 52f), new Vector3(52.8f, 0.00175f, 52f), 1.2f);
            Mesh mesh = null;
            try
            {
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                Assert.IsFalse(data.controlPoints[0].useDirection);
                CableMeshStats stats;
                mesh = CablePipeline.BuildMesh(data, null, false, out stats);
                AssertFacesOutward(mesh);
                Vector3 start = data.controlPoints[0].position;
                float top = float.MinValue, bottom = float.MaxValue;
                foreach (Vector3 v in ConnectorVertices(mesh))
                {
                    if ((v - start).magnitude > 0.1f) continue;
                    top = Mathf.Max(top, v.y);
                    bottom = Mathf.Min(bottom, v.y);
                }
                Assert.That(top, Is.GreaterThan(0.035f), "刃が上を向く（箱 26 mm ＋ 刃 17 mm）");
                Assert.That(bottom, Is.GreaterThan(-0.004f), "箱は床に沈まない（コードの太さぶんだけ）");
            }
            finally
            {
                if (mesh != null) Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(data);
            }
        }
    }
}
#endif
