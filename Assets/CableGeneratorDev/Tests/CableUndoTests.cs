#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 操作ごとの Undo を記録と比べる（Golden/undo.txt）。
    /// 見るのは、Undo の名前・その操作で変わる項目・1 回の Undo で戻らない項目。
    /// 中身を移すリファクタリングで、Undo の単位や戻る範囲が変わっていないことを確かめるためのもの。
    /// 記録し直すときは CABLE_GOLDEN_RECORD=1 を付けて回す（差分を見てからコミットする）。
    /// </summary>
    public class CableUndoTests
    {
        private const string TEMP_FOLDER = "Assets/__CableUndoTestTemp";
        private const string GOLDEN_FILE = "Golden/undo.txt";
        private const string NO_RECORD = "(記録なし)";

        private static readonly Vector3 START = new Vector3(40f, 0.3f, 40f);
        private static readonly Vector3 END = new Vector3(41.5f, 0.3f, 40f);

        private static readonly Dictionary<string, string> recorded = new Dictionary<string, string>();
        private static Dictionary<string, string> golden;

        private CableWindowDriver driver;
        private GameObject root;
        private Transform portA;
        private Transform portB;
        private GameObject marker;
        private readonly List<GameObject> made = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("__CableUndoTestRoot");
            portA = new GameObject("PortA").transform;
            portB = new GameObject("PortB").transform;
            portA.SetParent(root.transform);
            portB.SetParent(root.transform);
            portA.position = START;
            portA.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            portB.position = END;
            portB.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
            marker = new GameObject("__CableUndoTestMarker");
            driver = new CableWindowDriver();
        }

        [TearDown]
        public void TearDown()
        {
            if (driver != null) driver.Dispose();
            driver = null;
            foreach (GameObject go in made) if (go != null) UnityEngine.Object.DestroyImmediate(go);
            made.Clear();
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            if (marker != null) UnityEngine.Object.DestroyImmediate(marker);
            if (AssetDatabase.IsValidFolder(TEMP_FOLDER)) AssetDatabase.DeleteAsset(TEMP_FOLDER);
        }

        [OneTimeTearDown]
        public void WriteGolden()
        {
            if (!CableGolden.Recording || recorded.Count == 0) return;
            var all = new Dictionary<string, string>(Load());
            foreach (var pair in recorded) all[pair.Key] = pair.Value;
            var keys = new List<string>(all.Keys);
            keys.Sort(StringComparer.Ordinal);
            var text = new StringBuilder();
            foreach (string key in keys) text.Append(key).Append('\t').Append(all[key]).Append('\n');
            string path = CableGolden.TestsFolder + "/" + GOLDEN_FILE;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
            golden = null;
        }

        // ---- ウィンドウの操作 ----

        [Test]
        public void NewCable()
        {
            MakeFreeCable();
            Check("window/New Cable", () => driver.StartNew());
        }

        [Test]
        public void LoadCable()
        {
            GameObject cable = BakeLinked("UndoLoad");
            MakeFreeCable();
            Check("window/Load Cable", () => driver.LoadSelected(cable));
        }

        [Test]
        public void SetTerminal()
        {
            MakeFreeCable();
            Check("window/Set Cable Terminal（つなぐ）", () => driver.SetTerminal(true, portA), portA);
        }

        [Test]
        public void ClearTerminal()
        {
            MakeLinkedCable();
            Check("window/Set Cable Terminal（外す）", () => driver.SetTerminal(false, null), portB);
        }

        [Test]
        public void SwapEnds()
        {
            MakeLinkedCable();
            Check("window/Swap Cable Ends", () => driver.SwapEnds(), portA, portB);
        }

        [Test]
        public void AlignEnd_MovesTheCable()
        {
            LoadWithMovedPort();
            Check("window/Align Cable End（ケーブルを寄せる）", () => driver.ResolveHeldEnd(false, false), portA, portB);
        }

        [Test]
        public void AlignEnd_MovesTheTerminal()
        {
            LoadWithMovedPort();
            Check("window/Align Cable End（つなぐ先を寄せる）", () => driver.ResolveHeldEnd(false, true), portA, portB);
        }

        [Test]
        public void Generate()
        {
            MakeFreeCable();
            driver.Working.ClearShape();
            Check("window/Generate Cable", () => driver.Generate(true));
        }

        [Test]
        public void ResetShape()
        {
            MakeFreeCable();
            // なじませたあとの形の代わりに、形を少しずらしておく
            Vector3[] positions = driver.Working.positions;
            for (int i = 1; i < positions.Length - 1; i++) positions[i] += Vector3.up * 0.05f;
            Check("window/Reset Cable", () => driver.ResetShape());
        }

        [Test]
        public void Simulate()
        {
            MakeFreeCable();
            // 計算を進めずに止めるので、変わる項目は無い（Undo の名前だけを見る）
            Check("window/Simulate Cable", () => driver.StartAndStopSimulation());
        }

        [Test]
        public void Randomize()
        {
            MakeFreeCable();
            Check("window/Randomize Cable", () => driver.Randomize());
        }

        [Test]
        public void PrepareRecord()
        {
            MakeLinkedCable();
            driver.Working.autoRouted = true;
            driver.Working.routeJson = "{}";
            Check("window/Bake Cable（保存の前の記録）", () => driver.PrepareRecord());
        }

        [Test]
        public void EditPoint()
        {
            MakeFreeCable();
            Check("window/Edit（設定や点を書き換える操作の共通の形）", () =>
            {
                driver.Edit("Edit Cable Point", () => driver.Working.controlPoints[1].position += Vector3.forward * 0.2f);
                driver.ControlPointsChanged();
            });
        }

        // ---- Scene ビューの操作 ----

        [Test]
        public void MovePoint_Free()
        {
            MakeFreeCable();
            Check("scene/Move Cable Point（つないでいない端）", () => driver.MovePoint(1, END + Vector3.forward * 0.3f));
        }

        [Test]
        public void MovePoint_Linked()
        {
            MakeLinkedCable();
            // ウィンドウが Scene ビューの描画のたびに渡している値を、同じように渡す
            driver.Handles.startLocked = true;
            driver.Handles.endLocked = true;
            driver.Handles.LockedEndMoved = isStart => { };
            Check("scene/Move Cable Point（つないだ端）", () => driver.MovePoint(1, END + Vector3.forward * 0.3f), portA, portB);
        }

        // ---- コードにある Undo の名前 ----

        [Test]
        public void UndoNames_InTheSource_AreTheSame()
        {
            // 画面の中やマウスの操作の中にあって、テストから呼べない所も含めて、Undo の名前と数が変わっていないこと
            var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var undo = new Regex(@"Undo\.(RecordObjects?|RegisterCompleteObjectUndo|RegisterCreatedObjectUndo|DestroyObjectImmediate|AddComponent|SetTransformParent|RegisterFullObjectHierarchyUndo)\b[^;]*?(?:""([^""]*)"")?\s*\)\s*;");
            var edit = new Regex(@"\bEdit\(\s*""([^""]+)""");
            string folder = CableTextCatalog.EditorFolder();
            foreach (string path in Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories))
            {
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string code = line.Trim();
                    if (code.StartsWith("//") || code.StartsWith("///")) continue;
                    foreach (Match m in undo.Matches(code)) Count(counts, m.Groups[1].Value + ":" + (m.Groups[2].Success ? m.Groups[2].Value : "(変数)"));
                    foreach (Match m in edit.Matches(code)) Count(counts, "Edit:" + m.Groups[1].Value);
                }
            }
            Assert.Greater(counts.Count, 30, "Undo の呼び出しを拾えていない");
            foreach (var pair in counts) Compare("source/" + pair.Key, pair.Value.ToString());
            if (CableGolden.Recording) return;
            foreach (string key in Load().Keys)
            {
                if (key.StartsWith("source/")) Assert.IsTrue(counts.ContainsKey(key.Substring("source/".Length)), "コードから無くなった Undo: " + key);
            }
        }

        private static void Count(SortedDictionary<string, int> counts, string key)
        {
            int n;
            counts.TryGetValue(key, out n);
            counts[key] = n + 1;
        }

        // ---- 場面 ----

        /// <summary>つなぐ先なしで、始点と終点を置いて形を作ったところ</summary>
        private void MakeFreeCable()
        {
            driver.StartNew();
            driver.PlaceEnds(START, END);
            Assert.IsTrue(driver.Working.HasShape, "場面の前提：形ができている");
        }

        /// <summary>両端を差し込み口につないで、形を作ったところ</summary>
        private void MakeLinkedCable()
        {
            driver.StartNew();
            driver.SetTerminal(true, portA);
            driver.SetTerminal(false, portB);
            Assert.IsTrue(driver.Working.HasShape, "場面の前提：形ができている");
            Assert.AreSame(portA, driver.StartTerminal);
            Assert.AreSame(portB, driver.EndTerminal);
        }

        /// <summary>両端をつないだケーブルを保存して、最初の画面に戻る</summary>
        private GameObject BakeLinked(string name)
        {
            MakeLinkedCable();
            driver.PrepareRecord();
            CableData asset;
            GameObject cable = CableAssetBaker.BakeNew(driver.Working, TEMP_FOLDER, name, out asset);
            Assert.IsNotNull(cable, "場面の前提：保存できる");
            made.Add(cable);
            driver.ExitToIdle();
            return cable;
        }

        /// <summary>保存したあとで終点の差し込み口を動かし、編集で開いたところ（終点が離れている）</summary>
        private void LoadWithMovedPort()
        {
            GameObject cable = BakeLinked("UndoAlign");
            portB.position += new Vector3(0.4f, 0f, 0.3f);
            driver.LoadSelected(cable);
            Assert.IsTrue(driver.HoldEnd, "場面の前提：終点が離れている扱いになる");
        }

        // ---- 比べる ----

        private void Check(string key, Action act, params Transform[] watched)
        {
            // 操作が何も記録しなかったときに分かるよう、先に目印の記録を 1 つ作っておく
            Undo.RecordObject(marker, NO_RECORD);
            marker.name += "_";
            Undo.FlushUndoRecordObjects();
            Undo.IncrementCurrentGroup();
            Dictionary<string, string> before = driver.Snapshot(watched);
            act();
            Undo.FlushUndoRecordObjects();
            string name = Undo.GetCurrentGroupName();
            Dictionary<string, string> after = driver.Snapshot(watched);
            if (name != NO_RECORD) Undo.PerformUndo();
            Dictionary<string, string> undone = driver.Snapshot(watched);
            Compare(key, "名前=" + name + "｜変わる=" + CableWindowDriver.Differences(before, after) +
                         "｜1 回の Undo で戻らない=" + CableWindowDriver.Differences(before, undone));
        }

        private static void Compare(string key, string actual)
        {
            if (CableGolden.Recording)
            {
                recorded[key] = actual;
                return;
            }
            string expected;
            Assert.IsTrue(Load().TryGetValue(key, out expected), "記録が無い: " + key + "（CABLE_GOLDEN_RECORD=1 で記録する）");
            Assert.AreEqual(expected, actual, "記録と違う: " + key);
        }

        private static Dictionary<string, string> Load()
        {
            if (golden != null) return golden;
            golden = new Dictionary<string, string>();
            string path = CableGolden.TestsFolder + "/" + GOLDEN_FILE;
            if (!File.Exists(path)) return golden;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                int tab = line.IndexOf('\t');
                if (tab > 0) golden[line.Substring(0, tab)] = line.Substring(tab + 1);
            }
            return golden;
        }
    }
}
#endif
