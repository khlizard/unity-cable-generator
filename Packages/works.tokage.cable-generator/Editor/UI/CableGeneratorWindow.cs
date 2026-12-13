#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Serialization;
using Stage = TokageWorks.CableEditSession.Stage;

namespace TokageWorks
{
    /// <summary>
    /// ケーブル生成ウィンドウ。表示と操作の受け付けだけを行い、
    /// 形状生成・シミュレーション・メッシュ化・保存はそれぞれのクラスに任せる。
    /// このファイルはライフサイクルと操作、画面の描画は CableGeneratorWindow.Gui.cs。
    /// </summary>
    public partial class CableGeneratorWindow : EditorWindow, ISerializationCallbackReceiver
    {
        private const string MENU_PATH = "Tools/TokageWorks/Cable Generator";

        private const string PREF_DETAILED = "TokageWorks.CableGenerator.Detailed";
        // 「留める点を足す」で使う、留め具の種類と、自動で留める間隔（置くときだけ使うので、ケーブルには保存しない）
        private const string PREF_FASTEN_TYPE = "TokageWorks.CableGenerator.FastenType";
        private const string PREF_FASTEN_INTERVAL = "TokageWorks.CableGenerator.FastenInterval";
        private const float DEFAULT_FASTEN_INTERVAL = 0.5f;
        private CableFastenerType fastenType = CableFastenerType.Tape;
        private float fastenInterval = DEFAULT_FASTEN_INTERVAL;

        // 編集の状態（作業中のケーブル、つなぐ先、段階など）。Undo に記録するので、ウィンドウとは別のオブジェクトに持つ
        [SerializeField] private CableEditSession session;
        /// <summary>編集の状態（テストと、開発用の道具が読む）</summary>
        internal CableEditSession Session => session;

        // 状態は session にある。下は、その読み書きの近道
        private CableData working { get => session.working; set => session.working = value; }
        private CableData editingAsset { get => session.editingAsset; set => session.editingAsset = value; }
        private GameObject editingObject { get => session.editingObject; set => session.editingObject = value; }
        private Transform startTerminal { get => session.startTerminal; set => session.startTerminal = value; }
        private Transform endTerminal { get => session.endTerminal; set => session.endTerminal = value; }
        private string bakeFolder { get => session.bakeFolder; set => session.bakeFolder = value; }
        private string bakeName { get => session.bakeName; set => session.bakeName = value; }
        private bool autoGenerate { get => session.autoGenerate; set => session.autoGenerate = value; }
        private int typeIndex { get => session.typeIndex; set => session.typeIndex = value; }
        private bool holdStart { get => session.holdStart; set => session.holdStart = value; }
        private bool holdEnd { get => session.holdEnd; set => session.holdEnd = value; }
        private Stage stage { get => session.stage; set => session.stage = value; }
        private bool changed { get => session.changed; set => session.changed = value; }
        private Vector2 scroll { get => session.scroll; set => session.scroll = value; }
        private bool showPhysics { get => session.showPhysics; set => session.showPhysics = value; }
        private bool showMesh { get => session.showMesh; set => session.showMesh = value; }
        // 種類のメニューで選んだ値（typeIndex と同じ数え方）。メニューは描画の外で閉じるので、次の描画で当てる。-1 は無し
        private int pickedType = -1;

        // 状態の控え。ウィンドウと一緒に Unity のレイアウトに保存される（session は保存されない）ので、
        // Unity を開き直したときに、保存先のフォルダや折りたたみを前のまま出せる。
        // 項目の名前は、状態をウィンドウ自身に持っていた 1.1.0 までと同じ（編集中にパッケージを更新しても、続きができる）
        [SerializeField, FormerlySerializedAs("working")] private CableData keptWorking;
        [SerializeField, FormerlySerializedAs("editingAsset")] private CableData keptEditingAsset;
        [SerializeField, FormerlySerializedAs("editingObject")] private GameObject keptEditingObject;
        [SerializeField, FormerlySerializedAs("startTerminal")] private Transform keptStartTerminal;
        [SerializeField, FormerlySerializedAs("endTerminal")] private Transform keptEndTerminal;
        [SerializeField, FormerlySerializedAs("bakeFolder")] private string keptBakeFolder = CableAssetBaker.DEFAULT_FOLDER;
        [SerializeField, FormerlySerializedAs("bakeName")] private string keptBakeName = CableAssetBaker.DEFAULT_NAME;
        [SerializeField, FormerlySerializedAs("autoGenerate")] private bool keptAutoGenerate = true;
        [SerializeField, FormerlySerializedAs("typeIndex")] private int keptTypeIndex = 1;
        [SerializeField, FormerlySerializedAs("holdStart")] private bool keptHoldStart;
        [SerializeField, FormerlySerializedAs("holdEnd")] private bool keptHoldEnd;
        [SerializeField, FormerlySerializedAs("stage")] private Stage keptStage;
        [SerializeField, FormerlySerializedAs("changed")] private bool keptChanged;
        [SerializeField, FormerlySerializedAs("scroll")] private Vector2 keptScroll;
        [SerializeField, FormerlySerializedAs("showPhysics")] private bool keptShowPhysics;
        [SerializeField, FormerlySerializedAs("showMesh")] private bool keptShowMesh;

