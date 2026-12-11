using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace TokageWorks.Tests
{
    /// <summary>つなぐ先を作ることと、名前の [ ] から合う端子を読むこと</summary>
    public class CablePortTests
    {
        private static bool Expected(string name, List<CableConnectorType> into, out string label)
        {
            var go = new GameObject(name);
            try
            {
                return CablePort.TryExpected(go.transform, into, out label);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Port_Name_TellsExpectedConnector()
        {
            var types = new List<CableConnectorType>();
            string label;
            Assert.IsTrue(Expected("Port [HDMI]", types, out label));
            CollectionAssert.AreEqual(new[] { CableConnectorType.Hdmi }, types);
            Assert.AreEqual("HDMI", label);

            Assert.IsTrue(Expected("Port [hdmi] (1)", types, out label), "大文字小文字と、Unity が付ける (1) は気にしない");
            Assert.IsTrue(Expected("Port_In [RCA, フォーン]", types, out label));
            CollectionAssert.AreEquivalent(new[] { CableConnectorType.Rca, CableConnectorType.Phone }, types);
            Assert.AreEqual("RCA・フォーン", label);

            Assert.IsTrue(Expected("Port [XlrMale]", types, out label), "スクリプトで使う名前でも合う");
            CollectionAssert.AreEqual(new[] { CableConnectorType.XlrMale }, types);
            Assert.IsTrue(Expected("Port [USB Type-C]", types, out label), "端子の欄に出る名前でも合う");
            CollectionAssert.AreEqual(new[] { CableConnectorType.UsbC }, types);

            Assert.IsFalse(Expected("Port_Power", types, out label), "[ ] が無ければ、何をつないでもよい");
            Assert.IsFalse(Expected("Port_HDMI", types, out label), "名前から推測はしない");
            Assert.IsFalse(Expected("Port [なにか]", types, out label), "知らない名前は、決まっていないのと同じ");
            Assert.AreEqual(0, types.Count);
        }

        [Test]
        public void Port_Mismatch_OnlyWhenConnectorDiffers()
        {
            var go = new GameObject("Port [ミニプラグ]");
            try
            {
                CableConnectorType expected;
                string label;
                Assert.IsFalse(CablePort.Mismatch(go.transform, CableConnectorType.MiniPhone, out expected, out label));
                Assert.IsFalse(CablePort.Mismatch(go.transform, CableConnectorType.MiniPhoneL, out expected, out label), "L字も同じ差し込み口に挿せる");
                Assert.IsTrue(CablePort.Mismatch(go.transform, CableConnectorType.Rca, out expected, out label));
                Assert.AreEqual(CableConnectorType.MiniPhone, expected);
                Assert.IsTrue(CablePort.Mismatch(go.transform, CableConnectorType.None, out expected, out label));
                go.name = "Port";
                Assert.IsFalse(CablePort.Mismatch(go.transform, CableConnectorType.Rca, out expected, out label));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Port_NameFor_IsReadBack_ForEveryConnector()
        {
            var types = new List<CableConnectorType>();
            foreach (CableConnectorType type in System.Enum.GetValues(typeof(CableConnectorType)))
            {
                if (type == CableConnectorType.None || type == CableConnectorType.Custom)
                {
                    Assert.AreEqual(CablePort.NAME, CablePort.NameFor(type));
                    continue;
                }
                string label;
                Assert.IsTrue(Expected(CablePort.NameFor(type), types, out label), type.ToString());
                CollectionAssert.Contains(types, type, type.ToString());
            }
        }

        [Test]
        public void Port_Create_MakesEmptyChild_FacingOutward()
        {
            var device = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                device.name = "MyMixer";
                device.transform.position = new Vector3(60f, 1f, 60f);
                Physics.SyncTransforms();
                var settings = new CableSettings();
                Vector3 point = new Vector3(60f, 1f, 60.5f);
                Transform owner = CablePort.FindOwner(point, Vector3.forward, settings);
                Assert.AreEqual(device.transform, owner, "端を置いた面の持ち主が親になる");
                Assert.IsNull(CablePort.FindOwner(point + Vector3.forward * 2f, Vector3.forward, settings));

                Transform port = CablePort.Create(owner, point, Vector3.forward, CableConnectorType.Hdmi);
                Assert.AreEqual("Port_MyMixer [HDMI]", port.name);
                Assert.AreEqual(device.transform, port.parent);
                Assert.Less((port.position - point).magnitude, 1e-5f);
                Assert.Less(Vector3.Angle(port.forward, Vector3.forward), 0.01f, "+Z がケーブルの出る向き");
                Assert.Less(Vector3.Angle(port.up, Vector3.up), 0.01f, "+Y が上");
                Assert.AreEqual(1, port.GetComponents<Component>().Length, "Transform だけ（ツールがつなぐ先として見つけられる形）");
                Assert.AreEqual(0, port.childCount);

                Transform second = CablePort.Create(owner, point + Vector3.right * 0.1f, Vector3.forward, CableConnectorType.Hdmi);
                Assert.AreNotEqual(port.name, second.name, "つなぐ先は階層のパスで覚えるので、同じ名前を並べない");
                CableConnectorType expected;
                string label;
                Assert.IsTrue(CablePort.Mismatch(second, CableConnectorType.Rca, out expected, out label));
                Assert.AreEqual(CableConnectorType.Hdmi, expected);

                Transform top = CablePort.Create(owner, new Vector3(60f, 1.5f, 60f), Vector3.up, CableConnectorType.None);
                Assert.AreEqual("Port_MyMixer", top.name);
                Assert.Less(Vector3.Angle(top.forward, Vector3.up), 0.01f, "上向きの面でも、+Z が面から出る向き");
            }
            finally
            {
                Object.DestroyImmediate(device);
            }
        }

        [Test]
        public void Port_BundledOutlet_ExpectsPowerPlug()
        {
            GameObject strip = CableProps.Place(CableProps.ENTRIES[0], new Vector3(70f, 0f, 70f), CableMaterialKind.Standard);
            Assert.IsNotNull(strip);
            try
            {
                Transform outlet = null;
                Transform cord = null;
                foreach (Transform t in strip.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "Port_Outlet1") outlet = t;
                    if (t.name == "Port_Cord") cord = t;
                }
                Assert.IsNotNull(outlet);
                Assert.IsNotNull(cord);
                CableConnectorType expected;
                string label;
                Assert.IsFalse(CablePort.Mismatch(outlet, CableConnectorType.AcPlug2P, out expected, out label));
                Assert.IsFalse(CablePort.Mismatch(outlet, CableConnectorType.AcPlug2PE, out expected, out label));
                Assert.IsTrue(CablePort.Mismatch(outlet, CableConnectorType.Hdmi, out expected, out label));
                Assert.AreEqual("電源プラグ", label);
                Assert.IsFalse(CablePort.Mismatch(cord, CableConnectorType.Hdmi, out expected, out label), "コードの根元は、何も決めていない");
            }
            finally
            {
                Object.DestroyImmediate(strip);
            }
        }
    }
}
