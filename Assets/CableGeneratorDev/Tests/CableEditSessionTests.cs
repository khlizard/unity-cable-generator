#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 編集の状態（CableEditSession）を、ウィンドウを開かずに直接呼ぶテスト。
    /// 新しく作る、やめる、保存する、編集で開く、上書きする、の流れと、ウィンドウへの合図を確かめる。
    /// </summary>
    public class CableEditSessionTests
    {
        private const string TEMP_FOLDER = "Assets/__CableSessionTestTemp";
        private const string BACKUP_FOLDER = "Temp/__CableSessionBackupTest";

        private static readonly Vector3 START = new Vector3(60f, 0.3f, 60f);
        private static readonly Vector3 END = new Vector3(61.5f, 0.3f, 60f);

        private CableEditSession session;
        private GameObject root;
        private Transform portA;
        private Transform portB;
        private readonly List<string> asked = new List<string>();
        private bool answer;

        [SetUp]
        public void SetUp()
        {
            CableBackup.RootFolder = BACKUP_FOLDER;
            root = new GameObject("__CableSessionTestRoot");
            portA = new GameObject("PortA").transform;
            portB = new GameObject("PortB").transform;
            portA.SetParent(root.transform);
            portB.SetParent(root.transform);
            portA.position = START;
            portA.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            portB.position = END;
            portB.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);

            session = ScriptableObject.CreateInstance<CableEditSession>();
            session.hideFlags = HideFlags.DontSave;
            session.EnsureWorking();
            // Scene ビューは無いので、何もしない既定のままつなぐ
            session.Attach(session.scene);
            session.bakeFolder = TEMP_FOLDER;
            asked.Clear();
            answer = true;
            session.confirm = (title, text, ok, cancel) =>
            {
                asked.Add(title);
                return answer;
            };
        }

        [TearDown]
        public void TearDown()
        {
            if (session != null)
            {
                session.ExitToIdle();
                session.Detach();
                if (session.working != null) Object.DestroyImmediate(session.working);
                Object.DestroyImmediate(session);
            }
            foreach (MeshFilter filter in Object.FindObjectsOfType<MeshFilter>())
            {
                CableData asset;
                if (CableAssetBaker.TryFindAsset(filter.gameObject, out asset) && AssetDatabase.GetAssetPath(asset).StartsWith(TEMP_FOLDER))
                {
                    Object.DestroyImmediate(filter.gameObject);
                }
            }
            if (root != null) Object.DestroyImmediate(root);
            if (AssetDatabase.IsValidFolder(TEMP_FOLDER)) AssetDatabase.DeleteAsset(TEMP_FOLDER);
            if (System.IO.Directory.Exists(BACKUP_FOLDER)) System.IO.Directory.Delete(BACKUP_FOLDER, true);
            CableBackup.RootFolder = null;
        }

        private void PlaceEnds()
        {
            session.working.controlPoints.Add(new CableControlPoint { position = START, pinned = true });
            session.working.controlPoints.Add(new CableControlPoint { position = END, pinned = true });
            session.OnControlPointsChanged();
        }

        private GameObject SaveLinked(string name)
        {
            session.StartNew();
            session.SetTerminal(true, portA);
            session.SetTerminal(false, portB);
            Assert.IsTrue(session.working.HasShape, "場面の前提：形ができている");
            session.bakeName = name;
            session.BakeNew();
            GameObject saved = GameObject.Find(name);
            Assert.IsNotNull(saved, "保存したケーブルがシーンに無い: " + session.message);
            return saved;
        }

        [Test]
        public void NewCable_IsMade_WithoutTheWindow()
        {
            session.StartNew();
            Assert.AreEqual(CableEditSession.Stage.New, session.stage);
            Assert.IsFalse(session.changed, "始めたばかりは、変更なし");
            PlaceEnds();
            Assert.IsTrue(session.working.HasShape, "両端を置いたら、形ができる");
            Assert.IsTrue(session.changed);
        }

        [Test]
        public void Cancel_AsksOnlyWhenSomethingChanged_AndKeepsEditingWhenDeclined()
        {
            session.StartNew();
            session.Cancel();
            Assert.AreEqual(0, asked.Count, "何も変えていなければ、聞かずに戻る");
            Assert.AreEqual(CableEditSession.Stage.Idle, session.stage);

            session.StartNew();
            PlaceEnds();
            answer = false;
            session.Cancel();
            Assert.AreEqual(1, asked.Count, "変えたものがあれば、捨ててよいか聞く");
            Assert.AreEqual(CableEditSession.Stage.New, session.stage, "「編集を続ける」なら、そのまま");
            Assert.AreEqual(2, session.working.controlPoints.Count);

            answer = true;
            session.Cancel();
            Assert.AreEqual(CableEditSession.Stage.Idle, session.stage);
            Assert.AreEqual(0, session.working.controlPoints.Count, "戻ったら、作業中の点は捨てる");
        }

        [Test]
        public void Save_Open_FollowThePort_Overwrite()
        {
            GameObject saved = SaveLinked("SessionSaved");
            Assert.AreEqual(CableEditSession.Stage.Idle, session.stage, "保存したら最初の画面に戻る");
            StringAssert.Contains("保存しました", session.message);

            session.LoadSelected(saved);
            Assert.AreEqual(CableEditSession.Stage.Edit, session.stage);
            Assert.AreSame(saved, session.editingObject);
            Assert.AreSame(portA, session.startTerminal, "保存した記録から、つなぐ先を見つける");
            Assert.AreSame(portB, session.endTerminal);
            Assert.IsFalse(session.holdStart || session.holdEnd, "動かしていないのに、端が離れている扱いになった");
            Assert.IsFalse(session.changed);

            // 編集中に差し込み口を動かすと、ケーブルの端がついていく
            portB.position += new Vector3(0.3f, 0f, 0.2f);
            session.Tick();
            List<CableControlPoint> cps = session.working.controlPoints;
            Assert.Less(Vector3.Distance(cps[cps.Count - 1].position, portB.position), 0.01f, "終点が差し込み口についていかない");
            Assert.IsTrue(session.changed);

            asked.Clear();
            session.BakeUpdate();
            Assert.Contains("上書き保存", asked, "上書きの前に確かめる");
            Assert.AreEqual(CableEditSession.Stage.Idle, session.stage);
            StringAssert.Contains("上書き保存しました", session.message);
            CableData asset;
            Assert.IsTrue(CableAssetBaker.TryFindAsset(saved, out asset));
            Vector3 savedEnd = saved.transform.TransformPoint(asset.controlPoints[asset.controlPoints.Count - 1].position);
            Assert.Less(Vector3.Distance(savedEnd, portB.position), 0.01f, "上書きした形の終点が、動かした差し込み口に無い");
        }

        [Test]
        public void Overwrite_IsNotDone_WhenDeclined()
        {
            GameObject saved = SaveLinked("SessionDeclined");
            session.LoadSelected(saved);
            session.Randomize();
            answer = false;
            session.BakeUpdate();
            Assert.AreEqual(CableEditSession.Stage.Edit, session.stage, "「やめる」なら、編集を続ける");
        }

        [Test]
        public void Window_IsToldToRedraw_AndToRebuildTheList()
        {
            int repaints = 0, homes = 0;
            session.RepaintRequested += () => repaints++;
            session.HomeChanged += () => homes++;
            session.StartNew();
            PlaceEnds();
            Assert.Greater(repaints, 0, "形が変わったら、描き直しを頼む");
            homes = 0;
            session.ExitToIdle();
            Assert.Greater(homes, 0, "最初の画面に戻ったら、一覧を作り直すよう頼む");
        }

        [Test]
        public void Window_KeepsTheSaveFolderAndFoldouts_WhenTheSessionIsGone()
        {
            // Unity を開き直すと、session（保存されない）は無くなり、ウィンドウの控えだけが残る。そこから前の設定を戻す
            const BindingFlags FLAGS = BindingFlags.Instance | BindingFlags.NonPublic;
            CableGeneratorWindow first = null, second = null;
            var leftovers = new List<Object>();
            try
            {
                first = ScriptableObject.CreateInstance<CableGeneratorWindow>();
                first.Session.bakeFolder = "Assets/MyCables";
                first.Session.autoGenerate = false;
                first.Session.showMesh = true;
                first.Session.typeIndex = 3;
                string json = EditorJsonUtility.ToJson(first);
                CableEditSession old = first.Session;
                Object.DestroyImmediate(first);
                first = null;
                Object.DestroyImmediate(old.working);
                Object.DestroyImmediate(old);

                second = ScriptableObject.CreateInstance<CableGeneratorWindow>();
                leftovers.Add(second.Session.working);
                leftovers.Add(second.Session);
                EditorJsonUtility.FromJsonOverwrite(json, second);
                Assert.IsTrue(second.Session == null, "場面の前提：前の session は、もう無い");
                typeof(CableGeneratorWindow).GetMethod("EnsureSession", FLAGS).Invoke(second, null);
                Assert.IsTrue(second.Session != null);
                leftovers.Add(second.Session);
                Assert.AreEqual("Assets/MyCables", second.Session.bakeFolder);
                Assert.IsFalse(second.Session.autoGenerate);
                Assert.IsTrue(second.Session.showMesh);
                Assert.AreEqual(3, second.Session.typeIndex);
            }
            finally
            {
                if (first != null) Object.DestroyImmediate(first);
                if (second != null) Object.DestroyImmediate(second);
                foreach (Object o in leftovers) if (o != null) Object.DestroyImmediate(o);
            }
        }
    }
}
#endif