        void ISerializationCallbackReceiver.OnBeforeSerialize()
        {
            if (session == null) return;
            keptWorking = session.working;
            keptEditingAsset = session.editingAsset;
            keptEditingObject = session.editingObject;
            keptStartTerminal = session.startTerminal;
            keptEndTerminal = session.endTerminal;
            keptBakeFolder = session.bakeFolder;
            keptBakeName = session.bakeName;
            keptAutoGenerate = session.autoGenerate;
            keptTypeIndex = session.typeIndex;
            keptHoldStart = session.holdStart;
            keptHoldEnd = session.holdEnd;
            keptStage = session.stage;
            keptChanged = session.changed;
            keptScroll = session.scroll;
            keptShowPhysics = session.showPhysics;
            keptShowMesh = session.showMesh;
        }

        void ISerializationCallbackReceiver.OnAfterDeserialize()
        {
        }

        /// <summary>session が無ければ作り、控えておいた状態を入れる（Unity を開き直したあとと、1.1.0 から更新した直後）</summary>
        private void EnsureSession()
        {
            if (session != null) return;
            session = CreateInstance<CableEditSession>();
            session.hideFlags = HideFlags.DontSave;
            session.name = "CableEditSession";
            session.working = keptWorking;
            session.editingAsset = keptEditingAsset;
            session.editingObject = keptEditingObject;
            session.startTerminal = keptStartTerminal;
            session.endTerminal = keptEndTerminal;
            session.bakeFolder = keptBakeFolder;
            session.bakeName = keptBakeName;
            session.autoGenerate = keptAutoGenerate;
            session.typeIndex = keptTypeIndex;
            session.holdStart = keptHoldStart;
            session.holdEnd = keptHoldEnd;
            session.stage = keptStage;
            session.changed = keptChanged;
            session.scroll = keptScroll;
            session.showPhysics = keptShowPhysics;
            session.showMesh = keptShowMesh;
        }

        private SerializedObject serializedWorking => session.serializedWorking;
        private readonly CableSceneHandles handles = new CableSceneHandles();
        private CableSimulationRunner runner => session.runner;
        private GameObject previewObject => session.previewObject;
        private CableMeshStats stats => session.stats;
        private string message => session.message;
        private MessageType messageType => session.messageType;
        private bool shapeSettled => session.shapeSettled;

        private bool detailed;

        [MenuItem(MENU_PATH, false, 100)]
        public static void Open()
        {
            var window = GetWindow<CableGeneratorWindow>();
            window.titleContent = new GUIContent("Cable Generator");
            window.minSize = new Vector2(360f, 480f);
            window.Show();
        }

        /// <summary>保存したケーブルを、一覧の「編集」と同じに開く（カスタマイズのウィンドウの「編集する」から呼ぶ）</summary>
        public static void OpenAndEdit(GameObject cable)
        {
            if (cable == null) return;
            Open();
            var window = GetWindow<CableGeneratorWindow>();
            Selection.activeGameObject = cable;
            window.session.LoadSelected(cable);
            window.Repaint();
        }

        // ---------- ライフサイクル ----------

        // 開いているウィンドウ（Scene ビューの表示が、編集中のケーブルの今の形を知るため）
        private static CableGeneratorWindow active;

        /// <summary>
        /// cable をこのウィンドウで編集中なら、作業中の形の端（ワールド座標）を返す。
        /// 編集中は、保存済みの形ではなく作業中の形がつなぐ先に付いていくので、ずれの表示はこちらと比べる。
        /// 端とつなぐ先がずれていて、どちらへ合わせるか決めていない端は false（保存済みの形と比べる）。
        /// </summary>
        public static bool TryGetEditingEnd(GameObject cable, bool isStart, out Vector3 end)
        {
            end = Vector3.zero;
            CableGeneratorWindow w = active;
            if (w == null || cable == null || w.editingObject != cable || w.working == null || !w.working.HasShape) return false;
            if (isStart ? w.holdStart : w.holdEnd) return false;
            Vector3[] positions = w.working.positions;
            end = isStart ? positions[0] : positions[positions.Length - 1];
            return true;
        }

