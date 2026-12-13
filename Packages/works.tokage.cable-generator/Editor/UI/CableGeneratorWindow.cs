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
        private const string PREF_FASTEN_TAPE = "TokageWorks.CableGenerator.FastenTapeColor";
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

        public void OnBeforeSerialize()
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

        public void OnAfterDeserialize()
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

        private SerializedObject serializedWorking;
        private readonly CableSceneHandles handles = new CableSceneHandles();
        private readonly CableSimulationRunner runner = new CableSimulationRunner();

        private bool detailed;
        private GameObject previewObject;
        private Mesh previewMesh;
        private CableMeshStats stats;
        private string message;
        private MessageType messageType = MessageType.None;
        // なじませの進み具合の行。あとから文を足したり外したりするので、部分に分けて持つ（文の中身を見て判断しない）
        private string simulationStatus;
        // simulationStatus が、形を戻した知らせ（SHAPE_RESET_NOTICE）か
        private bool statusIsResetNotice;
        private enum PenetrationNote { None, Clear, Found }
        // なじませたあとに調べた、突き抜けの有無
        private PenetrationNote statusPenetration;
        // 調べられなかった物の断り（「（Collider の無い…は調べていません）」）
        private string statusUnchecked;
        // Collider の無い物をすり抜けている、という但し書き
        private string statusPassed;
        // なじませ終わった形か（設定を変えて形が作り直されたとき、なじませ直すよう知らせるため）
        private bool shapeSettled;
        private const string SHAPE_RESET_NOTICE = "設定が変わったので、なじませる前の形に戻しました。もう一度「重力でなじませる」を押してください";
        private bool hidEditingObject;

        private void SetStatus(string text, bool resetNotice = false)
        {
            simulationStatus = text;
            statusIsResetNotice = resetNotice;
            statusPenetration = PenetrationNote.None;
            statusUnchecked = null;
            statusPassed = null;
        }

        /// <summary>進み具合の行に出す文</summary>
        private string StatusText
        {
            get
            {
                if (string.IsNullOrEmpty(simulationStatus)) return simulationStatus;
                string check = statusPenetration == PenetrationNote.Clear ? L.T("。机や機材を突き抜けている所はありません")
                    : statusPenetration == PenetrationNote.Found ? L.T("。突き抜けている所があります（下のお知らせ）") : "";
                return simulationStatus + check + statusUnchecked + statusPassed;
            }
        }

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
            window.LoadSelected(cable);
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
            EnsureWorking();
            SceneView.duringSceneGui += OnSceneGUI;
            Undo.undoRedoPerformed += OnUndoRedo;
            handles.ControlPointsChanged += OnControlPointsChanged;
            handles.ShapeEdited += OnShapeEdited;
            handles.StateChanged += Repaint;
            handles.TerminalFound += OnTerminalFound;
            handles.TerminalMissed += OnTerminalMissed;
            handles.ColliderMissing += OnColliderMissing;
            handles.FollowPicked += OnFollowPicked;
            handles.BundlePicked += OnBundlePicked;
            runner.Updated += OnSimulationUpdated;
            runner.Finished += OnSimulationFinished;
            CableBackup.Restored += OnBackupRestored;
            EditorApplication.hierarchyChanged += MarkHomeDirty;
            // 編集していたケーブルが無くなっていたら（シーンを開き直した、など）、待機に戻す
            if (stage == Stage.Idle || (stage == Stage.Edit && (editingObject == null || editingAsset == null))) ExitToIdle();
            else UpdatePreview();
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
            ShowMessage(moved, MessageType.Info);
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
            HideUnityTools(false);
            if (active == this) active = null;
            runner.Stop();
            SceneView.duringSceneGui -= OnSceneGUI;
            Undo.undoRedoPerformed -= OnUndoRedo;
            handles.ControlPointsChanged -= OnControlPointsChanged;
            handles.ShapeEdited -= OnShapeEdited;
            handles.StateChanged -= Repaint;
            handles.TerminalFound -= OnTerminalFound;
            handles.TerminalMissed -= OnTerminalMissed;
            handles.ColliderMissing -= OnColliderMissing;
            handles.FollowPicked -= OnFollowPicked;
            handles.BundlePicked -= OnBundlePicked;
            runner.Updated -= OnSimulationUpdated;
            runner.Finished -= OnSimulationFinished;
            CableBackup.Restored -= OnBackupRestored;
            EditorApplication.hierarchyChanged -= MarkHomeDirty;
            DestroyPreview();
        }

        private void EnsureWorking()
        {
            if (working == null)
            {
                working = CreateInstance<CableData>();
                working.hideFlags = HideFlags.DontSave;
                working.name = "CableWorking";
                working.autoLength = true;
                // 種類の欄が最初に出す種類（typeIndex）の値を入れておく
                if (typeIndex > 0 && typeIndex <= CablePresets.TYPES.Length) CablePresets.TYPES[typeIndex - 1].Apply(working.settings);
            }
            if (working.material == null) working.material = CableMaterialLibrary.GetCable(CableMaterialLibrary.Selected, working.settings.color);
            if (serializedWorking == null || serializedWorking.targetObject != working)
            {
                serializedWorking = new SerializedObject(working);
            }
        }

        /// <summary>ケーブルを編集しているあいだ、Unity の移動・回転ツールを隠しているか</summary>
        private bool hidTools;

        /// <summary>
        /// 編集中は、Unity の移動・回転ツールを隠す。選んであるオブジェクト（編集で開いたケーブルや、つなぐ先）の矢印が
        /// ケーブルの端と同じ所に出て、端を動かすつもりでオブジェクトを動かしてしまうため。編集を終えたら戻す
        /// </summary>
        private void HideUnityTools(bool hide)
        {
            if (hide == hidTools) return;
            Tools.hidden = hide;
            hidTools = hide;
        }

        /// <summary>ケーブルを編集しているあいだ、Unity の移動ツールが隠れているか（カスタマイズのウィンドウが知らせに使う）</summary>
        public static bool UnityToolsHidden => active != null && active.hidTools;

        private void OnSceneGUI(SceneView view)
        {
            HideUnityTools(working != null && stage != Stage.Idle);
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
            if (working == null) return;
            homeDirty = true;
            if (stage == Stage.Idle)
            {
                HidePreview();
                Repaint();
                return;
            }
            runner.Stop();
            ResolveTerminals();
            UpdatePreview();
            Repaint();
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
            EnsureEditingObjectHidden();
            if (working == null || runner.IsRunning) return;
            if (startTerminal == null && endTerminal == null) return;
            // 保留していた端が、端子を動かすなどして一致したら、保留を解く
            if (holdStart && CableAutoRouter.MeasureEnd(working, true, startTerminal).Matches) { holdStart = false; Repaint(); }
            if (holdEnd && CableAutoRouter.MeasureEnd(working, false, endTerminal).Matches) { holdEnd = false; Repaint(); }
            if (SyncTerminals())
            {
                changed = true;
                RefreshShape();
            }
        }

        /// <summary>控えから戻されたら、再編集中のケーブルを読み直す（古い内容のまま上書きしないように）</summary>
        private void OnBackupRestored()
        {
            if (stage == Stage.Edit && editingObject != null) LoadSelected(editingObject);
            MarkHomeDirty();
        }

        /// <summary>
        /// ずれていた端を、どちらかへ合わせる。
        /// moveTerminal が true ならつなぐ先をケーブルの端へ移す（ケーブルは変えない）。
        /// false ならケーブルをつなぐ先へ合わせる（ずれが小さければ形を残して端だけ寄せ、大きければ形を作り直す）。
        /// </summary>
        private void ResolveHeldEnd(bool isStart, bool moveTerminal)
        {
            Transform terminal = isStart ? startTerminal : endTerminal;
            if (terminal == null) return;
            runner.Stop();
            Undo.RecordObjects(new Object[] { session, working }, "Align Cable End");
            changed = true;
            if (isStart) holdStart = false;
            else holdEnd = false;
            if (moveTerminal)
            {
                CableAutoRouter.MoveTerminalToEnd(working, isStart, terminal);
                // 端子の上（+Y）から決まる回転など、残りを合わせる
                CableAutoRouter.ApplyTerminal(working, isStart, terminal);
                serializedWorking.Update();
                UpdatePreview();
                return;
            }
            CableAutoRouter.EndOffset offset = CableAutoRouter.MeasureEnd(working, isStart, terminal);
            if (working.HasShape && offset.distance <= CableAutoRouter.NUDGE_DISTANCE && offset.angle <= CableAutoRouter.NUDGE_ANGLE)
            {
                CableAutoRouter.NudgeEnd(working, isStart, terminal);
                serializedWorking.Update();
                UpdatePreview();
            }
            else
            {
                SyncTerminals();
                RefreshShape();
            }
        }

        /// <summary>
        /// 保存してよいか。端の位置は端子の 1 か所だけで決めるので、ずれたままでは保存しない。
        /// </summary>
        private bool CheckEndsBeforeBake()
        {
            if ((holdStart && startTerminal != null) || (holdEnd && endTerminal != null))
            {
                ShowMessage(L.T("端がつなぐ先と離れています。「2 両端と経路」で、どちらを寄せるか選んでから保存してください。"), MessageType.Warning);
                return false;
            }
            // 端子が動いた直後で、まだ形に反映されていないとき
            if (SyncTerminals())
            {
                RefreshShape();
                ShowMessage(L.T("つなぐ先が動いていたので、形を合わせ直しました。確かめてから、もう一度保存してください。"), MessageType.Warning);
                return false;
            }
            return true;
        }

        // ---------- つなぐ先 ----------

        /// <summary>つなぐ先を指定する（null で外す）</summary>
        private void SetTerminal(bool isStart, Transform terminal)
        {
            if (terminal != null && !terminal.gameObject.scene.IsValid())
            {
                ShowMessage(L.T("つなぐ先には、シーンの中のオブジェクトを指定してください。"), MessageType.Warning);
                return;
            }
            runner.Stop();
            Undo.RecordObjects(new Object[] { session, working }, "Set Cable Terminal");
            changed = true;
            string path = terminal != null ? CableAutoRouter.GetPath(terminal) : null;
            if (isStart)
            {
                startTerminal = terminal;
                working.fromPath = path;
                holdStart = false;
            }
            else
            {
                endTerminal = terminal;
                working.toPath = path;
                holdEnd = false;
            }
            if (terminal != null)
            {
                EnsureTerminalPoints();
                var cps = working.controlPoints;
                // つなぐ先は向きも決めるので、指定した時点で向き指定を ON にする
                if (isStart && cps.Count >= 1) cps[0].useDirection = true;
                if (!isStart && cps.Count >= 2) cps[cps.Count - 1].useDirection = true;
                SyncTerminals();
                if (handles.mode == CableSceneHandles.Mode.PlaceStart || handles.mode == CableSceneHandles.Mode.PlaceEnd)
                {
                    handles.SetMode(CableSceneHandles.Mode.None);
                }
            }
            serializedWorking.Update();
            // 外しただけなら、形は今のまま残す
            if (terminal != null) RefreshShape();
            else Repaint();
        }

        /// <summary>
        /// 沿わせるケーブルをクリックした。その横に沿う経路を作り、中間点をそれ 1 つに置き換える。
        /// 前の中間点や巻きつけがあれば、置き換えてよいか聞く
        /// </summary>
        private void OnFollowPicked(GameObject cable)
        {
            if (cable == editingObject)
            {
                handles.ShowNotice(L.T("編集中のケーブル自身には沿わせられません。ほかのケーブルをクリックしてください"));
                return;
            }
            Vector3[] leader;
            float halfWidth, leaderRadius;
            if (!CableFollow.TryGetCable(cable, out leader, out halfWidth, out leaderRadius)) return;
            var cps = working.controlPoints;
            if (cps.Count < 2) return;
            Vector3[] path;
            float side;
            string error;
            // 元のケーブルが壁に沿って走っていれば、壁に沿った向きへずらす（床や机の上なら水平にずらす）
            int mask = working.settings.collisionMask;
            Physics.SyncTransforms();
            System.Func<Vector3, Vector3, Vector3> restNormal = (p, t) => CableFollow.FindRestNormal(p, t, leaderRadius, mask);
            if (!CableFollow.TryBuildPath(leader, halfWidth, leaderRadius, CableFollow.HalfWidth(working.settings), working.settings.Radius,
                    restNormal, cps[0].position, cps[cps.Count - 1].position, out path, out side, out error))
            {
                handles.ShowNotice(error);
                return;
            }
            int existing = cps.Count - 2;
            if (existing > 0 && !EditorUtility.DisplayDialog(L.T("ほかのケーブルに沿わせる"),
                    L.F("今ある中間点・留める点・巻きつけ・沿わせた経路（あわせて {0} 個）を消して、「{1}」に沿う経路に置き換えます。", existing, cable.name), L.T("置き換える"), L.T("やめる")))
            {
                return;
            }
            Edit("Follow Cable", () => CableFollow.Apply(working, path, side, cable.name));
            handles.selectedPoint = -1;
            handles.SetMode(CableSceneHandles.Mode.None);
            OnControlPointsChanged();
            // どこまで沿ったかは見ただけでは分かりにくい。長さと、沿わない所がどこかを知らせる
            ShowMessage(L.F("「{0}」の横に {1:0.00} m 沿わせました。始点と終点の近くは沿わずに、それぞれの端へ向かいます。", cable.name, CableMath.PolylineLength(path, path.Length)), MessageType.Info);
        }

        /// <summary>
        /// 束ねる相手のケーブルがクリックされた。相手の留める点の横に、太さぶんずらして留める点を置く
        /// （今ある中間点は、沿わせるときと同じく置き換える）
        /// </summary>
        private void OnBundlePicked(GameObject cable)
        {
            CableData leader;
            if (cable == editingObject || !CableAssetBaker.TryFindAsset(cable, out leader)) return;
            var cps = working.controlPoints;
            if (cps.Count < 2) return;
            // 並べる場所がふさがっているかは、シーンの保存したケーブルすべての留める点で調べる（3 本目は、2 本目の外へ並ぶ）
            var occupied = new List<CableBundle.Occupied>();
            foreach (MeshFilter filter in FindObjectsOfType<MeshFilter>())
            {
                GameObject go = filter.gameObject;
                CableData other;
                if (go == editingObject || (go.hideFlags & HideFlags.HideInHierarchy) != 0) continue;
                if (!CableAssetBaker.TryFindAsset(go, out other)) continue;
                CableBundle.CollectOccupied(other.controlPoints, go.transform.localToWorldMatrix, other.settings, occupied);
            }
            Physics.SyncTransforms();
            CableSettings s = working.settings;
            CableFasten.SurfaceProbe probe = (Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 hitNormal) =>
                CableSceneHandles.ProbeSurface(s, from, direction, distance, out point, out hitNormal);
            List<CableControlPoint> pins;
            string error;
            if (!CableBundle.TryBuild(leader.controlPoints, cable.transform.localToWorldMatrix, leader.settings, CableFollow.HalfWidth(s), s.Radius,
                    cps[0].position, cps[cps.Count - 1].position, occupied, probe, out pins, out error))
            {
                handles.ShowNotice(error);
                return;
            }
            int existing = cps.Count - 2;
            if (existing > 0 && !EditorUtility.DisplayDialog(L.T("ほかのケーブルと束ねる"),
                    L.F("今ある中間点・留める点・巻きつけ（あわせて {0} 個）を消して、「{1}」の留めた所の横に留め直します。", existing, cable.name), L.T("置き換える"), L.T("やめる")))
            {
                return;
            }
            Edit("Bundle Cable", () =>
            {
                if (cps.Count > 2) cps.RemoveRange(1, cps.Count - 2);
                cps.InsertRange(1, pins);
                // 束をまたぐテープは、相手と同じ色と幅にする（違うと、相手のテープが下からはみ出して 2 枚に見える）
                working.settings.fastenTapeColor = leader.settings.fastenTapeColor;
                working.settings.fastenTapeWidth = leader.settings.fastenTapeWidth;
            });
            handles.selectedPoint = -1;
            handles.SetMode(CableSceneHandles.Mode.None);
            OnControlPointsChanged();
            ShowMessage(L.F("「{0}」の留めた所の横に、{1} か所で留めました。束ねるのは置くときだけで、あとで「{2}」を直しても、ついて来ません。要らない所は、その点を選んで消せます。", cable.name, pins.Count, cable.name), MessageType.Info);
        }

        /// <summary>クリックして置いた端のすぐ近くに目印があった。その端をつなぐ先に従わせる</summary>
        private void OnTerminalFound(bool isStart, Transform terminal)
        {
            if (terminal == null || (isStart ? startTerminal : endTerminal) != null) return;
            // SetTerminal は置くモードを終わらせる。始点のあと続けて終点を置けるよう、モードは戻す
            CableSceneHandles.Mode modeBefore = handles.mode;
            SetTerminal(isStart, terminal);
            if ((isStart ? startTerminal : endTerminal) != terminal) return;
            if (modeBefore == CableSceneHandles.Mode.PlaceEnd && endTerminal == null) handles.SetMode(modeBefore);
            // 形を作り直したときの知らせ（長さの注意など）が出ていれば、その前に足す
            string note = L.F("{0}を「{1}」につなぎました。機材を動かしても、最初の画面で合わせ直せます（つながないときは「外す」）。", (isStart ? L.T("始点") : L.T("終点")), terminal.name);
            bool hasMessage = !string.IsNullOrEmpty(message);
            ShowMessage(hasMessage ? note + "\n" + message : note, hasMessage && messageType == MessageType.Warning ? MessageType.Warning : MessageType.Info);
        }

        /// <summary>
        /// 差し込み口の目印のある所に端を置いたが、目印から外れていた。つながっていないことと、つなぎ直し方を知らせる
        /// （機材の面に置いたつもりで、機材を動かしたら端が残る、ということが起きないように）
        /// </summary>
        private void OnTerminalMissed(bool isStart)
        {
            if ((isStart ? startTerminal : endTerminal) != null) return;
            string end = isStart ? L.T("始点") : L.T("終点");
            string note = L.F("{0}は、差し込み口（Scene\u00A0ビューの水色の丸）から外れた所に置いたので、つないでいません。機材を動かすと、この端は離れます。つなぐときは、「{1}」の枠の「置き直す」を押して、丸の中をクリックします。", end, end);
            bool hasMessage = !string.IsNullOrEmpty(message);
            ShowMessage(hasMessage ? note + "\n" + message : note, MessageType.Info);
        }

        /// <summary>つなぐ先を指定した端に、まだ制御点がなければ作る（終点は、始点ができてから）</summary>
        private void EnsureTerminalPoints()
        {
            var cps = working.controlPoints;
            if (cps.Count == 0 && startTerminal != null)
            {
                cps.Add(new CableControlPoint { position = startTerminal.position, pinned = true, useDirection = true });
            }
            if (cps.Count == 1 && endTerminal != null)
            {
                cps.Add(new CableControlPoint { position = endTerminal.position, pinned = true, useDirection = true });
            }
        }

        /// <summary>端点をつなぐ先に合わせる。値が変わったら true</summary>
        private bool SyncTerminals()
        {
            int before = working.controlPoints.Count;
            EnsureTerminalPoints();
            bool changed = working.controlPoints.Count != before;
            if (startTerminal != null && !holdStart) changed |= CableAutoRouter.ApplyTerminal(working, true, startTerminal);
            if (endTerminal != null && !holdEnd) changed |= CableAutoRouter.ApplyTerminal(working, false, endTerminal);
            if (changed && serializedWorking != null) serializedWorking.Update();
            return changed;
        }

        /// <summary>記録した階層パスから、つなぐ先を探し直す（読み込みと Undo のあと）</summary>
        private void ResolveTerminals()
        {
            // 編集中のケーブルから見て探す（機材ごと別の親の下へ移してあっても見つかる）。作業中の点はワールド座標
            Transform cable = editingObject != null ? editingObject.transform : null;
            int n = working.controlPoints != null ? working.controlPoints.Count : 0;
            startTerminal = CableAutoRouter.FindTerminal(cable, working.fromPath, n >= 2 ? working.controlPoints[0].position : (Vector3?)null);
            endTerminal = CableAutoRouter.FindTerminal(cable, working.toPath, n >= 2 ? working.controlPoints[n - 1].position : (Vector3?)null);
        }

        // ---------- 操作 ----------

        private void ShowMessage(string text, MessageType type)
        {
            message = text;
            messageType = type;
            colliderOffers.Clear();
        }

        /// <summary>知らせの下に「ケーブル用の Collider を付ける」を出す相手（Collider が無くて、クリックやケーブルが通り抜けた物）</summary>
        private readonly List<GameObject> colliderOffers = new List<GameObject>();
        /// <summary>いまの形がすり抜けている、Collider の無い物。形を調べ直すたびに入れ替える（ほかのお知らせが出ても消さない。消すと、警告だけ残ってボタンが無くなる）</summary>
        private readonly List<GameObject> passedOffers = new List<GameObject>();

        /// <summary>ケーブル用の Collider を付けるボタンの相手（クリックが通り抜けた物と、いまの形がすり抜けている物）</summary>
        private List<GameObject> CurrentOffers()
        {
            var offers = new List<GameObject>();
            if (working == null) return offers;
            foreach (List<GameObject> list in new[] { colliderOffers, passedOffers })
            {
                foreach (GameObject go in list)
                {
                    if (go == null || offers.Contains(go)) continue;
                    if (CableProxyCollider.WhyNotSolid(go, working.settings.collisionMask) == null) continue;
                    offers.Add(go);
                }
            }
            return offers;
        }
        /// <summary>このケーブルを作っているあいだに、Collider が無いと分かった物（なじませたあと、調べていないと断る）</summary>
        private readonly List<GameObject> uncollided = new List<GameObject>();

        /// <summary>
        /// クリックした所に見えている物に Collider が無く、クリックが通り抜けた。置いた先を知らせ、ケーブル用の Collider を付けるボタンを出す
        /// （黙って床に置くと、机の上に置いたつもりの人が気づけない）
        /// </summary>
        private void OnColliderMissing(GameObject target, string placedOn)
        {
            if (target == null) return;
            string name = CablePenetrationCheck.DisplayName(target.transform);
            string why = CableProxyCollider.WhyNotSolid(target, working.settings.collisionMask) ?? L.T("Collider がありません");
            string where = placedOn != null ? L.F("クリックした所ではなく、奥の{0}に置きました。", placedOn) : L.T("ここには留められません。");
            string note = L.F("「{0}」には、ケーブルが当たる {1}。{2}このお知らせの上のボタンでケーブル用の Collider を付けると、この上に置けて、ケーブルも乗ります（アップロードしたワールドには入りません）。", name, why, where);
            ShowMessage(note, MessageType.Warning);
            colliderOffers.Add(target);
            if (!uncollided.Contains(target)) uncollided.Add(target);
            Repaint();
        }

        /// <summary>知らせに出す名前（2 つ以上なら「○○」など N 個）</summary>
        private static string OfferNames(List<GameObject> targets)
        {
            string first = L.F("「{0}」", CablePenetrationCheck.DisplayName(targets[0].transform));
            return targets.Count > 1 ? L.F("{0}など {1} 個", first, targets.Count) : first;
        }

        /// <summary>colliderOffers の物に、ケーブル用の Collider を付ける</summary>
        private void AddOfferedColliders()
        {
            var targets = new List<GameObject>();
            targets.AddRange(CurrentOffers());
            colliderOffers.Clear();
            passedOffers.Clear();
            if (targets.Count == 0) return;
            string names = OfferNames(targets);
            int added = 0;
            foreach (GameObject go in targets)
            {
                added += CableProxyCollider.Add(go, working.settings.collisionMask);
                uncollided.Remove(go);
            }
            if (added == 0)
            {
                ShowMessage(L.F("{0}には、ケーブル用の Collider を付けられませんでした（メッシュがありません）。", names), MessageType.Warning);
                return;
            }
            // 形ができていたら、付けた Collider に乗るよう作り直す（すり抜けた形のままなじませても、戻らない）
            bool rebuilt = working.HasShape && working.controlPoints.Count >= 2;
            if (rebuilt) RefreshShape();
            string next = rebuilt ? L.T("形を作り直しました。「重力でなじませる」を押してください。") : L.T("もう一度クリックして、置き直してください。");
            ShowMessage(L.F("{0}にケーブル用の Collider を付けました（子の「{1}」。アップロードしたワールドには入りません）。{2}外すときは、「Ports and Custom Connectors」のウィンドウの「ケーブル用の Collider」を使います。", names, CableProxyCollider.NAME, next), MessageType.Info);
            SceneView.RepaintAll();
        }

        /// <summary>working を直接書き換える操作をまとめる（Undo に記録し、SerializedObject を読み直す）</summary>
        private void Edit(string undoName, System.Action action)
        {
            Undo.RecordObject(working, undoName);
            action();
            changed = true;
            RefreshTypeIndex();
            serializedWorking.Update();
        }

        /// <summary>編集をやめて待機に戻る。作業中の点と形は捨てる（保存済みのケーブルは変えない）</summary>
        private void ExitToIdle()
        {
            HideUnityTools(false);
            uncollided.Clear(); passedOffers.Clear();
            runner.Stop();
            HidePreview();
            if (working != null)
            {
                working.controlPoints.Clear();
                working.ClearShape();
                working.fromPath = null;
                working.toPath = null;
                working.autoRouted = false;
                working.routeJson = null;
            }
            startTerminal = null;
            endTerminal = null;
            holdStart = false;
            holdEnd = false;
            editingAsset = null;
            editingObject = null;
            handles.selectedPoint = -1;
            handles.SetMode(CableSceneHandles.Mode.None);
            SetStatus(null);
            shapeSettled = false;
            stage = Stage.Idle;
            changed = false;
            homeDirty = true;
            if (serializedWorking != null) serializedWorking.Update();
            Repaint();
        }

        /// <summary>
        /// プリセットの欄を、いまの値に合わせる。プリセットの値から外れたら「カスタム」にする
        /// （保存して開き直したときの表示と同じにする。端子・カール・3 本並びを変えたときも、その場で変わる）
        /// </summary>
        private void RefreshTypeIndex()
        {
            if (working == null) return;
            if (typeIndex > 0 && typeIndex <= CablePresets.TYPES.Length && CablePresets.Matches(working.settings, typeIndex - 1)) return;
            typeIndex = CablePresets.FindMatchingType(working.settings) + 1;
        }

        /// <summary>「キャンセル」。変えたものがあれば、捨ててよいか確かめる</summary>
        private void Cancel()
        {
            if (changed && !EditorUtility.DisplayDialog(L.T("キャンセル"), L.T("変更を保存していません。保存せずに最初の画面へ戻りますか？"), L.T("保存せずに戻る"), L.T("編集を続ける"))) return;
            ShowMessage(null, MessageType.None);
            ExitToIdle();
        }

        /// <summary>
        /// 始点と終点を入れ替える。端子の設定は始点・終点のまま残るので、端子の付く端が反対になる
        /// （片側だけに端子が付く種類で、置く順を逆にしたとき）。経路とつなぐ先は、向きを逆にして残す
        /// </summary>
        private void SwapEnds()
        {
            if (working.controlPoints.Count < 2) return;
            runner.Stop();
            Undo.RecordObjects(new Object[] { session, working }, "Swap Cable Ends");
            working.ReverseEnds();
            Transform keepTerminal = startTerminal;
            startTerminal = endTerminal;
            endTerminal = keepTerminal;
            bool keepHold = holdStart;
            holdStart = holdEnd;
            holdEnd = keepHold;
            changed = true;
            handles.selectedPoint = -1;
            serializedWorking.Update();
            Generate(false);
            CableSettings s = working.settings;
            string note = s.HasConnector
                ? L.F("始点と終点を入れ替えました。始点：{0}、終点：{1}。", s.ConnectorDisplayName(true), s.ConnectorDisplayName(false))
                : L.T("始点と終点を入れ替えました。");
            bool hasMessage = !string.IsNullOrEmpty(message);
            ShowMessage(hasMessage ? note + "\n" + message : note, hasMessage && messageType == MessageType.Warning ? MessageType.Warning : MessageType.Info);
            Repaint();
        }

        private void StartNew()
        {
            runner.Stop();
            RestoreEditingObject();
            Undo.RecordObjects(new Object[] { session, working }, "New Cable");
            working.controlPoints.Clear();
            working.ClearShape();
            working.fromPath = null;
            working.toPath = null;
            working.autoRouted = false;
            working.routeJson = null;
            working.autoLength = true;
            startTerminal = null;
            endTerminal = null;
            holdStart = false;
            holdEnd = false;
            editingAsset = null;
            editingObject = null;
            bakeName = CableAssetBaker.DEFAULT_NAME;
            // テープの色は、前に選んだ色から始める（はじめは黒。床に貼るテープは黒が多い）
            working.settings.fastenTapeColor = (CableFastenerColor)Mathf.Clamp(EditorPrefs.GetInt(PREF_FASTEN_TAPE, (int)CableFastenerColor.Black), 0, 2);
            // 前のケーブルから残っているツールのマテリアルは、いま選んでいる種類のものに取り替える（独自のマテリアルは残す）
            if (working.material == null || CableMaterialLibrary.IsToolMaterial(working.material)) working.material = CableMaterialLibrary.GetCable(CableMaterialLibrary.Selected, working.settings.color);
            if (CableMaterialLibrary.IsToolMaterial(working.connectorMaterial)) working.connectorMaterial = null;
            handles.selectedPoint = -1;
            handles.SetMode(CableSceneHandles.Mode.PlaceStart);
            SetStatus(null);
            shapeSettled = false;
            stage = Stage.New;
            changed = false;
            ShowMessage(null, MessageType.None);
            serializedWorking.Update();
            UpdatePreview();
        }

        private void LoadSelected(GameObject selected)
        {
            CableData asset;
            if (!CableAssetBaker.TryFindAsset(selected, out asset)) return;
            runner.Stop();
            RestoreEditingObject();
            Undo.RecordObjects(new Object[] { session, working }, "Load Cable");
            CableAssetBaker.LoadToWorking(asset, selected, working);
            // つなぐ先は、このケーブルから見て探す。だから、探す前に編集の相手を入れておく
            editingAsset = asset;
            editingObject = selected;
            ResolveTerminals();
            // 種類を選んだままのケーブルなら、その種類を出す（0 はカスタム）
            typeIndex = CablePresets.FindMatchingType(working.settings) + 1;
            bakeName = asset.name;
            string folder = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(asset));
            if (!string.IsNullOrEmpty(folder)) bakeFolder = folder.Replace('\\', '/');
            handles.selectedPoint = -1;
            handles.SetMode(CableSceneHandles.Mode.None);
            SetStatus(null);
            shapeSettled = working != null && working.HasShape;
            // 保存した端がつなぐ先とずれていたら、黙って合わせない。どちらへ合わせるかは人が決める
            holdStart = !CableAutoRouter.MeasureEnd(working, true, startTerminal).Matches;
            holdEnd = !CableAutoRouter.MeasureEnd(working, false, endTerminal).Matches;
            stage = Stage.Edit;
            changed = false;
            if (holdStart || holdEnd)
            {
                ShowMessage(L.T("端がつなぐ先と離れています。「2 両端と経路」で、どちらを寄せるか選んでください。"), MessageType.Warning);
            }
            else
            {
                ShowMessage(null, MessageType.None);
            }
            serializedWorking.Update();
            // 保存した形が突き抜けていれば、開いたときに知らせる（合わせ直した形は、なじませていないことがある）
            if (shapeSettled) CheckPenetration(true);
            UpdatePreview();
        }

        private void OnControlPointsChanged()
        {
            changed = true;
            RefreshShape();
            Repaint();
        }

        private void OnShapeEdited()
        {
            // つまんで直した印。作り直しの前に「手で直した形が消える」と知らせるために残す
            working.shapeEdited = true;
            changed = true;
            UpdatePreview();
        }

        /// <summary>設定や制御点が変わったあとの更新。長さの自動を当てて、形を作り直す（自動で作り直さない設定なら表示だけ）</summary>
        private void RefreshShape()
        {
            if (working.ApplyAutoLength()) serializedWorking.Update();
            if (autoGenerate) Generate(false);
            else UpdatePreview();
        }

        private void Generate(bool recordUndo)
        {
            runner.Stop();
            // なじませた形が、設定の変更で作り直される。黙って戻すと、なじませ直すことに気づかない。
            // 1 回の変更で続けて作り直されることがあるので、知らせはなじませ直すか形を戻すまで残す
            if (shapeSettled) SetStatus(L.T(SHAPE_RESET_NOTICE), true);
            else if (!statusIsResetNotice || statusPassed != null) SetStatus(null);
            shapeSettled = false;
            if (recordUndo) Undo.RecordObject(working, "Generate Cable");
            if (working.ApplyAutoLength()) serializedWorking.Update();
            string error;
            if (!CableShapeInitializer.Validate(working.settings, working.controlPoints, out error))
            {
                working.ClearShape();
                UpdatePreview();
                return;
            }
            // つなぐ先に従う端は、必ずつなぐ先の向きに出す。全長が足りなければ延ばす（足りないままだと、つなぐ先を回しても形が変わらない）
            float lengthBefore = 0f;
            bool lengthened = ((startTerminal != null && !holdStart) || (endTerminal != null && !holdEnd)) &&
                              CableAutoRouter.EnsureLengthForTerminals(working, out lengthBefore);
            if (lengthened) serializedWorking.Update();
            string warning;
            bool isNote;
            CablePipeline.Generate(working, out warning, out isNote);
            if (lengthened)
            {
                string note = L.F("全長を {0:0.00} m から {1:0.00} m に延ばしました（つなぐ先の向きに出すため）。", lengthBefore, working.settings.cableLength);
                ShowMessage(string.IsNullOrEmpty(warning) ? note : note + "\n" + warning, string.IsNullOrEmpty(warning) || isNote ? MessageType.Info : MessageType.Warning);
            }
            else
            {
                ShowMessage(warning, isNote ? MessageType.Info : MessageType.Warning);
            }
            CheckPenetration(false);
            handles.grabbedParticle = -1;
            UpdatePreview();
        }

        // 留めた点の間で、面からこれより浮いていたら知らせる (m)。机の脚から出っぱった天板へ渡る所は 2〜3 cm 浮くのがふつうなので、それより大きく
        private const float FLOAT_NOTICE = 0.04f;

        /// <summary>
        /// 中心線が物を突き抜けていないかを調べ、突き抜けていればお知らせの先頭に書き、Scene ビューに赤い印を出す。
        /// 初期形状を作ったとき（settled = false）と、なじませ終わったとき（true）に呼ぶ
        /// </summary>
        private void CheckPenetration(bool settled)
        {
            handles.penetrations.Clear();
            handles.floats.Clear();
            passedOffers.Clear();
            if (working == null || !working.HasShape) return;
            CableSettings s = working.settings;
            List<CablePenetrationCheck.Hit> hits = CablePenetrationCheck.Find(working.positions, s,
                CableShapeInitializer.EndClearance(s, true), CableShapeInitializer.EndClearance(s, false));
            handles.penetrationNames.Clear();
            foreach (CablePenetrationCheck.Hit hit in hits)
            {
                handles.penetrations.Add(hit.position);
                handles.penetrationNames.Add(hit.objectName);
            }
            string text = CablePenetrationCheck.Describe(hits, settled);
            // なじませたあと、留めた点の間が面から大きく浮いていれば知らせる（面が変わる所を、間の面に留めずにまたいだときに起きる）
            handles.floats.Clear();
            if (settled && hits.Count == 0 && CableFasten.Any(working.controlPoints))
            {
                List<CableFloatCheck.Span> floating = CableFloatCheck.Find(working.positions, working.controlPoints, s, FLOAT_NOTICE);
                foreach (CableFloatCheck.Span span in floating) handles.floats.Add(span.position);
                text = CableFloatCheck.Describe(floating);
            }
            // なじませたあとは、突き抜けが無いことも知らせる（警告が出ないだけでは、調べたのか分からない）
            if (settled && s.collisionMask != 0 && !string.IsNullOrEmpty(simulationStatus))
            {
                statusPenetration = hits.Count == 0 ? PenetrationNote.Clear : PenetrationNote.Found;
                // Collider の無い物は調べられない。クリックが通り抜けた物があれば、言い切らずに断る
                uncollided.RemoveAll(go => go == null || CableProxyCollider.WhyNotSolid(go, s.collisionMask) == null);
                if (hits.Count == 0 && uncollided.Count > 0)
                {
                    statusUnchecked = L.F("（Collider の無い「{0}」{1}は調べていません）", CablePenetrationCheck.DisplayName(uncollided[0].transform), (uncollided.Count > 1 ? L.T("など") : ""));
                }
            }
            // Collider の無い机や機材を、ケーブルがすり抜けていないか（突き抜けの判定は Collider しか見ない）
            List<GameObject> passed = null;
            // 形を作った時点でも調べる（なじませても、Collider の無い物からは押し出されないので、先に知らせる）
            if (hits.Count == 0)
            {
                passed = CableProxyCollider.PassedThrough(working.positions, s, CableShapeInitializer.EndClearance(s, true) + 0.05f, CableShapeInitializer.EndClearance(s, false) + 0.05f);
                if (passed.Count > 0)
                {
                    text = L.F("{0}ケーブルが乗るのは、Collider のある物だけです。このお知らせの上のボタンでケーブル用の Collider を付けると、その上に乗ります（アップロードしたワールドには入りません）。", (settled ? L.F("ケーブルが、Collider の無い{0}をすり抜けています。", OfferNames(passed)) : L.F("いまの形は、Collider の無い{0}を通り抜けています。このままなじませても、すり抜けます。", OfferNames(passed))));
                    if (!string.IsNullOrEmpty(simulationStatus))
                    {
                        // すり抜けているので、「突き抜けている所はありません」とは言わない
                        if (statusPenetration == PenetrationNote.Clear) statusPenetration = PenetrationNote.None;
                        statusPassed += L.F("。ただし、Collider の無い{0}をすり抜けています", OfferNames(passed));
                    }
                }
            }
            if (text != null) ShowMessage(string.IsNullOrEmpty(message) ? text : text + "\n" + message, MessageType.Warning);
            passedOffers.Clear();
            if (passed != null) passedOffers.AddRange(passed);
            SceneView.RepaintAll();
        }

        private void Randomize()
        {
            Edit("Randomize Cable", () => working.settings.seed = new System.Random().Next(1, 1000000));
            Generate(false);
        }

        private void ResetShape()
        {
            runner.Stop();
            Undo.RecordObject(working, "Reset Cable");
            CablePipeline.ResetShape(working);
            SetStatus(null);
            shapeSettled = false;
            UpdatePreview();
        }

        private void StartSimulation()
        {
            if (!working.HasShape) Generate(true);
            if (!working.HasShape) return;
            Undo.RecordObject(working, "Simulate Cable");
            changed = true;
            CableSimulationSolver solver = CablePipeline.CreateSolver(working, editingObject);
            if (solver == null) return;
            // 初期形状についての警告と突き抜けの印は、なじませ始めたら当てはまらなくなるので消す
            ShowMessage(null, MessageType.None);
            handles.penetrations.Clear();
            handles.floats.Clear();
            runner.Start(solver);
        }

        private void OnSimulationUpdated()
        {
            CableSimulationSolver solver = runner.Solver;
            if (solver == null || working == null || !working.HasShape) return;
            if (working.positions.Length == solver.Count) System.Array.Copy(solver.Pos, working.positions, solver.Count);
            SetStatus(L.F("なじませています…（{0} / {1}）", solver.StepCount, solver.MaxSteps));
            UpdatePreview();
            Repaint();
        }

        private void OnSimulationFinished()
        {
            CableSimulationSolver solver = runner.Solver;
            if (solver != null)
            {
                // 回数の上限まで回って終わったときは「終わりました」（「止めました」だと、自分で止めたのか分からない人がいた）
                SetStatus(solver.Converged ? L.T("落ち着きました")
                    : solver.StepCount >= solver.MaxSteps ? L.T("終わりました（計算の上限まで回しました。形はこのまま使えます）") : L.T("止めました"));
            }
            shapeSettled = true;
            CheckPenetration(true);
            EditorUtility.SetDirty(working);
            Repaint();
        }

        /// <summary>
        /// 保存の前に、つなぐ先の記録を今の状態に合わせる。
        /// ウィンドウから保存したケーブルは、以後ウィンドウの設定で作り直すので、スクリプトの接続指定は消す。
        /// </summary>
        private void PrepareRecord()
        {
            Edit("Bake Cable", () =>
            {
                // 見つからなかった記録（Transform が空でパスだけ残っている）は、そのまま残す
                if (startTerminal != null) working.fromPath = CableAutoRouter.GetPath(startTerminal);
                if (endTerminal != null) working.toPath = CableAutoRouter.GetPath(endTerminal);
                working.autoRouted = false;
                working.routeJson = null;
            });
        }

        /// <summary>突き抜けが残ったまま保存しようとしたら、確かめる（知らせが出たまま保存してよいのか迷う人がいた）</summary>
        private bool ConfirmPenetrationBeforeBake()
        {
            if (handles.penetrations.Count == 0) return true;
            string what = handles.penetrationNames.Count > 0 && !string.IsNullOrEmpty(handles.penetrationNames[0]) ? L.F("「{0}」", handles.penetrationNames[0]) : L.T("物");
            return EditorUtility.DisplayDialog(L.T("突き抜けたまま保存しますか"),
                L.F("ケーブルが{0}を突き抜けています（{1} か所。Scene ビューの赤い印）。\n直すときは「やめる」を押し、赤い印の外側に中間点を足して、「重力でなじませる」を押します。", what, handles.penetrations.Count),
                L.T("このまま保存する"), L.T("やめる"));
        }

        private void BakeNew()
        {
            if (!CheckEndsBeforeBake()) return;
            if (!ConfirmPenetrationBeforeBake()) return;
            RestoreEditingObject();
            PrepareRecord();
            CableData asset;
            GameObject go = CableAssetBaker.BakeNew(working, bakeFolder, bakeName, out asset);
            if (go == null)
            {
                ShowMessage(L.T("保存できませんでした。保存先フォルダ（Assets 以下）を確かめてください。"), MessageType.Error);
                return;
            }
            ExitToIdle();
            // 保存したケーブルは選ばない（選択の橙色の縁で、留め具や仕上がりが見えなくなる）。Hierarchy で場所だけ示す
            EditorGUIUtility.PingObject(go);
            ShowMessage(L.F("「{0}」を保存しました（メッシュのアセットと、シーンのオブジェクト）。シーンのファイルは、いつもどおり Ctrl + S で保存してください。", go.name), MessageType.Info);
        }

        private void BakeUpdate()
        {
            if (!CheckEndsBeforeBake()) return;
            if (!ConfirmPenetrationBeforeBake()) return;
            if (!EditorUtility.DisplayDialog(L.T("上書き保存"), L.F("「{0}」を上書きします。", editingAsset.name), L.T("上書きする"), L.T("やめる")))
            {
                return;
            }
            RestoreEditingObject();
            PrepareRecord();
            // 上書きはすぐディスクに保存するので、先にファイルを控える
            CableBackup.Begin(L.F("上書き保存: {0}", editingAsset.name));
            CableBackup.Add(editingAsset);
            GameObject saved = editingObject;
            int penetrationsAtSave = handles.penetrations.Count;
            if (CableAssetBaker.BakeUpdate(working, editingAsset, editingObject))
            {
                string savedName = editingAsset.name;
                ExitToIdle();
                ShowMessage(L.F("「{0}」を上書き保存しました。", savedName), MessageType.Info);
                if (saved != null) EditorGUIUtility.PingObject(saved);
                if (saved != null && penetrationsAtSave == 0) CableSceneInventory.Penetrating.Remove(saved);
            }
            else
            {
                ShowMessage(L.T("保存できませんでした。"), MessageType.Error);
            }
        }

        // ---------- プレビュー ----------

        private void UpdatePreview()
        {
            if (working == null || !working.HasShape)
            {
                stats = new CableMeshStats();
                HidePreview();
                return;
            }
            if (previewObject == null)
            {
                previewObject = EditorUtility.CreateGameObjectWithHideFlags("__CablePreview", HideFlags.HideAndDontSave,
                    typeof(MeshFilter), typeof(MeshRenderer));
            }
            previewMesh = CablePipeline.BuildMesh(working, previewMesh, false, out stats);
            if (previewMesh != null) previewMesh.hideFlags = HideFlags.HideAndDontSave;
            previewObject.GetComponent<MeshFilter>().sharedMesh = previewMesh;
            previewObject.GetComponent<MeshRenderer>().sharedMaterials = CablePipeline.GetMaterials(working, previewMesh);
            previewObject.SetActive(true);

            // 再編集中は、元のオブジェクトを Scene ビュー上だけ隠して二重に見えないようにする（シーンは変更しない）
            EnsureEditingObjectHidden();
            SceneView.RepaintAll();
        }

        /// <summary>
        /// 再編集中の元のオブジェクトを Scene ビューで隠す。シーンを開き直すと隠した状態が外れることがあるので、
        /// 覚えているフラグではなく、実際に隠れているかを見る（外れたままだと、元のケーブルとプレビューが二重に見える）。
        /// </summary>
        private void EnsureEditingObjectHidden()
        {
            if (editingObject == null || previewObject == null || !previewObject.activeSelf) return;
            if (SceneVisibilityManager.instance.IsHidden(editingObject)) return;
            SceneVisibilityManager.instance.Hide(editingObject, false);
            hidEditingObject = true;
            SceneView.RepaintAll();
        }

        private void HidePreview()
        {
            if (previewObject != null) previewObject.SetActive(false);
            RestoreEditingObject();
            SceneView.RepaintAll();
        }

        private void RestoreEditingObject()
        {
            if (hidEditingObject && editingObject != null) SceneVisibilityManager.instance.Show(editingObject, false);
            hidEditingObject = false;
        }

        private void DestroyPreview()
        {
            RestoreEditingObject();
            if (previewObject != null) DestroyImmediate(previewObject);
            if (previewMesh != null) DestroyImmediate(previewMesh);
            previewObject = null;
            previewMesh = null;
        }
    }
}
#endif
