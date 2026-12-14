#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ケーブルを 1 本作っている（または編集している）あいだの状態。
    /// ケーブル生成ウィンドウが 1 つ持つ。Undo に記録するので、ウィンドウとは別のオブジェクトにしてある
    /// （シーンにもアセットにも保存しない。ドメインリロードには耐える）。
    /// </summary>
    internal sealed partial class CableEditSession : ScriptableObject
    {
        /// <summary>段階。待機中は最初の画面を出し、Scene ビューにも何も出さない</summary>
        public enum Stage
        {
            // 何も編集していない
            Idle,
            // 新しいケーブルを作っている
            New,
            // 保存済みのケーブルを編集している
            Edit,
        }

        // 作業中のケーブル（シーンにもアセットにも保存しない。Undo とドメインリロードには耐える）
        public CableData working;
        // 再編集中の保存済みアセットと、そのオブジェクト
        public CableData editingAsset;
        public GameObject editingObject;
        // つなぐ先（指定した端は、位置・向き・回転がこれに従う）。保存するときは階層パスにして CableData に書く
        public Transform startTerminal;
        public Transform endTerminal;
        public string bakeFolder = CableAssetBaker.DEFAULT_FOLDER;
        public string bakeName = CableAssetBaker.DEFAULT_NAME;
        public bool autoGenerate = true;
        // 「種類」の選択。0 はカスタム、1 以上は CablePresets.TYPES の番号 + 1
        // 初めは「電源ケーブル（標準）」。作業用のケーブルを作るときに、この種類を当てる
        public int typeIndex = 1;
        // 読み込んだケーブルの端がつなぐ先とずれていたら true。どちらへ合わせるか決めるまで、その端は自動で合わせない
        public bool holdStart;
        public bool holdEnd;
        public Stage stage;
        // 新規・読み込みのあとに何か変えたら true（やめるときに確かめるため）
        public bool changed;
        // 画面の表示の状態（スクロールの位置と、折りたたみ）。前からウィンドウの状態と一緒に Undo で戻るので、ここに置く
        public Vector2 scroll;
        // 最初の画面（ケーブルの一覧）のスクロールの位置。編集から戻ったときに、一覧の元の所へ戻す
        public Vector2 homeScroll;
        public bool showPhysics;
        public bool showMesh;

        internal const string PREF_FASTEN_TAPE = "TokageWorks.CableGenerator.FastenTapeColor";

        internal SerializedObject serializedWorking;
        internal readonly CableSimulationRunner runner = new CableSimulationRunner();

        internal GameObject previewObject;
        private Mesh previewMesh;
        internal CableMeshStats stats;
        internal string message;
        internal MessageType messageType = MessageType.None;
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
        internal bool shapeSettled;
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

        /// <summary>なじませた形が設定の変更で戻り、もう一度なじませるのを待っているか（進み具合の行と「重力でなじませる」を目立たせる）</summary>
        internal bool NeedsResimulate => statusIsResetNotice && !string.IsNullOrEmpty(simulationStatus) && !runner.IsRunning;

        /// <summary>
        /// 編集の画面を開くとき、画面をいちばん上から始める（前の編集で下まで送ったままだと、途中から始まって上の欄に気づかない）。
        /// 最初の画面の位置は覚えておき、戻ったときに元の所を出す
        /// </summary>
        private void ScrollToTopForEditing()
        {
            if (stage == Stage.Idle) homeScroll = scroll;
            scroll = Vector2.zero;
        }

        /// <summary>進み具合の行に出す文</summary>
        internal string StatusText
        {
            get
            {
                if (string.IsNullOrEmpty(simulationStatus)) return simulationStatus;
                string check = statusPenetration == PenetrationNote.Clear ? L.T("。机や機材を突き抜けている所はありません")
                    : statusPenetration == PenetrationNote.Found ? L.T("。突き抜けている所があります（下のお知らせ）") : "";
                return simulationStatus + check + statusUnchecked + statusPassed;
            }
        }

        internal void EnsureWorking()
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
        internal bool hidTools;

        /// <summary>
        /// 編集中は、Unity の移動・回転ツールを隠す。選んであるオブジェクト（編集で開いたケーブルや、つなぐ先）の矢印が
        /// ケーブルの端と同じ所に出て、端を動かすつもりでオブジェクトを動かしてしまうため。編集を終えたら戻す
        /// </summary>
        internal void HideUnityTools(bool hide)
        {
            if (hide == hidTools) return;
            Tools.hidden = hide;
            hidTools = hide;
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
        internal void ResolveHeldEnd(bool isStart, bool moveTerminal)
        {
            Transform terminal = isStart ? startTerminal : endTerminal;
            if (terminal == null) return;
            runner.Stop();
            Undo.RecordObjects(new Object[] { this, working }, "Align Cable End");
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
        internal void SetTerminal(bool isStart, Transform terminal)
        {
            if (terminal != null && !terminal.gameObject.scene.IsValid())
            {
                ShowMessage(L.T("つなぐ先には、シーンの中のオブジェクトを指定してください。"), MessageType.Warning);
                return;
            }
            runner.Stop();
            Undo.RecordObjects(new Object[] { this, working }, "Set Cable Terminal");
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
                if (scene.IsPlacingEnd)
                {
                    scene.StopPlacing();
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
        internal void OnFollowPicked(GameObject cable)
        {
            if (cable == editingObject)
            {
                scene.ShowNotice(L.T("編集中のケーブル自身には沿わせられません。ほかのケーブルをクリックしてください"));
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
                scene.ShowNotice(error);
                return;
            }
            int existing = cps.Count - 2;
            if (existing > 0 && !confirm(L.T("ほかのケーブルに沿わせる"),
                    L.F("今ある中間点・留める点・巻きつけ・沿わせた経路（あわせて {0} 個）を消して、「{1}」に沿う経路に置き換えます。", existing, cable.name), L.T("置き換える"), L.T("やめる")))
            {
                return;
            }
            Edit("Follow Cable", () => CableFollow.Apply(working, path, side, cable.name));
            scene.ClearSelection();
            scene.StopPlacing();
            OnControlPointsChanged();
            // どこまで沿ったかは見ただけでは分かりにくい。長さと、沿わない所がどこかを知らせる
            ShowMessage(L.F("「{0}」の横に {1:0.00} m 沿わせました。始点と終点の近くは沿わずに、それぞれの端へ向かいます。", cable.name, CableMath.PolylineLength(path, path.Length)), MessageType.Info);
        }

        /// <summary>
        /// 束ねる相手のケーブルがクリックされた。相手の留める点の横に、太さぶんずらして留める点を置く
        /// （今ある中間点は、沿わせるときと同じく置き換える）
        /// </summary>
        internal void OnBundlePicked(GameObject cable)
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
                CableSceneQueries.ProbeSurface(s, from, direction, distance, out point, out hitNormal);
            List<CableControlPoint> pins;
            string error;
            if (!CableBundle.TryBuild(leader.controlPoints, cable.transform.localToWorldMatrix, leader.settings, CableFollow.HalfWidth(s), s.Radius,
                    cps[0].position, cps[cps.Count - 1].position, occupied, probe, out pins, out error))
            {
                scene.ShowNotice(error);
                return;
            }
            int existing = cps.Count - 2;
            if (existing > 0 && !confirm(L.T("ほかのケーブルと束ねる"),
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
            scene.ClearSelection();
            scene.StopPlacing();
            OnControlPointsChanged();
            ShowMessage(L.F("「{0}」の留めた所の横に、{1} か所で留めました。束ねるのは置くときだけで、あとで「{2}」を直しても、ついて来ません。要らない所は、その点を選んで消せます。", cable.name, pins.Count, cable.name), MessageType.Info);
        }

        /// <summary>クリックして置いた端のすぐ近くに目印があった。その端をつなぐ先に従わせる</summary>
        internal void OnTerminalFound(bool isStart, Transform terminal)
        {
            if (terminal == null || (isStart ? startTerminal : endTerminal) != null) return;
            // SetTerminal は置くモードを終わらせる。始点のあと続けて終点を置けるよう、モードは戻す
            bool placingLastEnd = scene.IsPlacingLastEnd;
            SetTerminal(isStart, terminal);
            if ((isStart ? startTerminal : endTerminal) != terminal) return;
            if (placingLastEnd && endTerminal == null) scene.PlaceLastEnd();
            // 形を作り直したときの知らせ（長さの注意など）が出ていれば、その前に足す
            string note = L.F("{0}を「{1}」につなぎました。機材を動かしても、最初の画面で合わせ直せます（つながないときは「外す」）。", (isStart ? L.T("始点") : L.T("終点")), terminal.name);
            bool hasMessage = !string.IsNullOrEmpty(message);
            ShowMessage(hasMessage ? note + "\n" + message : note, hasMessage && messageType == MessageType.Warning ? MessageType.Warning : MessageType.Info);
        }

        /// <summary>
        /// 差し込み口の目印のある所に端を置いたが、目印から外れていた。つながっていないことと、つなぎ直し方を知らせる
        /// （機材の面に置いたつもりで、機材を動かしたら端が残る、ということが起きないように）
        /// </summary>
        internal void OnTerminalMissed(bool isStart)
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
        internal bool SyncTerminals()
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

        internal void ShowMessage(string text, MessageType type)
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
        internal List<GameObject> CurrentOffers()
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
        internal void OnColliderMissing(GameObject target, string placedOn)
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
        internal static string OfferNames(List<GameObject> targets)
        {
            string first = L.F("「{0}」", CablePenetrationCheck.DisplayName(targets[0].transform));
            return targets.Count > 1 ? L.F("{0}など {1} 個", first, targets.Count) : first;
        }

        /// <summary>colliderOffers の物に、ケーブル用の Collider を付ける</summary>
        internal void AddOfferedColliders()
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
        internal void Edit(string undoName, System.Action action)
        {
            Undo.RecordObject(working, undoName);
            action();
            changed = true;
            RefreshTypeIndex();
            serializedWorking.Update();
        }

        /// <summary>編集をやめて待機に戻る。作業中の点と形は捨てる（保存済みのケーブルは変えない）</summary>
        internal void ExitToIdle()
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
            scene.ClearSelection();
            scene.StopPlacing();
            SetStatus(null);
            shapeSettled = false;
            if (stage != Stage.Idle) scroll = homeScroll;
            stage = Stage.Idle;
            changed = false;
            MarkHomeDirty();
            if (serializedWorking != null) serializedWorking.Update();
            Repaint();
        }

        /// <summary>
        /// プリセットの欄を、いまの値に合わせる。プリセットの値から外れたら「カスタム」にする
        /// （保存して開き直したときの表示と同じにする。端子・カール・3 本並びを変えたときも、その場で変わる）
        /// </summary>
        internal void RefreshTypeIndex()
        {
            if (working == null) return;
            if (typeIndex > 0 && typeIndex <= CablePresets.TYPES.Length && CablePresets.Matches(working.settings, typeIndex - 1)) return;
            typeIndex = CablePresets.FindMatchingType(working.settings) + 1;
        }

        /// <summary>「キャンセル」。変えたものがあれば、捨ててよいか確かめる</summary>
        internal void Cancel()
        {
            if (changed && !confirm(L.T("キャンセル"), L.T("変更を保存していません。保存せずに最初の画面へ戻りますか？"), L.T("保存せずに戻る"), L.T("編集を続ける"))) return;
            ShowMessage(null, MessageType.None);
            ExitToIdle();
        }

        /// <summary>
        /// 始点と終点を入れ替える。端子の設定は始点・終点のまま残るので、端子の付く端が反対になる
        /// （片側だけに端子が付く種類で、置く順を逆にしたとき）。経路とつなぐ先は、向きを逆にして残す
        /// </summary>
        internal void SwapEnds()
        {
            if (working.controlPoints.Count < 2) return;
            runner.Stop();
            Undo.RecordObjects(new Object[] { this, working }, "Swap Cable Ends");
            working.ReverseEnds();
            Transform keepTerminal = startTerminal;
            startTerminal = endTerminal;
            endTerminal = keepTerminal;
            bool keepHold = holdStart;
            holdStart = holdEnd;
            holdEnd = keepHold;
            changed = true;
            scene.ClearSelection();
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

        internal void StartNew()
        {
            ForgetLeftType();
            runner.Stop();
            RestoreEditingObject();
            Undo.RecordObjects(new Object[] { this, working }, "New Cable");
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
            scene.ClearSelection();
            scene.PlaceStart();
            SetStatus(null);
            shapeSettled = false;
            ScrollToTopForEditing();
            stage = Stage.New;
            changed = false;
            ShowMessage(null, MessageType.None);
            serializedWorking.Update();
            UpdatePreview();
        }

        internal void LoadSelected(GameObject selected)
        {
            CableData asset;
            if (!CableAssetBaker.TryFindAsset(selected, out asset)) return;
            runner.Stop();
            RestoreEditingObject();
            Undo.RecordObjects(new Object[] { this, working }, "Load Cable");
            CableAssetBaker.LoadToWorking(asset, selected, working);
            // つなぐ先は、このケーブルから見て探す。だから、探す前に編集の相手を入れておく
            editingAsset = asset;
            editingObject = selected;
            ResolveTerminals();
            // 種類を選んだままのケーブルなら、その種類を出す（0 はカスタム）
            typeIndex = CablePresets.FindMatchingType(working.settings) + 1;
            ForgetLeftType();
            bakeName = asset.name;
            string folder = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(asset));
            if (!string.IsNullOrEmpty(folder)) bakeFolder = folder.Replace('\\', '/');
            scene.ClearSelection();
            scene.StopPlacing();
            SetStatus(null);
            shapeSettled = working != null && working.HasShape;
            // 保存した端がつなぐ先とずれていたら、黙って合わせない。どちらへ合わせるかは人が決める
            holdStart = !CableAutoRouter.MeasureEnd(working, true, startTerminal).Matches;
            holdEnd = !CableAutoRouter.MeasureEnd(working, false, endTerminal).Matches;
            ScrollToTopForEditing();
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

        internal void OnControlPointsChanged()
        {
            changed = true;
            RefreshShape();
            Repaint();
        }

        internal void OnShapeEdited()
        {
            // つまんで直した印。作り直しの前に「手で直した形が消える」と知らせるために残す
            working.shapeEdited = true;
            changed = true;
            UpdatePreview();
        }

        /// <summary>設定や制御点が変わったあとの更新。長さの自動を当てて、形を作り直す（自動で作り直さない設定なら表示だけ）</summary>
        internal void RefreshShape()
        {
            if (working.ApplyAutoLength()) serializedWorking.Update();
            if (autoGenerate) Generate(false);
            else UpdatePreview();
        }

        internal void Generate(bool recordUndo)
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
            scene.ClearGrab();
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
            scene.Penetrations.Clear();
            scene.Floats.Clear();
            passedOffers.Clear();
            if (working == null || !working.HasShape) return;
            CableSettings s = working.settings;
            List<CablePenetrationCheck.Hit> hits = CablePenetrationCheck.Find(working.positions, s,
                CableShapeInitializer.EndClearance(s, true), CableShapeInitializer.EndClearance(s, false));
            scene.PenetrationNames.Clear();
            foreach (CablePenetrationCheck.Hit hit in hits)
            {
                scene.Penetrations.Add(hit.position);
                scene.PenetrationNames.Add(hit.objectName);
            }
            string text = CablePenetrationCheck.Describe(hits, settled);
            // なじませたあと、留めた点の間が面から大きく浮いていれば知らせる（面が変わる所を、間の面に留めずにまたいだときに起きる）
            scene.Floats.Clear();
            if (settled && hits.Count == 0 && CableFasten.Any(working.controlPoints))
            {
                List<CableFloatCheck.Span> floating = CableFloatCheck.Find(working.positions, working.controlPoints, s, FLOAT_NOTICE);
                foreach (CableFloatCheck.Span span in floating) scene.Floats.Add(span.position);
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

        internal void Randomize()
        {
            Edit("Randomize Cable", () => working.settings.seed = new System.Random().Next(1, 1000000));
            Generate(false);
        }

        internal void ResetShape()
        {
            runner.Stop();
            Undo.RecordObject(working, "Reset Cable");
            CablePipeline.ResetShape(working);
            SetStatus(null);
            shapeSettled = false;
            UpdatePreview();
        }

        internal void StartSimulation()
        {
            if (!working.HasShape) Generate(true);
            if (!working.HasShape) return;
            Undo.RecordObject(working, "Simulate Cable");
            changed = true;
            CableSimulationSolver solver = CablePipeline.CreateSolver(working, editingObject);
            if (solver == null) return;
            // 初期形状についての警告と突き抜けの印は、なじませ始めたら当てはまらなくなるので消す
            ShowMessage(null, MessageType.None);
            scene.Penetrations.Clear();
            scene.Floats.Clear();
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
        internal void PrepareRecord()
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
            if (scene.Penetrations.Count == 0) return true;
            string what = scene.PenetrationNames.Count > 0 && !string.IsNullOrEmpty(scene.PenetrationNames[0]) ? L.F("「{0}」", scene.PenetrationNames[0]) : L.T("物");
            return confirm(L.T("突き抜けたまま保存しますか"),
                L.F("ケーブルが{0}を突き抜けています（{1} か所。Scene ビューの赤い印）。\n直すときは「やめる」を押し、赤い印の外側に中間点を足して、「重力でなじませる」を押します。", what, scene.Penetrations.Count),
                L.T("このまま保存する"), L.T("やめる"));
        }

        internal void BakeNew()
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

        internal void BakeUpdate()
        {
            if (!CheckEndsBeforeBake()) return;
            if (!ConfirmPenetrationBeforeBake()) return;
            if (!confirm(L.T("上書き保存"), L.F("「{0}」を上書きします。", editingAsset.name), L.T("上書きする"), L.T("やめる")))
            {
                return;
            }
            RestoreEditingObject();
            PrepareRecord();
            // 上書きはすぐディスクに保存するので、先にファイルを控える
            CableBackup.Begin(L.F("上書き保存: {0}", editingAsset.name));
            CableBackup.Add(editingAsset);
            GameObject saved = editingObject;
            int penetrationsAtSave = scene.Penetrations.Count;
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

        internal void UpdatePreview()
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

        // ---------- ウィンドウとの受け渡し ----------

        /// <summary>知らせの再描画を頼む（ウィンドウが受ける）</summary>
        internal event System.Action RepaintRequested;
        /// <summary>最初の画面の一覧を測り直すよう頼む（ウィンドウが受ける）</summary>
        internal event System.Action HomeChanged;
        /// <summary>確かめのダイアログ（OK なら true）。テストは差し替える</summary>
        internal System.Func<string, string, string, string, bool> confirm = EditorUtility.DisplayDialog;
        /// <summary>Scene ビューへの頼みごとの相手。つながっていないあいだは、何もしない既定のもの</summary>
        internal ICableSceneView scene = new NoScene();

        private void Repaint()
        {
            if (RepaintRequested != null) RepaintRequested();
        }

        private void MarkHomeDirty()
        {
            if (HomeChanged != null) HomeChanged();
        }

        /// <summary>ウィンドウが開いたとき、Scene ビューの相手とシミュレーション・控えの知らせにつなぐ</summary>
        internal void Attach(ICableSceneView view)
        {
            scene = view;
            runner.Updated += OnSimulationUpdated;
            runner.Finished += OnSimulationFinished;
            CableBackup.Restored += OnBackupRestored;
        }

        /// <summary>ウィンドウが閉じるとき、つないだものを外して、プレビューを片付ける</summary>
        internal void Detach()
        {
            HideUnityTools(false);
            runner.Stop();
            runner.Updated -= OnSimulationUpdated;
            runner.Finished -= OnSimulationFinished;
            CableBackup.Restored -= OnBackupRestored;
            DestroyPreview();
            scene = new NoScene();
        }

        /// <summary>Undo / Redo のあと。つなぐ先を探し直し、形を出し直す</summary>
        internal void OnUndoRedo()
        {
            if (working == null) return;
            MarkHomeDirty();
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

        /// <summary>つなぐ先が動いたら、形を作り直す（ウィンドウの更新から、待機でないときに呼ぶ。1 秒に 10 回ほど）</summary>
        internal void Tick()
        {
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

        /// <summary>ウィンドウを開かないときの、Scene ビューの代わり（何もしない）</summary>
        private sealed class NoScene : ICableSceneView
        {
            public bool IsPlacingEnd => false;
            public bool IsPlacingLastEnd => false;
            public void PlaceStart() { }
            public void PlaceLastEnd() { }
            public void StopPlacing() { }
            public void ClearSelection() { }
            public void ClearGrab() { }
            public void ShowNotice(string text) { }
            public List<Vector3> Penetrations { get; } = new List<Vector3>();
            public List<string> PenetrationNames { get; } = new List<string>();
            public List<Vector3> Floats { get; } = new List<Vector3>();
        }
    }
}
#endif