        private void OnEnable()
        {
            active = this;
            EnsureSession();
            detailed = EditorPrefs.GetBool(PREF_DETAILED, false);
            fastenType = EditorPrefs.GetInt(PREF_FASTEN_TYPE, (int)CableFastenerType.Tape) == (int)CableFastenerType.Clip
                ? CableFastenerType.Clip : CableFastenerType.Tape;
            fastenInterval = Mathf.Clamp(EditorPrefs.GetFloat(PREF_FASTEN_INTERVAL, DEFAULT_FASTEN_INTERVAL), 0f, 5f);
            handles.fastenType = fastenType;
            handles.fastenInterval = fastenInterval;
            session.EnsureWorking();
            SceneView.duringSceneGui += OnSceneGUI;
            Undo.undoRedoPerformed += OnUndoRedo;
            handles.ControlPointsChanged += session.OnControlPointsChanged;
            handles.ShapeEdited += session.OnShapeEdited;
            handles.StateChanged += Repaint;
            handles.TerminalFound += session.OnTerminalFound;
            handles.TerminalMissed += session.OnTerminalMissed;
            handles.ColliderMissing += session.OnColliderMissing;
            handles.FollowPicked += session.OnFollowPicked;
            handles.BundlePicked += session.OnBundlePicked;
            session.RepaintRequested += Repaint;
            session.HomeChanged += MarkHomeDirty;
            session.Attach(handles);
            EditorApplication.hierarchyChanged += MarkHomeDirty;
            // 編集していたケーブルが無くなっていたら（シーンを開き直した、など）、待機に戻す
            if (stage == Stage.Idle || (stage == Stage.Edit && (editingObject == null || editingAsset == null))) session.ExitToIdle();
            else session.UpdatePreview();
            // 1.0.0 の保存先が残っていれば移す。読み込みの直後は避けて、次の更新で行う
            EditorApplication.delayCall += MigrateLegacyFolder;
        }

        private void MigrateLegacyFolder()
        {
            if (this == null) return;
            if (bakeFolder == CablePaths.LEGACY_BAKE_FOLDER) bakeFolder = CablePaths.DEFAULT_BAKE_FOLDER;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            string moved = CableLegacyFolder.Migrate();
            if (moved == null) return;
            Debug.Log("[Cable Generator] " + moved);
            session.ShowMessage(moved, MessageType.Info);
            homeDirty = true;
            Repaint();
        }

        private void OnFocus()
        {
            // ほかで機材を動かしてきたかもしれないので、一覧を測り直す
            homeDirty = true;
        }

        private void OnDisable()
        {
            session.Detach();
            if (active == this) active = null;
            SceneView.duringSceneGui -= OnSceneGUI;
            Undo.undoRedoPerformed -= OnUndoRedo;
            handles.ControlPointsChanged -= session.OnControlPointsChanged;
            handles.ShapeEdited -= session.OnShapeEdited;
            handles.StateChanged -= Repaint;
            handles.TerminalFound -= session.OnTerminalFound;
            handles.TerminalMissed -= session.OnTerminalMissed;
            handles.ColliderMissing -= session.OnColliderMissing;
            handles.FollowPicked -= session.OnFollowPicked;
            handles.BundlePicked -= session.OnBundlePicked;
            session.RepaintRequested -= Repaint;
            session.HomeChanged -= MarkHomeDirty;
            EditorApplication.hierarchyChanged -= MarkHomeDirty;
        }

        /// <summary>ケーブルを編集しているあいだ、Unity の移動ツールが隠れているか（カスタマイズのウィンドウが知らせに使う）</summary>
        public static bool UnityToolsHidden => active != null && active.session.hidTools;

        private void OnSceneGUI(SceneView view)
        {
            session.HideUnityTools(working != null && stage != Stage.Idle);
            if (working == null || stage == Stage.Idle) return;
            // カスタマイズのウィンドウで差し込み口を置いているあいだは、同じクリックで端や点を置かない
            if (CableCustomizeWindow.IsPlacing) return;
            handles.startLocked = startTerminal != null;
            handles.endLocked = endTerminal != null;
            handles.startTerminal = holdStart ? null : startTerminal;
            handles.endTerminal = holdEnd ? null : endTerminal;
            handles.followExclude = editingObject;
            handles.sectionLabels = !detailed;
            handles.LockedEndMoved = isStart =>
            {
                if (isStart) holdStart = true;
                else holdEnd = true;
                Repaint();
            };
            // 沿わせるケーブルを選んでいるあいだは、作っている途中のケーブルのメッシュを隠し、中心線だけを薄く出す
            // （沿わせる元のケーブルと重なって見え、どちらを押したか分からなくなるため）
            if (previewObject != null)
            {
                var previewRenderer = previewObject.GetComponent<MeshRenderer>();
                bool show = handles.mode != CableSceneHandles.Mode.PickFollow && handles.mode != CableSceneHandles.Mode.PickBundle;
                if (previewRenderer != null && previewRenderer.enabled != show) previewRenderer.enabled = show;
            }
            handles.OnSceneGUI(view, working);
        }

        private void OnUndoRedo()
        {
            if (session.working == null) return;
            homeDirty = true;
            session.OnUndoRedo();
        }

        private void OnSelectionChange()
        {
            Repaint();
        }

        /// <summary>つなぐ先が動いたら、形を作り直す（1 秒に 10 回ほど呼ばれる）</summary>
        private void OnInspectorUpdate()
        {
            if (stage == Stage.Idle)
            {
                WatchSelectionForHome();
                return;
            }
            session.Tick();
        }
    }
}
#endif
