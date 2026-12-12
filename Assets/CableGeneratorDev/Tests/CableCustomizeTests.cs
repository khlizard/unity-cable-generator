using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TokageWorks.Tests
{
    /// <summary>カスタマイズのウィンドウが使う処理：差し込み口の一覧、名前と合う端子の変更、向き、端子の定義の一覧</summary>
    public class CableCustomizeTests
    {
        private const string TEMP_FOLDER = "Assets/__CableGeneratorTestTemp";

        [Test]
        public void Home_ListIsRebuilt_WhenTheSelectedObjectStopsMoving()
        {
            // 最初の画面を開いたまま機材を動かすと、動かし終えたときに一覧（「端が ○ cm 離れている」）を作り直す
            var device = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var window = ScriptableObject.CreateInstance<CableGeneratorWindow>();
            Object before = Selection.activeObject;
            try
            {
                const System.Reflection.BindingFlags FLAGS = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                System.Reflection.MethodInfo watch = typeof(CableGeneratorWindow).GetMethod("WatchSelectionForHome", FLAGS);
                System.Reflection.FieldInfo dirty = typeof(CableGeneratorWindow).GetField("homeDirty", FLAGS);
                Assert.IsNotNull(watch);
                Assert.IsNotNull(dirty);
                Selection.activeTransform = device.transform;
                watch.Invoke(window, null);
                dirty.SetValue(window, false);
                watch.Invoke(window, null);
                Assert.IsFalse((bool)dirty.GetValue(window), "選んだだけでは作り直さない");
                device.transform.position += new Vector3(0.2f, 0f, 0f);
                watch.Invoke(window, null);
                Assert.IsFalse((bool)dirty.GetValue(window), "動かしている間は作り直さない");
                watch.Invoke(window, null);
                Assert.IsTrue((bool)dirty.GetValue(window), "動かし終えたら作り直す");
                dirty.SetValue(window, false);
                watch.Invoke(window, null);
                Assert.IsFalse((bool)dirty.GetValue(window), "止まっている間は作り直さない");
            }
            finally
            {
                Selection.activeObject = before;
                Object.DestroyImmediate(window);
                Object.DestroyImmediate(device);
            }
        }

        [Test]
        public void Port_FindInScene_ListsEmptyObjectsNamedPort_Only()
        {
            var device = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                device.name = "ListMixer";
                device.transform.position = new Vector3(80f, 1f, 80f);
                Transform port = CablePort.Create(device.transform, new Vector3(80f, 1f, 80.5f), Vector3.forward, CableConnectorType.Hdmi);
                var other = new GameObject("Pivot");
                other.transform.SetParent(device.transform, false);
                var withCollider = new GameObject("Port_Box");
                withCollider.transform.SetParent(device.transform, false);
                withCollider.AddComponent<BoxCollider>();
                var hidden = new GameObject("Port_Hidden");
                hidden.transform.SetParent(device.transform, false);
                hidden.SetActive(false);

                List<Transform> found = CablePort.FindInScene();
                Assert.Contains(port, found);
                Assert.IsFalse(found.Contains(other.transform), "名前が Port で始まらない空のオブジェクトは出さない");
                Assert.IsFalse(found.Contains(withCollider.transform), "Collider などが付いた物は、つなぐ先として見つからないので出さない");
                Assert.IsFalse(found.Contains(hidden.transform), "非アクティブの目印は、ケーブル生成ウィンドウが探さないので出さない");
                Assert.IsFalse(found.Contains(device.transform));
            }
            finally
            {
                Object.DestroyImmediate(device);
            }
        }

        [Test]
        public void Port_Orientation_UsesWorldUpOnWalls_AndTheViewOnTops()
        {
            Vector3 view = new Vector3(0.6f, -0.5f, 0.62f).normalized;
            Quaternion wall = CablePort.Orientation(Vector3.right, view);
            Assert.Less(Vector3.Angle(wall * Vector3.forward, Vector3.right), 0.01f);
            Assert.Less(Vector3.Angle(wall * Vector3.up, Vector3.up), 0.01f, "壁のような面では、端子の上が世界の上");

            Quaternion top = CablePort.Orientation(Vector3.up, view);
            Assert.Less(Vector3.Angle(top * Vector3.forward, Vector3.up), 0.01f, "上を向いた面では、+Z が真上");
            Vector3 away = new Vector3(view.x, 0f, view.z).normalized;
            Assert.Less(Vector3.Angle(top * Vector3.up, away), 0.01f, "端子の上は、Scene ビューで見て奥（水平）");

            // 少し傾いた上面（30 度）でも、見て奥のほうを上にする
            Vector3 tilted = Quaternion.AngleAxis(30f, Vector3.right) * Vector3.up;
            Quaternion slope = CablePort.Orientation(tilted, view);
            Assert.Less(Vector3.Angle(slope * Vector3.forward, tilted), 0.01f);
            Assert.Greater(Vector3.Dot(slope * Vector3.up, away), 0.7f);

            // 向きの手がかりが無いときは、前と同じ
            Assert.Less(Vector3.Angle(CablePort.Orientation(Vector3.up) * Vector3.up, Vector3.forward), 0.01f);
            Assert.Less(Vector3.Angle(CablePort.Orientation(tilted) * Vector3.up, Vector3.ProjectOnPlane(Vector3.up, tilted).normalized), 0.01f);
        }

        [Test]
        public void Port_Tags_RoundTrip()
        {
            foreach (string tag in CablePort.TagNames())
            {
                CableConnectorType type = CablePort.TypeOfTag(tag);
                Assert.AreNotEqual(CableConnectorType.None, type, tag);
                Assert.AreEqual(tag, CablePort.TagOf(type), "選んだ名前が、作った差し込み口の名前にそのまま入る");
            }
            Assert.AreEqual(CableConnectorType.None, CablePort.TypeOfTag(""));
            Assert.AreEqual("Port_Mixer", CablePort.BaseName("Port_Mixer [HDMI]"));
            Assert.AreEqual("HDMI", CablePort.TagText("Port_Mixer [HDMI]"));
            Assert.AreEqual("Port_Mixer", CablePort.BaseName("Port_Mixer"));
            Assert.AreEqual("", CablePort.TagText("Port_Mixer"));
            Assert.AreEqual("RCA, フォーン", CablePort.TagText("Port_In [RCA, フォーン]"));
        }

        [Test]
        public void Port_Rename_KeepsSavedCablesLinked_AndLeavesSimilarNamesAlone()
        {
            var device = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var data = ScriptableObject.CreateInstance<CableData>();
            GameObject cableA = null;
            GameObject cableB = null;
            try
            {
                device.name = "RenameMixer";
                device.transform.position = new Vector3(90f, 1f, 90f);
                Transform portA = CablePort.Create(device.transform, new Vector3(90f, 1f, 90.5f), Vector3.forward, CableConnectorType.None);
                Transform portB = CablePort.Create(device.transform, new Vector3(90.2f, 1f, 90.5f), Vector3.forward, CableConnectorType.None);
                Assert.AreEqual("Port_RenameMixer", portA.name);
                Assert.AreEqual("Port_RenameMixer (1)", portB.name);

                data.settings.environmentCollision = false;
                data.settings.useFloorPlane = true;
                data.EnsureEndpoints(new Vector3(90f, 1f, 90.5f), new Vector3(91f, 0.01f, 91f));
                data.autoLength = true;
                data.lengthSlack = 0.05f;
                data.ApplyAutoLength();
                string message;
                Assert.IsTrue(CablePipeline.Generate(data, out message), message);
                CableData assetA;
                CableData assetB;
                data.fromPath = CableAutoRouter.GetPath(portA);
                cableA = CableAssetBaker.BakeNew(data, TEMP_FOLDER, "TestRenameA", out assetA);
                data.fromPath = CableAutoRouter.GetPath(portB);
                cableB = CableAssetBaker.BakeNew(data, TEMP_FOLDER, "TestRenameB", out assetB);
                Assert.IsNotNull(cableA);
                Assert.IsNotNull(cableB);
                string pathB = assetB.fromPath;
                Assert.AreEqual(1, CablePort.CablesUsing(CableAutoRouter.GetPath(portA)).Count);

                // 合う端子を決める（名前に [HDMI] が付く）
                Assert.AreEqual(1, CablePort.SetExpected(portA, "HDMI"));
                Assert.AreEqual("Port_RenameMixer [HDMI]", portA.name);
                Assert.AreEqual(CableAutoRouter.GetPath(portA), assetA.fromPath, "名前を変えたつなぐ先を、ケーブルが見失った");
                Assert.AreEqual(portA, CableAutoRouter.FindByPath(assetA.fromPath));
                Assert.AreEqual(pathB, assetB.fromPath, "名前の頭が同じ別のつなぐ先（Port (1)）の記録まで書き換えた");

                // 名前を変える。[ ] は呼ぶ側が付け直す
                Assert.AreEqual(1, CablePort.Rename(portA, "Port_Power [HDMI]"));
                Assert.AreEqual(portA, CableAutoRouter.FindByPath(assetA.fromPath));
                CableConnectorType expected;
                string label;
                Assert.IsTrue(CablePort.Mismatch(portA, CableConnectorType.Rca, out expected, out label));

                // つないであるケーブルの端子が合う端子と違えば、名前で知らせる（端子の形は変えない）
                List<GameObject> wrong = CablePort.MismatchedCables(portA);
                Assert.AreEqual(1, wrong.Count, "HDMI のつなぐ先に、端子の違うケーブルがつないであるのに知らせない");
                Assert.AreEqual(cableA, wrong[0]);
                Assert.AreEqual(0, CablePort.MismatchedCables(portB).Count, "合う端子を決めていないつなぐ先で知らせた");
                StringAssert.Contains("合う端子を「HDMI」にしました", CableCustomizeWindow.TagChangedText("HDMI", 1, 1));
                StringAssert.Contains("端子の違うケーブルが 1 本あります", CableCustomizeWindow.TagChangedText("HDMI", 1, 1));
                StringAssert.Contains("どのケーブルの端子も合っています", CableCustomizeWindow.TagChangedText("HDMI", 1, 0));
                StringAssert.DoesNotContain("名前を", CableCustomizeWindow.TagChangedText(null, 1, 0));

                // メニューの項目は、書ける名前を 1 つも落とさず、分類を付けて出す
                var items = new List<string>();
                var tags = new List<string>();
                CablePort.TagMenu(items, tags);
                CollectionAssert.AreEquivalent(CablePort.TagNames(), tags);
                Assert.AreEqual("音響/RCA", items[tags.IndexOf("RCA")]);

                // 合う端子を外す
                Assert.AreEqual(1, CablePort.SetExpected(portA, null));
                Assert.AreEqual("Port_Power", portA.name);
                Assert.AreEqual(0, CablePort.MismatchedCables(portA).Count);
                Assert.AreEqual(portA, CableAutoRouter.FindByPath(assetA.fromPath));

                // 同じ親の下で、名前が重ならない
                CablePort.Rename(portB, "Port_Power");
                Assert.AreNotEqual(portA.name, portB.name, "つなぐ先は階層のパスで覚えるので、同じ名前を並べない");
                Assert.AreEqual(portB, CableAutoRouter.FindByPath(assetB.fromPath));
                Assert.AreEqual(portA, CableAutoRouter.FindByPath(assetA.fromPath));
            }
            finally
            {
                if (cableA != null) Object.DestroyImmediate(cableA);
                if (cableB != null) Object.DestroyImmediate(cableB);
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
                Object.DestroyImmediate(data);
                Object.DestroyImmediate(device);
            }
        }

        [Test]
        public void Port_BundledOutlet_NameIsFixed()
        {
            GameObject strip = CableProps.Place(CableProps.ENTRIES[0], new Vector3(95f, 0f, 95f), CableMaterialKind.Standard);
            Assert.IsNotNull(strip);
            var device = new GameObject("Plain");
            try
            {
                Transform outlet = null;
                foreach (Transform t in strip.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "Port_Outlet1") outlet = t;
                }
                Assert.IsNotNull(outlet);
                Assert.IsTrue(CablePort.IsNameFixed(outlet), "同梱の小物の差し込み口の名前は、前の版のまま保つ");
                Assert.IsTrue(CablePort.IsPort(outlet), "同梱の小物の差し込み口も一覧に出す");
                Transform mine = CablePort.Create(device.transform, Vector3.zero, Vector3.forward, CableConnectorType.None);
                Assert.IsFalse(CablePort.IsNameFixed(mine));
            }
            finally
            {
                Object.DestroyImmediate(strip);
                Object.DestroyImmediate(device);
            }
        }

        [Test]
        public void Window_PlaceAt_MakesPort_WithTheChosenConnector_AndListsIt()
        {
            var device = GameObject.CreatePrimitive(PrimitiveType.Cube);
            string keep = EditorPrefs.GetString("TokageWorks.CableCustomize.Tag", string.Empty);
            int keepTab = EditorPrefs.GetInt("TokageWorks.CableCustomize.Tab", 0);
            CableCustomizeWindow window = null;
            try
            {
                device.name = "WindowMixer";
                device.transform.position = new Vector3(100f, 1f, 100f);
                EditorPrefs.SetString("TokageWorks.CableCustomize.Tag", "HDMI");
                window = ScriptableObject.CreateInstance<CableCustomizeWindow>();
                Vector3 view = new Vector3(0f, -0.5f, 1f).normalized;
                Transform port = window.PlaceAt(device.transform, new Vector3(100f, 1.5f, 100f), Vector3.up, view);
                Assert.AreEqual("Port_WindowMixer [HDMI]", port.name);
                Assert.AreEqual(device.transform, port.parent);
                Assert.Less(Vector3.Angle(port.forward, Vector3.up), 0.01f);
                Assert.Less(Vector3.Angle(port.up, Vector3.forward), 0.01f, "上面では、端子の上が見て奥");
                Assert.AreEqual(1, port.GetComponents<Component>().Length);
                Assert.Contains(port, CablePort.FindInScene());
                // ケーブル生成ウィンドウが、クリックでつなぐ先として見つけられる
                Assert.AreEqual(port, CableSceneHandles.FindNearbyTerminal(device, new Vector3(100.01f, 1.5f, 100f), CableSceneHandles.TERMINAL_SNAP_DISTANCE));
            }
            finally
            {
                EditorPrefs.SetString("TokageWorks.CableCustomize.Tag", keep);
                EditorPrefs.SetInt("TokageWorks.CableCustomize.Tab", keepTab);
                if (window != null) Object.DestroyImmediate(window);
                Object.DestroyImmediate(device);
            }
        }

        [Test]
        public void Port_Name_UsesTheEquipment_WhenAPartIsClicked()
        {
            var speaker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var grille = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var group = new GameObject("Booth");
            var mixer = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                speaker.name = "NameSpeaker";
                grille.name = "Grille";
                grille.transform.SetParent(speaker.transform, false);
                mixer.name = "NameMixer";
                mixer.transform.SetParent(group.transform, false);
                Transform onPart = CablePort.Create(grille.transform, Vector3.zero, Vector3.forward, CableConnectorType.None);
                Assert.AreEqual("Port_NameSpeaker", onPart.name, "部品をクリックしても、名前は機材の名前にする");
                Assert.AreEqual(grille.transform, onPart.parent, "親は、クリックした物のまま（ケーブル生成ウィンドウが見つけられる所）");
                Transform inGroup = CablePort.Create(mixer.transform, Vector3.zero, Vector3.forward, CableConnectorType.None);
                Assert.AreEqual("Port_NameMixer", inGroup.name, "まとめるだけの親の名前は使わない");
            }
            finally
            {
                Object.DestroyImmediate(speaker);
                Object.DestroyImmediate(group);
            }
        }

        [Test]
        public void Port_Delete_LeavesTheCable_AndIsListedNoMore()
        {
            var device = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                device.name = "DeleteMixer";
                device.transform.position = new Vector3(110f, 1f, 110f);
                Transform port = CablePort.Create(device.transform, new Vector3(110f, 1f, 110.5f), Vector3.forward, CableConnectorType.None);
                Transform keep = CablePort.Create(device.transform, new Vector3(110.2f, 1f, 110.5f), Vector3.forward, CableConnectorType.None);
                CablePort.Delete(port);
                Assert.IsTrue(port == null, "消したつなぐ先が残っている");
                List<Transform> found = CablePort.FindInScene();
                Assert.Contains(keep, found);
                Assert.AreEqual(1, device.transform.childCount);
                CablePort.Delete(null);
            }
            finally
            {
                Object.DestroyImmediate(device);
            }
        }

        [Test]
        public void Window_DescribeUsers_NamesUpToThree()
        {
            var made = new List<GameObject>();
            try
            {
                Assert.AreEqual("なし", CableCustomizeWindow.DescribeUsers(made));
                Assert.AreEqual("なし", CableCustomizeWindow.DescribeUsers(null));
                for (int i = 1; i <= 5; i++) made.Add(new GameObject("Cable" + i));
                Assert.AreEqual("Cable1、Cable2", CableCustomizeWindow.DescribeUsers(made.GetRange(0, 2)));
                Assert.AreEqual("Cable1、Cable2、Cable3、ほか 2 本", CableCustomizeWindow.DescribeUsers(made));
            }
            finally
            {
                foreach (GameObject go in made) Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Window_Definition_DefaultPlace_IsOutsideThePackage()
        {
            Assert.IsTrue(CablePaths.CustomConnectorFolder.StartsWith("Assets/"), "更新で消えないよう、パッケージの外に作る");
            Assert.AreNotEqual(CablePaths.GeneratedConnectorFolder, CablePaths.CustomConnectorFolder, "ツールが作るテクスチャの場所と分ける");
            // フォルダが無くても作れる
            string folder = TEMP_FOLDER + "/Deep/Folder";
            try
            {
                CableConnectorDefinition made = CableCustomizeWindow.CreateDefinition(folder + "/Plug.asset");
                Assert.IsNotNull(made);
                Assert.AreEqual(folder + "/Plug.asset", AssetDatabase.GetAssetPath(made));
            }
            finally
            {
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
            }
        }

        [Test]
        public void Window_Definitions_AreCreatedAndListed()
        {
            try
            {
                if (!AssetDatabase.IsValidFolder(TEMP_FOLDER)) AssetDatabase.CreateFolder("Assets", "__CableGeneratorTestTemp");
                CableConnectorDefinition first = CableCustomizeWindow.CreateDefinition(TEMP_FOLDER + "/MyPlug.asset");
                CableConnectorDefinition second = CableCustomizeWindow.CreateDefinition(TEMP_FOLDER + "/MyPlug.asset");
                Assert.IsNotNull(first);
                Assert.AreNotEqual(AssetDatabase.GetAssetPath(first), AssetDatabase.GetAssetPath(second), "同じ名前で作っても、前の定義を上書きしない");
                List<CableConnectorDefinition> found = CableCustomizeWindow.FindDefinitions();
                Assert.Contains(first, found);
                Assert.Contains(second, found);
                Assert.IsFalse(first.IsUsable, "メッシュを入れるまでは使えない");
            }
            finally
            {
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
            }
        }

        // ケーブル用の Collider：Collider の無い物の子に、EditorOnly・Walkthrough の MeshCollider を作る。物そのものは変えない
        [Test]
        public void ProxyCollider_AddsAnEditorOnlyChild_AndLeavesTheObjectUntouched()
        {
            var desk = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var withCollider = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                desk.name = "Desk";
                desk.transform.position = new Vector3(50f, 0.7f, 50f);
                desk.transform.localScale = new Vector3(1.6f, 0.04f, 0.7f);
                Object.DestroyImmediate(desk.GetComponent<Collider>());
                withCollider.transform.SetParent(desk.transform, false);
                withCollider.transform.localPosition = new Vector3(3f, 0f, 0f);
                int mask = CableSettings.DEFAULT_COLLISION_MASK;
                Physics.SyncTransforms();
                Assert.IsNull(CableProxyCollider.WhyNotSolid(withCollider, mask), "Collider のある物");
                withCollider.GetComponent<Collider>().isTrigger = true;
                Assert.AreEqual("Collider が Trigger です", CableProxyCollider.WhyNotSolid(withCollider, mask));
                withCollider.GetComponent<Collider>().isTrigger = false;
                Assert.IsFalse(Physics.Raycast(new Vector3(50f, 2f, 50f), Vector3.down, 1.25f, mask), "付ける前は、天板に当たらない");

                int added = CableProxyCollider.Add(desk, mask);
                Assert.AreEqual(1, added, "Collider の無い天板にだけ付く（Collider のある子には付けない）");
                GameObject proxy = CableProxyCollider.FindProxy(desk);
                Assert.IsNotNull(proxy);
                Assert.AreEqual(CableProxyCollider.NAME, proxy.name);
                Assert.IsTrue(proxy.CompareTag("EditorOnly"), "ビルドに入らないよう EditorOnly");
                Assert.AreEqual(17, proxy.layer, "プレイヤーが通り抜ける Walkthrough");
                Assert.AreSame(desk.GetComponent<MeshFilter>().sharedMesh, proxy.GetComponent<MeshCollider>().sharedMesh);
                Assert.IsNull(desk.GetComponent<Collider>(), "物そのものには Collider を足さない");
                Assert.AreEqual(0, desk.layer, "物のレイヤーは変えない");
                Assert.IsTrue(desk.CompareTag("Untagged"), "物のタグは変えない");
                RaycastHit hit;
                Assert.IsTrue(Physics.Raycast(new Vector3(50f, 2f, 50f), Vector3.down, out hit, 1.5f, mask), "付けたあとは、天板に当たる");
                Assert.AreEqual(0.72f, hit.point.y, 0.001f);
                Assert.IsNull(CableProxyCollider.WhyNotSolid(desk, mask));

                Assert.AreEqual(0, CableProxyCollider.Add(desk, mask), "もう一度押しても、二重には付かない");
                Assert.AreEqual(1, CableProxyCollider.FindAll().Count);
                Assert.AreEqual(1, CableProxyCollider.Remove(desk));
                Assert.IsNull(CableProxyCollider.FindProxy(desk));
                // 衝突レイヤーに Walkthrough が無ければ、入っているレイヤーを使う
                Assert.AreEqual(11, CableProxyCollider.PickLayer(1 << 11 | 1 << 20));
            }
            finally
            {
                Object.DestroyImmediate(desk);
            }
        }

        [Test]
        public void MovingALinkedEnd_MovesOnlyTheCableEnd_NotThePort()
        {
            // つないだ端を矢印で動かしても、つなぐ先（差し込み口）は動かない。ウィンドウには「離れた」ことだけが伝わる
            var data = ScriptableObject.CreateInstance<CableData>();
            var equipment = new GameObject("TestEquipment");
            var port = new GameObject("TestPort");
            try
            {
                port.transform.SetParent(equipment.transform, false);
                port.transform.position = new Vector3(71f, 0.8f, 70f);
                data.controlPoints.Add(new CableControlPoint { position = new Vector3(70f, 0.8f, 70f) });
                data.controlPoints.Add(new CableControlPoint { position = port.transform.position });
                Assert.IsTrue(CableAutoRouter.MeasureEnd(data, false, port.transform).Matches);

                var handles = new CableSceneHandles { endLocked = true, endTerminal = port.transform };
                var told = new List<bool>();
                handles.LockedEndMoved = isStart => told.Add(isStart);
                Vector3 portBefore = port.transform.position;
                Vector3 equipmentBefore = equipment.transform.position;

                handles.MovePoint(data, 1, new Vector3(71.2f, 0.9f, 70.1f));

                Assert.AreEqual(new Vector3(71.2f, 0.9f, 70.1f), data.controlPoints[1].position, "ケーブルの端は動く");
                Assert.AreEqual(portBefore, port.transform.position, "つなぐ先は動かない");
                Assert.AreEqual(equipmentBefore, equipment.transform.position, "機材も動かない");
                Assert.AreEqual(1, told.Count, "ウィンドウに、離れたことを 1 回伝える");
                Assert.IsFalse(told[0], "終点の側");
                Assert.IsFalse(CableAutoRouter.MeasureEnd(data, false, port.transform).Matches, "端とつなぐ先は離れている");

                // つないでいない端（始点）を動かしても、何も伝えない
                handles.MovePoint(data, 0, new Vector3(70f, 0.8f, 70.3f));
                Assert.AreEqual(1, told.Count);
            }
            finally
            {
                Object.DestroyImmediate(port);
                Object.DestroyImmediate(equipment);
                Object.DestroyImmediate(data);
            }
        }

        [Test]
        public void PlacedProp_GetsACableCollider_AndTheFastenedSurfaceIsNamed()
        {
            // 「小物を置く」で置いた小物には、ケーブルが乗るようケーブル用の Collider が付く（プレハブそのものは変えない）
            GameObject strip = CableProps.Place(CableProps.ENTRIES[0], new Vector3(80f, 0f, 80f), CableMaterialKind.Standard);
            var desk = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                Assert.IsNotNull(strip);
                int proxies = 0;
                foreach (MeshCollider collider in strip.GetComponentsInChildren<MeshCollider>(true))
                {
                    Assert.IsTrue(CableProxyCollider.IsProxy(collider.gameObject));
                    Assert.AreEqual(CableProxyCollider.TAG, collider.gameObject.tag);
                    proxies++;
                }
                Assert.Greater(proxies, 0, "置いた小物に、ケーブル用の Collider が付く");
                Assert.IsNull(CableProxyCollider.WhyNotSolid(strip, CableSettings.DEFAULT_COLLISION_MASK), "ケーブルが当たる物になっている");
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CableProps.PrefabPath(CableProps.ENTRIES[0]));
                Assert.AreEqual(0, prefab.GetComponentsInChildren<Collider>(true).Length, "プレハブには入れない");

                // 区間の行に出す名前：留める点の下の物（ケーブル用の Collider なら、その持ち主）
                desk.name = "TestDeskTop";
                desk.transform.position = new Vector3(85f, 0.7f, 80f);
                desk.transform.localScale = new Vector3(1f, 0.04f, 1f);
                Object.DestroyImmediate(desk.GetComponent<Collider>());
                CableProxyCollider.Add(desk, CableSettings.DEFAULT_COLLISION_MASK);
                Physics.SyncTransforms();
                var settings = new CableSettings();
                var onDesk = new CableControlPoint { position = new Vector3(85f, 0.72f + settings.Radius, 80f), surfaceNormal = Vector3.up };
                Assert.AreEqual("TestDeskTop", CableProxyCollider.SurfaceName(onDesk, settings));
                var inAir = new CableControlPoint { position = new Vector3(85f, 3f, 80f), surfaceNormal = Vector3.up };
                Assert.IsNull(CableProxyCollider.SurfaceName(inAir, settings));
            }
            finally
            {
                Object.DestroyImmediate(strip);
                Object.DestroyImmediate(desk);
            }
        }
    }
}
