#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// Scene ビュー上の操作。制御点の配置・移動と、できあがった形を手でつまんで直す操作を受け持つ。
    /// </summary>
    public class CableSceneHandles : ICableSceneView
    {
        public enum Mode
        {
            None,
            PlaceStart,
            PlaceEnd,
            AddPoint,
            Grab,
            // 棒を 2 か所クリックして、巻きつけの中間点を足す（既存の値の後ろに足している）
            PickWrap,
            // 保存したケーブルをクリックして、それに沿わせる
            PickFollow,
            // クリックした所でケーブルを面に留める（留める点を足す）
            AddFastened,
            // 留めて保存したケーブルをクリックして、その横に束ねて留める
            PickBundle,
        }

        public Mode mode = Mode.None;
        public int selectedPoint = -1;
        public int grabbedParticle = -1;
        // 中心線が物を突き抜けている所（ウィンドウが調べて入れる）。赤い印を出す
        public readonly List<Vector3> penetrations = new List<Vector3>();
        // penetrations と同じ並びの、突き抜けている物の名前（赤い印の横に出す。知らせの名前がどの物か分かるように）
        public readonly List<string> penetrationNames = new List<string>();
        // 留めた点の間で、ケーブルが面から浮いている所（ウィンドウが調べて入れる）。橙の印を出す
        public readonly List<Vector3> floats = new List<Vector3>();
        // 留める点の札を「区間 N」で出す（かんたんのとき。ウィンドウが入れる）
        public bool sectionLabels;
        // 点と札を出さない（保存する前に、留め具やケーブルの仕上がりだけを見る）。何かを置き始めたら戻す
        public bool hideOverlay;
        // つまんだとき一緒に動く範囲（ケーブルに沿った長さ, m）
        public float grabRadius = 0.15f;
        // つなぐ先に従っている端。位置・向き・回転を Scene ビューから変えさせない
        public bool startLocked;
        public bool endLocked;
        // つなぐ先に従っている端の、つなぐ先そのもの（表示と、ずれの判定に使う。Scene ビューからは動かさない）
        // （端とつなぐ先がずれていて、どちらへ合わせるか決めていないあいだは null）
        public Transform startTerminal;
        public Transform endTerminal;
        // 編集中のケーブル（保存したもの）。自分自身には沿わせられないので、沿わせる候補から外す
        public GameObject followExclude;
        // 「留める点を足す」で足す留め具の種類と、自動で留める間隔 (m。0 なら、クリックした所だけ)。ウィンドウが入れる
        public CableFastenerType fastenType = CableFastenerType.Tape;
        public float fastenInterval = 0.5f;

        // 制御点が変わった（形の作り直しが必要）
        public event Action ControlPointsChanged;
        /// <summary>つなぐ先につないだ端を、Scene ビューで動かした（true = 始点）。ウィンドウは、その端を「つなぐ先と離れている」扱いにする</summary>
        public System.Action<bool> LockedEndMoved;
        // 形を直接動かした（メッシュの更新だけでよい）
        public event Action ShapeEdited;
        // ウィンドウ側の表示を更新してほしい
        public event Action StateChanged;
        // クリックして置いた端のすぐ近くに、つなぐ先にできる目印があった（始点なら true、見つけた目印）
        public event Action<bool, Transform> TerminalFound;
        // 沿わせるケーブル（保存したケーブルのオブジェクト）をクリックした
        public event Action<GameObject> FollowPicked;
        /// <summary>束ねて留める相手のケーブルがクリックされた</summary>
        public event Action<GameObject> BundlePicked;
        // 差し込み口の目印のある所に端を置いたが、どの目印からも外れていた（始点なら true）
        public event Action<bool> TerminalMissed;
        /// <summary>
        /// クリックした所に見えている物に、ケーブルが当たる Collider が無かった（物、置いた先の名前）。
        /// 置いた先が null なら、どこにも置けなかった（留める点）
        /// </summary>
        public event Action<GameObject, string> ColliderMissing;

        // クリックした所からこの距離までにある目印を、つなぐ先にする (m)
        public const float TERMINAL_SNAP_DISTANCE = 0.03f;
        // 端を置いているあいだ、マウスの下の物の、この距離までにある差し込み口の目印を見せる (m)
        public const float TERMINAL_REVEAL_DISTANCE = 0.6f;
        private static readonly Color PORT_COLOR = new Color(0.35f, 0.85f, 1f);
        private static readonly Color PORT_SNAP_COLOR = new Color(0.3f, 1f, 0.4f);
        private static readonly Color PORT_USED_COLOR = new Color(0.6f, 0.6f, 0.6f);

        private static readonly Color START_COLOR = new Color(0.3f, 0.9f, 0.4f);
        private static readonly Color END_COLOR = new Color(1f, 0.4f, 0.35f);
        private static readonly Color PINNED_COLOR = new Color(1f, 0.85f, 0.2f);
        private static readonly Color GUIDE_COLOR = new Color(0.3f, 0.8f, 1f);
        private static readonly Color WRAP_COLOR = new Color(1f, 0.55f, 0.9f);
        private static readonly Color FOLLOW_COLOR = new Color(0.55f, 1f, 0.75f);
        private static readonly Color FASTEN_COLOR = new Color(1f, 0.6f, 0.25f);

        // 棒を選んでいる途中の状態。1 か所目（巻き始め）を置いたら wrapStartPicked が true になる
        private bool wrapStartPicked;
        private Vector3 wrapAxisStart;
        private float wrapStartRadius;
        // マウスの下の棒（マウスが動いたときだけ調べ直す）
        private bool rodHover;
        private Vector3 rodAxisPoint;
        private float rodRadius;
        private Vector3 rodSurfacePoint;
        // 最後にマウスの下を調べた時刻。マウスを動かしているあいだ、調べる回数を抑える
        private double rodPickTime;
        // マウスの下の、沿わせられるケーブル（保存したケーブル）と、その形
        private GameObject followHover;
        private Vector3[] followHoverPath;
        // 沿わせられるケーブルの候補と、その形（沿わせるモードに入ったときに集める）
        private readonly List<GameObject> followCandidates = new List<GameObject>();
        private readonly List<Vector3[]> followCandidatePaths = new List<Vector3[]>();
        // ケーブルは細く、真上を押すのは難しい。マウスからこの画素数までのケーブルを、押したものとみなす
        private const float FOLLOW_PICK_PIXELS = 12f;
        private const double ROD_PICK_INTERVAL = 0.08;
        // 受け付けなかったクリックの理由。案内の場所に、しばらく出す
        private string notice;
        private Vector2 pointerPosition;
        private bool hasPointer;
        private double noticeUntil;
        private const double NOTICE_SECONDS = 4.0;
        // 巻き始めと巻き終わりで、棒の太さがこの倍率より違ったら、別の物をクリックしたとみなす
        private const float ROD_RADIUS_RATIO = 3f;
        // 端を置いているあいだの、マウスの下の物と、その物から親を TERMINAL_SEARCH_PARENTS 段までたどった段ごとの目印
        // （目印を集め直すのは、マウスの下の物が変わったときだけ）
        private GameObject portHoverObject;
        private readonly List<List<Transform>> portScopes = new List<List<Transform>>();
        // 見せている目印と、いまクリックしたらつながる目印
        private readonly List<Transform> portShown = new List<Transform>();
        private Transform portSnap;
        // 置いている端の端子（つなぐ先に合う端子と違えば、押す前に札で知らせる）
        private CableConnectorType portConnector;
        // ほかの保存したケーブルがつないでいる目印と、そのケーブルの名前（端を置くモードに入ったときに集める）
        private readonly Dictionary<Transform, string> portUsedBy = new Dictionary<Transform, string>();

        // 点の名前の札。明るい床の上でも読めるよう、背景つきにする
        private static GUIStyle labelStyle;
        private static Texture2D labelBackground;
        private static GUIStyle LabelStyle
        {
            get
            {
                // テクスチャはドメインリロードやシーンの切り替えで消えることがあるので、無ければ作り直す
                if (labelStyle == null || labelBackground == null)
                {
                    labelBackground = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                    labelBackground.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.7f));
                    labelBackground.Apply();
                    labelStyle = new GUIStyle(EditorStyles.miniLabel)
                    {
                        fontSize = 11,
                        padding = new RectOffset(4, 4, 1, 2),
                    };
                    labelStyle.normal.textColor = Color.white;
                    labelStyle.normal.background = labelBackground;
                }
                return labelStyle;
            }
        }

        public void OnSceneGUI(SceneView view, CableData data)
        {
            if (data == null) return;
            Event e = Event.current;

            if (mode != Mode.None) hideOverlay = false;
            if (hideOverlay)
            {
                DrawPenetrations();
                return;
            }
            DrawBasePath(data);
            DrawPenetrations();
            if (mode == Mode.Grab) DrawGrab(data);
            else DrawControlPoints(data, IsPlacing);

            if (mode == Mode.PickWrap)
            {
                HandleWrapPick(view, data, e);
            }
            else if (mode == Mode.PickFollow || mode == Mode.PickBundle)
            {
                HandleFollowPick(view, data, e);
            }
            else if (IsPlacing)
            {
                HandlePlacement(view, data, e);
            }
            if (mode != Mode.None && e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                SetMode(Mode.None);
                e.Use();
            }
            DrawHint(view, data);
        }

        /// <summary>突き抜けている所に、赤い輪と「突き抜け」の字を出す</summary>
        private void DrawPenetrations()
        {
            if (Event.current.type != EventType.Repaint || (penetrations.Count == 0 && floats.Count == 0)) return;
            Color old = Handles.color;
            Handles.color = FASTEN_COLOR;
            foreach (Vector3 p in floats)
            {
                float size = HandleUtility.GetHandleSize(p) * 0.15f;
                Handles.DrawWireDisc(p, SceneView.currentDrawingSceneView != null ? SceneView.currentDrawingSceneView.camera.transform.forward : Vector3.up, size, 3f);
                Handles.Label(p + Vector3.up * size * 1.4f, L.T("面から浮いている"), PenetrationStyle);
            }
            Handles.color = Color.red;
            for (int k = 0; k < penetrations.Count; k++)
            {
                Vector3 p = penetrations[k];
                float size = HandleUtility.GetHandleSize(p) * 0.15f;
                Handles.DrawWireDisc(p, SceneView.currentDrawingSceneView != null ? SceneView.currentDrawingSceneView.camera.transform.forward : Vector3.up, size, 3f);
                string what = k < penetrationNames.Count && !string.IsNullOrEmpty(penetrationNames[k]) ? L.F("「{0}」を突き抜け", penetrationNames[k]) : L.T("突き抜け");
                Handles.Label(p + Vector3.up * size * 1.4f, what, PenetrationStyle);
            }
            Handles.color = old;
        }

        private static GUIStyle penetrationStyle;
        private static GUIStyle PenetrationStyle
        {
            get
            {
                if (penetrationStyle == null)
                {
                    penetrationStyle = new GUIStyle(EditorStyles.boldLabel);
                    penetrationStyle.normal.textColor = new Color(1f, 0.3f, 0.3f);
                }
                return penetrationStyle;
            }
        }

        private bool IsPlacing => mode == Mode.PlaceStart || mode == Mode.PlaceEnd || mode == Mode.AddPoint || mode == Mode.PickWrap || mode == Mode.PickFollow || mode == Mode.AddFastened || mode == Mode.PickBundle;

        public void SetMode(Mode next)
        {
            mode = next;
            notice = null;
            wrapStartPicked = false;
            rodHover = false;
            followHover = null;
            followHoverPath = null;
            CollectFollowCandidates();
            ClearPorts();
            CollectUsedPorts();
            if (mode != Mode.Grab) grabbedParticle = -1;
            if (StateChanged != null) StateChanged();
            SceneView.RepaintAll();
        }

        // ---------- 表示 ----------

        private static void DrawBasePath(CableData data)
        {
            var cps = data.controlPoints;
            if (cps.Count < 2) return;
            Handles.color = new Color(1f, 1f, 1f, 0.35f);
            Vector3 prev = cps[0].position;
            for (int i = 1; i < cps.Count; i++)
            {
                Handles.DrawDottedLine(prev, cps[i].position, 4f);
                prev = cps[i].position;
                if (i < cps.Count - 1 && CableFollow.IsValid(cps[i]))
                {
                    // 沿わせた区間は、その経路をたどる
                    Vector3[] path = cps[i].followPath;
                    for (int k = 1; k < path.Length; k++) Handles.DrawDottedLine(path[k - 1], path[k], 4f);
                    prev = path[path.Length - 1];
                }
                else if (i < cps.Count - 1 && CableWrap.IsValid(cps[i]))
                {
                    // 巻きつけは、棒の軸に沿って巻き終わりまで進む
                    Handles.DrawDottedLine(prev, cps[i].wrapEnd, 4f);
                    prev = cps[i].wrapEnd;
                }
            }
        }

        /// <summary>巻きつけの範囲（棒の軸と、両端の輪）を描く</summary>
        private static void DrawWrapRange(Vector3 start, Vector3 end, float radius)
        {
            Vector3 axis = end - start;
            if (axis.sqrMagnitude < 1e-10f) return;
            Handles.DrawLine(start, end);
            Handles.DrawWireDisc(start, axis, radius);
            Handles.DrawWireDisc(end, axis, radius);
        }

        /// <param name="placing">クリックで点を置いている最中。点のハンドルがクリックを奪わないよう、表示だけにする</param>
        private void DrawControlPoints(CableData data, bool placing)
        {
            var cps = data.controlPoints;
            for (int i = 0; i < cps.Count; i++)
            {
                CableControlPoint cp = cps[i];
                bool isStart = i == 0;
                bool isEnd = i == cps.Count - 1 && cps.Count > 1;
                Vector3 pos = cp.position;
                float size = HandleUtility.GetHandleSize(pos) * 0.09f;
                bool isWrap = !isStart && !isEnd && cp.wrap;
                bool isFollow = !isStart && !isEnd && CableFollow.IsValid(cp);
                bool isFastened = CableFasten.IsValid(cps, i);
                Handles.color = isStart ? START_COLOR : isEnd ? END_COLOR : isFollow ? FOLLOW_COLOR : isWrap ? WRAP_COLOR : isFastened ? FASTEN_COLOR : cp.pinned ? PINNED_COLOR : GUIDE_COLOR;
                if (isWrap && Event.current.type == EventType.Repaint) DrawWrapRange(cp.position, cp.wrapEnd, cp.wrapRadius);
                if (isFollow && Event.current.type == EventType.Repaint) Handles.DrawAAPolyLine(3f, cp.followPath);

                bool locked = (isStart && startLocked) || (isEnd && endLocked);
                if (placing)
                {
                    if (Event.current.type == EventType.Repaint)
                    {
                        Handles.SphereHandleCap(0, pos, Quaternion.identity, size, EventType.Repaint);
                    }
                }
                else if (i == selectedPoint)
                {
                    if (Event.current.type == EventType.Repaint)
                    {
                        Handles.SphereHandleCap(0, pos, Quaternion.identity, size, EventType.Repaint);
                    }
                    // つなぐ先（差し込み口）につないだ端も、動くのはケーブルの端だけ。つなぐ先は機材に付いた物なので、ここでは動かさない。
                    // 動かした端はつなぐ先から離れ、ウィンドウに「離れています」と寄せ方のボタンが出る（LockedEndMoved）
                    // 沿わせた区間は動かさない（動かすと元のケーブルから離れる。沿わせ直すか、消す）
                    if (!isFollow)
                    {
                        EditorGUI.BeginChangeCheck();
                        Vector3 moved = Handles.PositionHandle(pos, Quaternion.identity);
                        if (EditorGUI.EndChangeCheck())
                        {
                            MovePoint(data, i, moved);
                        }
                    }
                    if (isFastened) DrawFastenDirectionHandle(data, i, size);
                    if ((isStart || isEnd) && cp.useDirection)
                    {
                        DrawDirectionHandle(data, cp, size, locked);
                        DrawRollHandle(data, cp, isStart, size, locked);
                    }
                    if (isWrap)
                    {
                        // 巻き終わりの位置も動かせる
                        EditorGUI.BeginChangeCheck();
                        Vector3 movedEnd = Handles.PositionHandle(cp.wrapEnd, Quaternion.identity);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(data, "Move Cable Wrap");
                            cp.wrapEnd = movedEnd;
                            if (ControlPointsChanged != null) ControlPointsChanged();
                        }
                        Handles.Label(cp.wrapEnd + Vector3.up * size * 4f, L.T("巻き終わり"), LabelStyle);
                    }
                }
                else if (Handles.Button(pos, Quaternion.identity, size, size * 1.4f, Handles.SphereHandleCap))
                {
                    selectedPoint = i;
                    if (StateChanged != null) StateChanged();
                }
                // L字のプラグは、選んでいなくてもケーブルの出る向きを見せる（向きのボタンを押したときの手がかり）
                if (i != selectedPoint && (isStart || isEnd) && Event.current.type == EventType.Repaint)
                {
                    DrawLExitArrow(data, cp, isStart, size);
                }

                string label = isStart ? L.T("始点") : isEnd ? L.T("終点") : (isFollow ? L.T("沿う ") : isWrap ? L.T("巻きつけ ") : isFastened ? L.T("留め ") : cp.pinned ? L.T("固定 ") : L.T("中間 ")) + i;
                // かんたんでは、留める点を「区間」で呼ぶ（ウィンドウの行と同じ名前）
                if (isFastened && sectionLabels) label = L.F("区間 {0}", CableFasten.SectionNumber(data.controlPoints, i, data.settings.Radius));
                if (locked) label += L.T("（つなぐ先）");
                // 留める点は数が多い。札は、置いているあいだと選んだ点にだけ出す（札で留め具が隠れないように）
                if (isFastened && i != selectedPoint && mode != Mode.AddFastened) continue;
                Handles.Label(pos + Vector3.up * size * 4f, label, LabelStyle);
            }
        }

        /// <summary>留める点を、動かした先の面に乗せ直す。近くに面が無ければ、位置だけ動かす</summary>
        /// <summary>
        /// 選んだ点を、矢印で動かした先へ移す。つなぐ先（差し込み口）につないだ端でも、動くのはケーブルの端だけで、
        /// つなぐ先の Transform には触らない（LockedEndMoved で、ウィンドウに「離れた」ことだけを伝える）
        /// </summary>
        public void MovePoint(CableData data, int index, Vector3 moved)
        {
            List<CableControlPoint> cps = data.controlPoints;
            if (index < 0 || index >= cps.Count) return;
            CableControlPoint cp = cps[index];
            bool isStart = index == 0;
            bool isEnd = index == cps.Count - 1 && cps.Count > 1;
            Undo.RecordObject(data, "Move Cable Point");
            if (((isStart && startLocked) || (isEnd && endLocked)) && LockedEndMoved != null) LockedEndMoved(isStart);
            if (CableFasten.IsValid(cps, index))
            {
                // 留める点は、動かした先の面に乗せ直す（面から離さない）
                Reseat(cp, moved, data.settings);
            }
            else
            {
                cp.position = moved;
                // 動かしたら、置いたときの面の法線はもう当てにならない
                cp.surfaceNormal = Vector3.zero;
            }
            if (ControlPointsChanged != null) ControlPointsChanged();
        }

        private static void Reseat(CableControlPoint cp, Vector3 moved, CableSettings settings)
        {
            Vector3 normal = CableFasten.Normal(cp);
            Vector3 hit;
            Vector3 hitNormal;
            if (ProbeSurface(settings, moved + normal * 0.1f, -normal, 0.3f, out hit, out hitNormal))
            {
                cp.surfaceNormal = hitNormal;
                cp.surfacePoint = hit;
                cp.position = hit + hitNormal * settings.Radius;
            }
            else
            {
                cp.position = moved;
                cp.surfaceNormal = normal;
                cp.surfacePoint = moved - normal * settings.Radius;
            }
        }

        /// <summary>面を探す（留める点を足すとき・動かすとき）。Collider に当たらなければ、仮の床</summary>
        internal static bool ProbeSurface(CableSettings settings, Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 normal)
        {
            RaycastHit hit;
            if (settings.environmentCollision &&
                Physics.Raycast(from, direction, out hit, distance, settings.collisionMask, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
                normal = hit.normal;
                return true;
            }
            if (settings.useFloorPlane || !settings.environmentCollision)
            {
                float height = settings.useFloorPlane ? settings.floorHeight : 0f;
                var plane = new Plane(Vector3.up, new Vector3(0f, height, 0f));
                float enter;
                if (plane.Raycast(new Ray(from, direction), out enter) && enter <= distance)
                {
                    point = from + direction * enter;
                    normal = Vector3.up;
                    return true;
                }
            }
            point = Vector3.zero;
            normal = Vector3.up;
            return false;
        }

        /// <summary>選んだ留める点の、ケーブルが通る向きを回す輪</summary>
        private void DrawFastenDirectionHandle(CableData data, int index, float size)
        {
            CableControlPoint cp = data.controlPoints[index];
            Vector3 normal = CableFasten.Normal(cp);
            Vector3 direction = CableFasten.Direction(data.controlPoints, index, data.settings);
            Color old = Handles.color;
            Handles.color = FASTEN_COLOR;
            if (Event.current.type == EventType.Repaint)
            {
                Handles.DrawLine(cp.position - direction * size * 5f, cp.position + direction * size * 5f);
            }
            Quaternion rotation = Quaternion.LookRotation(direction, normal);
            EditorGUI.BeginChangeCheck();
            Quaternion turned = Handles.Disc(rotation, cp.position, normal, size * 7f, false, 0f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(data, "Turn Cable Fastener");
                cp.fastenDirection = Vector3.ProjectOnPlane(turned * Vector3.forward, normal).normalized;
                if (ControlPointsChanged != null) ControlPointsChanged();
            }
            Handles.color = old;
        }

        /// <summary>
        /// 留める点を足すとき、次の点をつなぐ元。選んでいる留める点、無ければ最後の留める点。
        /// 留める点がまだ無ければ、いまの経路でクリックした所にいちばん近い区間の手前の点
        /// （先に置いた中間点の後ろへ入れると、ケーブルが行って戻る形になる）
        /// </summary>
        private int FastenAnchor(CableData data, Vector3 point)
        {
            var cps = data.controlPoints;
            int last = cps.Count - 1;
            int near = CableFasten.NearestSegment(cps, point);
            int anchor = -1;
            if (selectedPoint == 0 || (selectedPoint > 0 && selectedPoint < last && CableFasten.IsValid(cps, selectedPoint))) anchor = selectedPoint;
            for (int i = last - 1; i >= 1 && anchor < 0; i--)
            {
                if (CableFasten.IsValid(cps, i)) anchor = i;
            }
            if (anchor < 0) return near;
            // いまの経路のすぐそばをクリックしたら、その区間の途中に入れる（最後の点の後ろへ入れると、ケーブルが行って戻る）
            if (near != anchor && CableFasten.SegmentDistance(cps, near, point) < CableFasten.INSERT_DISTANCE) return near;
            return anchor;
        }

        /// <summary>
        /// クリックした所に留める点を足す。前の留める点から離れていれば、その間も等間隔で留める。
        /// 前の点で大きく折れるなら、前の点を角の手前と先の 2 つに分ける。受け付けなければ、理由を案内に出す
        /// </summary>
        private bool AddFastened(CableData data, Vector3 surfacePoint, Vector3 normal)
        {
            var cps = data.controlPoints;
            CableSettings s = data.settings;
            int anchor = FastenAnchor(data, surfacePoint + normal * s.Radius);
            for (int i = 1; i < cps.Count - 1; i++)
            {
                if (!CableFasten.IsValid(cps, i)) continue;
                float near = CableFasten.FixedLength(cps, i, s) * 1.5f;
                if (Vector3.Distance(CableFasten.SurfacePoint(cps[i], s.Radius), surfacePoint) < near)
                {
                    // 何 cm 離せばよいかも出す（「少し離して」だけでは、何度も置き直すことになる）
                    ShowNotice(L.F("ほかの留める点に近すぎます。{0} cm 以上離してクリックしてください。", Mathf.CeilToInt(near * 100f)));
                    return false;
                }
            }
            bool split = CableFasten.SplitCorner(cps, anchor, surfacePoint, normal, s);
            if (split) anchor++;
            CableControlPoint previous = CableFasten.IsValid(cps, anchor) ? cps[anchor] : null;
            List<CableControlPoint> added = CableFasten.AddAlong(previous, surfacePoint, normal, s.Radius, fastenInterval, fastenType,
                (Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 hitNormal) =>
                    ProbeSurface(s, from, direction, distance, out point, out hitNormal));
            cps.InsertRange(anchor + 1, added);
            selectedPoint = anchor + added.Count;
            // 留めた所と同じ場所にある中間点（先に角へ置いたものなど）は、留める点が代わりになるので消す
            Vector3 to = surfacePoint + normal * s.Radius;
            CableFasten.RemoveGuidesNear(cps, previous != null ? previous.position : to, to, CableFasten.GUIDE_ABSORB_DISTANCE, ref selectedPoint);
            if (split) ShowNotice(L.T("角なので、手前と先の 2 か所で留めました（間は自然に曲がります）。"));
            else if (previous != null && Vector3.Angle(CableFasten.Normal(previous), normal) > CableFasten.SAME_SURFACE_ANGLE && fastenInterval > 0f)
            {
                ShowNotice(L.T("面が変わる所は、間を自動では留めません。手前と先を、それぞれクリックしてください。"));
            }
            return true;
        }

        /// <summary>L字のプラグで、向きを指定した端なら、ケーブルの出る向きを黄色い矢印で描く（表示だけ）。描いたら true</summary>
        private static bool DrawLExitArrow(CableData data, CableControlPoint cp, bool isStart, float size)
        {
            CableSettings s = data.settings;
            CableConnectorType connector = s.ResolvedConnector(isStart);
            if (!CableConnectorBuilder.IsLShaped(connector) || !cp.useDirection || cp.direction.sqrMagnitude < 1e-8f) return false;
            if (!CableShapeInitializer.DirectionUsed(s, data.controlPoints, isStart)) return false;
            Vector3 axis = -cp.direction.normalized;
            float roll = isStart ? s.startConnectorRoll : s.endConnectorRoll;
            Vector3 up = Quaternion.AngleAxis(roll, axis) * CableConnectorBuilder.RollBaseUp(axis);
            Vector3 tip = cp.position + up * size * 8f * 1.3f;
            Color old = Handles.color;
            Handles.color = Color.yellow;
            Handles.DrawAAPolyLine(5f, cp.position, tip);
            if (Event.current.type == EventType.Repaint)
            {
                Handles.ConeHandleCap(0, tip, Quaternion.LookRotation(up), size * 1.2f, EventType.Repaint);
            }
            Handles.color = old;
            return true;
        }

        /// <summary>端点からケーブルが出ていく向きを、矢印の先をつまんで変える</summary>
        private void DrawDirectionHandle(CableData data, CableControlPoint cp, float size, bool locked)
        {
            Vector3 dir = cp.direction.sqrMagnitude > 1e-8f ? cp.direction.normalized : Vector3.forward;
            float len = size * 6f;
            Vector3 tip = cp.position + dir * len;
            Handles.DrawLine(cp.position, tip);
            if (locked)
            {
                if (Event.current.type == EventType.Repaint)
                {
                    Handles.ConeHandleCap(0, tip, Quaternion.LookRotation(dir), size * 0.8f, EventType.Repaint);
                }
                return;
            }
            EditorGUI.BeginChangeCheck();
            Vector3 movedTip = Handles.FreeMoveHandle(tip, size * 0.6f, Vector3.zero, Handles.SphereHandleCap);
            if (EditorGUI.EndChangeCheck())
            {
                Vector3 d = movedTip - cp.position;
                if (d.sqrMagnitude > 1e-8f)
                {
                    Undo.RecordObject(data, "Rotate Cable End");
                    cp.direction = d.normalized;
                    if (ControlPointsChanged != null) ControlPointsChanged();
                }
            }
        }

        /// <summary>
        /// 端子の回転を、端点のまわりの輪で変える。向きを指定した端で、端子が付いているときだけ出す
        /// （向きを指定していない端は、端子の軸がケーブルの形で決まるので、輪を出す軸が定まらない）。
        /// </summary>
        private void DrawRollHandle(CableData data, CableControlPoint cp, bool isStart, float size, bool locked)
        {
            CableSettings s = data.settings;
            CableConnectorType connector = s.ResolvedConnector(isStart);
            if (connector == CableConnectorType.None || cp.direction.sqrMagnitude < 1e-8f) return;
            // 端子の軸は「端点へ入っていく向き」
            Vector3 axis = -cp.direction.normalized;
            float roll = isStart ? s.startConnectorRoll : s.endConnectorRoll;
            Vector3 baseUp = CableConnectorBuilder.RollBaseUp(axis);
            Quaternion rotation = Quaternion.AngleAxis(roll, axis);
            // 移動ハンドルの面のつまみ（内側）と矢印の先（外側）のあいだに輪を出す。重なると輪をつかめない
            float radius = size * 8f;

            // 端子の上を示す線。L字で向き指定のある端では、ケーブルの出る向きなので太い矢印にして目立たせる
            Color old = Handles.color;
            Handles.color = Color.yellow;
            Vector3 up = rotation * baseUp;
            if (CableConnectorBuilder.IsLShaped(connector) && CableShapeInitializer.DirectionUsed(s, data.controlPoints, isStart))
            {
                Vector3 tip = cp.position + up * radius * 1.3f;
                Handles.DrawAAPolyLine(5f, cp.position, tip);
                if (Event.current.type == EventType.Repaint)
                {
                    Handles.ConeHandleCap(0, tip, Quaternion.LookRotation(up), size * 1.2f, EventType.Repaint);
                }
            }
            else
            {
                Handles.DrawLine(cp.position, cp.position + up * radius);
            }
            if (s.TripleCordActive)
            {
                // 3 本並び：3 つの端子が並ぶ向きが分かるよう、黄と赤の端子の位置に円を出す（真ん中は白）
                // 始点は、メッシュと同じく並びの向きを逆にする（CableMeshBuilder.BuildTriple）
                Vector3 row = CableConnectorBuilder.TripleRowDirection(axis, roll) * (isStart ? -1f : 1f);
                float discRadius = s.tripleJackPitch * 0.4f;
                Handles.color = Color.yellow;
                Handles.DrawSolidDisc(cp.position - row * s.tripleJackPitch, axis, discRadius);
                Handles.color = Color.red;
                Handles.DrawSolidDisc(cp.position + row * s.tripleJackPitch, axis, discRadius);
                Handles.color = Color.yellow;
            }
            // つなぐ先に従う端の回転は、つなぐ先で決まる。L字だけは丸いプラグなので、つないでも回せる
            if (!locked || CableConnectorBuilder.IsLShaped(connector))
            {
                EditorGUI.BeginChangeCheck();
                Quaternion rotated = Handles.Disc(rotation, cp.position, axis, radius, false, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    float next = Vector3.SignedAngle(baseUp, rotated * baseUp, axis);
                    Undo.RecordObject(data, "Roll Cable Connector");
                    if (isStart) s.startConnectorRoll = next;
                    else s.endConnectorRoll = next;
                    // L字は、回すとケーブルの出る向きが変わるので、形から作り直す
                    if (CableConnectorBuilder.IsLShaped(connector))
                    {
                        if (ControlPointsChanged != null) ControlPointsChanged();
                    }
                    else if (ShapeEdited != null)
                    {
                        ShapeEdited();
                    }
                    if (StateChanged != null) StateChanged();
                }
            }
            Handles.color = old;
        }

        /// <summary>受け付けなかった理由を、案内の場所にしばらく出す</summary>
        public void ShowNotice(string text)
        {
            notice = text;
            noticeUntil = EditorApplication.timeSinceStartup + NOTICE_SECONDS;
            SceneView.RepaintAll();
        }

        // ---------- 編集の操作からの頼みごと（ICableSceneView） ----------

        bool ICableSceneView.IsPlacingEnd => mode == Mode.PlaceStart || mode == Mode.PlaceEnd;
        bool ICableSceneView.IsPlacingLastEnd => mode == Mode.PlaceEnd;
        void ICableSceneView.PlaceStart() { SetMode(Mode.PlaceStart); }
        void ICableSceneView.PlaceLastEnd() { SetMode(Mode.PlaceEnd); }
        void ICableSceneView.StopPlacing() { SetMode(Mode.None); }
        void ICableSceneView.ClearSelection() { selectedPoint = -1; }
        void ICableSceneView.ClearGrab() { grabbedParticle = -1; }
        void ICableSceneView.ShowNotice(string text) { ShowNotice(text); }
        List<Vector3> ICableSceneView.Penetrations => penetrations;
        List<string> ICableSceneView.PenetrationNames => penetrationNames;
        List<Vector3> ICableSceneView.Floats => floats;

        /// <summary>端子の付いた端なら、どの端子の側を置くのかを案内に足す</summary>
        private static string PlaceHint(string what, CableSettings settings, bool isStart)
        {
            string side = "";
            if (settings.ResolvedConnector(isStart) != CableConnectorType.None) side = L.F("：{0}", settings.ConnectorDisplayName(isStart));
            else if (settings.ResolvedConnector(!isStart) != CableConnectorType.None)
            {
                // 端子の付く端を先に機材へ置いてしまわないよう、端子がもう一方の端に付くことを書く
                side = L.F("：端子なし（{0} は{1}に付きます）", settings.ConnectorDisplayName(!isStart), (isStart ? L.T("終点") : L.T("始点")));
            }
            return L.F("クリックで{0}を置く{1}（Esc で終了）", what, side);
        }

        private void DrawHint(SceneView view, CableData data)
        {
            string text = null;
            switch (mode)
            {
                case Mode.PlaceStart: text = PlaceHint(L.T("始点"), data.settings, true); break;
                case Mode.PlaceEnd: text = PlaceHint(L.T("終点"), data.settings, false); break;
                case Mode.AddPoint: text = L.T("クリックで中間点を追加（Esc で終了）"); break;
                case Mode.AddFastened:
                    text = L.F("クリックした所を{0}で留める。始まり・角・終わりを順にクリック{1}（前の点から、まっすぐか直角にそろう。斜めに置くときは Shift を押しながら。Esc で終了）", (fastenType == CableFastenerType.Clip ? L.T("クリップ") : L.T("テープ")), (fastenInterval > 0f ? L.F("。間は {0:0.#} cm ごとに自動で留める", fastenInterval * 100f) : ""));
                    break;
                case Mode.Grab: text = L.T("点をクリックしてつまみ、矢印で動かす（Esc で終了）"); break;
                case Mode.PickBundle: text = L.T("束ねる相手のケーブル（テープやクリップで留めて保存したケーブル）をクリック。留めた所の横に並べて留めます（Esc で終了）"); break;
                case Mode.PickFollow: text = L.T("沿わせるケーブル（保存したケーブル）をクリック。作っている途中のケーブルは白い線で出しています（Esc で終了）"); break;
                case Mode.PickWrap:
                    text = wrapStartPicked ? L.T("棒の、巻く範囲のもう一方の端をクリック（巻いた所の先は棒を離れる。床へ下ろすなら根元の近くまで。Esc で終了）") : L.T("棒の、巻く範囲の端をクリック（上下どちらからでもよい。Esc で終了）");
                    break;
            }
            if (text == null) return;
            if ((mode == Mode.PlaceStart || mode == Mode.PlaceEnd) && portShown.Count > 0)
            {
                text += L.T("　水色の丸は差し込み口。丸の中をクリックすると、つながります");
            }
            bool warn = notice != null && EditorApplication.timeSinceStartup < noticeUntil;
            if (warn) text = "⚠ " + notice;
            else notice = null;
            Handles.BeginGUI();
            var content = new GUIContent("Cable: " + text);
            float width = Mathf.Max(380f, GUI.skin.label.CalcSize(content).x + 16f);
            GUILayout.BeginArea(new Rect(50f, 8f, width, 24f), EditorStyles.helpBox);
            GUILayout.Label(content);
            GUILayout.EndArea();
            Handles.EndGUI();
            // 出しているあいだは描き直して、時間が来たら元の案内に戻す
            if (warn) view.Repaint();
        }

        // ---------- 配置 ----------

        private void HandlePlacement(SceneView view, CableData data, Event e)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);

            Vector3 point;
            Vector3 normal;
            bool onCollider;
            // 描くときは、最後にマウスが動いた位置を使う（描くイベントのマウス位置は、当てにならないことがある）
            if (e.type == EventType.MouseMove || e.type == EventType.MouseDown || e.type == EventType.MouseDrag)
            {
                pointerPosition = e.mousePosition;
                hasPointer = true;
            }
            Vector2 mouse = e.type == EventType.Repaint && hasPointer ? pointerPosition : e.mousePosition;
            bool picked = TryPick(mouse, data.settings, out point, out normal, out onCollider);
            if (mode == Mode.AddFastened && e.type == EventType.Repaint)
            {
                // 留めたまっすぐな所ごとに、長さを出す（置いたあとで、何 m 這わせたかが分かるように）
                foreach (Vector2Int run in CableFasten.StraightRuns(data.controlPoints, data.settings.Radius))
                {
                    Vector3 a = data.controlPoints[run.x].position;
                    Vector3 b = data.controlPoints[run.y].position;
                    float length = Vector3.Distance(a, b);
                    if (length < 0.3f) continue;
                    Handles.Label((a + b) * 0.5f, $"{length:0.00} m", LabelStyle);
                }
            }
            if (picked && mode == Mode.AddFastened && data.controlPoints.Count >= 2)
            {
                // 前の点から線を引いて、どこまで留めるかを見せる。前の点から縦横にそろえる（直角を目で合わせなくてよいように）。Shift のあいだは、そろえない
                int anchor = FastenAnchor(data, point);
                CableControlPoint from = data.controlPoints[anchor];
                Vector3 fromSurface = from.position - normal * data.settings.Radius;
                bool snapped = false;
                if (anchor > 0)
                {
                    Vector3 leg = from.position - data.controlPoints[anchor - 1].position;
                    Vector3 target = point - normal * data.settings.Radius;
                    Vector3 aligned = e.shift ? target : CableFasten.Align(fromSurface, normal, target, leg);
                    snapped = !e.shift;
                    Vector3 hit;
                    Vector3 hitNormal;
                    if (snapped && ProbeSurface(data.settings, aligned + normal * 0.05f, -normal, 0.1f, out hit, out hitNormal))
                    {
                        point = hit + hitNormal * data.settings.Radius;
                        normal = hitNormal;
                    }
                    else snapped = false;
                }
                if (e.type == EventType.Repaint)
                {
                    Handles.color = FASTEN_COLOR;
                    Handles.DrawDottedLine(from.position, point, 3f);
                    string label = $"{Vector3.Distance(from.position, point):0.00} m";
                    if (snapped) label += L.T("　そろえた");
                    // 壁では、床（下の面）からの高さも出す
                    Vector3 below;
                    Vector3 belowNormal;
                    if (Mathf.Abs(normal.y) < CableControlPoint.FACING_UP_NORMAL_Y &&
                        ProbeSurface(data.settings, point + normal * 0.02f, Vector3.down, 5f, out below, out belowNormal))
                    {
                        label += L.F("　高さ {0:0} cm", (point.y - below.y) * 100f);
                    }
                    Handles.Label((from.position + point) * 0.5f, label, LabelStyle);
                }
            }
            if (picked && e.type == EventType.Repaint)
            {
                Handles.color = Color.white;
                float size = HandleUtility.GetHandleSize(point) * 0.12f;
                Handles.DrawWireDisc(point, normal, size);
                Handles.DrawLine(point, point + normal * size);
                // 端を置くときも、押す前に長さと高さを見せる（置いてから「全長」を見て置き直さなくてよいように）
                if (mode == Mode.PlaceStart || mode == Mode.PlaceEnd)
                {
                    string label = "";
                    var points = data.controlPoints;
                    if (mode == Mode.PlaceEnd && points.Count >= 1 && Vector3.Distance(points[0].position, point) > 0.1f) label = L.F("始点から {0:0.00} m", Vector3.Distance(points[0].position, point));
                    else if (mode == Mode.PlaceStart && points.Count >= 2 && Vector3.Distance(points[points.Count - 1].position, point) > 0.1f) label = L.F("終点から {0:0.00} m", Vector3.Distance(points[points.Count - 1].position, point));
                    Vector3 below;
                    Vector3 belowNormal;
                    if (onCollider && Mathf.Abs(normal.y) < CableControlPoint.FACING_UP_NORMAL_Y &&
                        ProbeSurface(data.settings, point + normal * 0.02f, Vector3.down, 5f, out below, out belowNormal))
                    {
                        label += L.F("{0}高さ {1:0} cm", (label.Length > 0 ? L.T("　") : ""), (point.y - below.y) * 100f);
                    }
                    // 始点のすぐそばでは出さない（始点の名札に重なって読めなくなる）
                    if (mode == Mode.PlaceEnd && points.Count >= 1 && Vector3.Distance(points[0].position, point) <= 0.1f) label = "";
                    if (label.Length > 0) Handles.Label(point + Vector3.up * size * 2.5f, label, LabelStyle);
                }
            }
            // 端を置くときは、マウスの下の機材にある差し込み口の目印を見せる（押す前に、どこにつながるか分かるように）
            bool placingEnd = mode == Mode.PlaceStart || mode == Mode.PlaceEnd;
            if (placingEnd && (e.type == EventType.MouseMove || e.type == EventType.MouseDown))
            {
                UpdatePorts(e.mousePosition, data.settings, picked && onCollider, point - normal * data.settings.Radius);
            }
            if (placingEnd && e.type == EventType.Repaint) DrawPorts();
            if (e.type == EventType.MouseMove) view.Repaint();

            if (picked && mode == Mode.AddFastened && e.type == EventType.MouseDown && e.button == 0 && !e.alt)
            {
                // 留める点は面の上にだけ置ける（Collider の無い所では、遠くの高さ 0 の平面に置かれてしまう）
                bool onSurface = onCollider || data.settings.useFloorPlane || !data.settings.environmentCollision;
                string fastenedOn;
                GameObject fastenMissed = FindUncollided(e.mousePosition, data.settings, out fastenedOn);
                if (!onSurface)
                {
                    ShowNotice(L.T("ここには Collider がありません。留める点は、Collider のある面（床・壁・机など）の上に置きます。"));
                    if (fastenMissed != null && ColliderMissing != null) ColliderMissing(fastenMissed, null);
                }
                else if (fastenMissed != null)
                {
                    // 見えている物を通り抜けて、奥の面に留めてしまう所。置かずに、理由を知らせる
                    ShowNotice(L.T("ここに見えている物には Collider がありません。留める点は、Collider のある面の上に置きます。"));
                    if (ColliderMissing != null) ColliderMissing(fastenMissed, null);
                }
                else if (data.controlPoints.Count >= 2)
                {
                    Undo.RecordObject(data, "Fasten Cable");
                    if (AddFastened(data, point - normal * data.settings.Radius, normal))
                    {
                        if (ControlPointsChanged != null) ControlPointsChanged();
                    }
                    if (StateChanged != null) StateChanged();
                }
                e.Use();
                return;
            }
            if (picked && e.type == EventType.MouseDown && e.button == 0 && !e.alt)
            {
                Undo.RecordObject(data, "Place Cable Point");
                var cps = data.controlPoints;
                Vector3 surfaceNormal = onCollider ? normal : Vector3.zero;
                // 端を置いた所のすぐ近くに目印（Transform だけの空オブジェクト）があれば、つなぐ先にする。
                // マウスの下で緑に光らせた目印と同じもの（UpdatePorts がこのクリックの位置で探し直している）
                Transform found = null;
                bool foundForStart = false;
                bool missedPort = false;
                if (onCollider && placingEnd)
                {
                    found = portSnap;
                    foundForStart = mode == Mode.PlaceStart || cps.Count == 0;
                    missedPort = found == null && portShown.Count > 0;
                }
                if (mode == Mode.PlaceStart)
                {
                    if (cps.Count == 0) cps.Add(new CableControlPoint { pinned = true });
                    PlaceEndpoint(data, cps[0], true, point, surfaceNormal);
                    // 置いた直後は選ばない。選ぶと大きなハンドルが出て、機材の差し込み口を隠す（動かすときは点を押して選ぶ）
                    selectedPoint = -1;
                    SetMode(cps.Count < 2 && !endLocked ? Mode.PlaceEnd : Mode.None);
                }
                else if (mode == Mode.PlaceEnd)
                {
                    if (cps.Count == 0)
                    {
                        // 始点がまだなら、まず始点として置く
                        cps.Add(new CableControlPoint { pinned = true });
                        PlaceEndpoint(data, cps[0], true, point, surfaceNormal);
                        selectedPoint = -1;
                    }
                    else
                    {
                        if (cps.Count == 1) cps.Add(new CableControlPoint { pinned = true });
                        PlaceEndpoint(data, cps[cps.Count - 1], false, point, surfaceNormal);
                        selectedPoint = -1;
                        SetMode(Mode.None);
                    }
                }
                else if (mode == Mode.AddPoint && cps.Count >= 2)
                {
                    int index = FindInsertIndex(data, point);
                    cps.Insert(index, new CableControlPoint { position = point, pinned = false });
                    selectedPoint = index;
                }
                if (ControlPointsChanged != null) ControlPointsChanged();
                if (found != null && TerminalFound != null) TerminalFound(foundForStart, found);
                if (missedPort && TerminalMissed != null) TerminalMissed(foundForStart);
                // 見えている物を通り抜けて、奥に置いたときは知らせる（Collider の無い机や機材。黙って床に置くと、気づけない）
                string placedOn = null;
                GameObject missed = found == null ? FindUncollided(e.mousePosition, data.settings, out placedOn) : null;
                if (missed != null && ColliderMissing != null) ColliderMissing(missed, placedOn);
                if (StateChanged != null) StateChanged();
                e.Use();
            }
        }

        // 見えている面より、これより奥の Collider に当たったら、見えている物を通り抜けたとみなす (m)
        private const float PASS_THROUGH_DEPTH = 0.03f;

        /// <summary>
        /// マウスの下に見えている物が、ケーブルの当たる Collider を持たず、クリックが通り抜けるなら、その物。
        /// placedOn は、通り抜けた先（奥の Collider の物の名前。無ければ「高さ 0 の平面」か「仮の床」）。
        /// 見えている面のすぐ近くに Collider の面があれば（見た目のメッシュと別に、当たり用の Collider を置いた物）、通り抜けとはみなさない
        /// </summary>
        public static GameObject FindUncollided(Vector2 mousePosition, CableSettings settings, out string placedOn)
        {
            placedOn = null;
            if (settings == null || !settings.environmentCollision) return null;
            GameObject visible = PickVisible(mousePosition);
            if (visible == null) return null;
            var filter = visible.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return null;
            CableData cable;
            if (CableAssetBaker.TryFindAsset(visible, out cable)) return null;
            Ray ray = HandleUtility.GUIPointToWorldRay(mousePosition);
            Vector3 meshPoint, meshNormal;
            if (!RaycastMesh(ray, filter.sharedMesh, visible.transform.localToWorldMatrix, 2000f, out meshPoint, out meshNormal)) return null;
            float meshDistance = Vector3.Distance(ray.origin, meshPoint);
            RaycastHit hit;
            bool solid = Physics.Raycast(ray, out hit, 2000f, settings.collisionMask, QueryTriggerInteraction.Ignore);
            if (solid && hit.distance <= meshDistance + PASS_THROUGH_DEPTH) return null;
            placedOn = solid ? L.F("「{0}」", CablePenetrationCheck.DisplayName(hit.collider.transform)) : settings.useFloorPlane ? L.T("仮の床") : L.T("高さ 0 の平面");
            return visible;
        }

        /// <summary>マウスの下の物。見えている物を優先し、取れなければ Collider の持ち主</summary>
        private static GameObject PickTarget(Vector2 mousePosition, CableSettings settings)
        {
            GameObject picked = PickVisible(mousePosition);
            if (picked != null) return picked;
            RaycastHit hit;
            Ray ray = HandleUtility.GUIPointToWorldRay(mousePosition);
            return Physics.Raycast(ray, out hit, 2000f, settings.collisionMask, QueryTriggerInteraction.Ignore) ? hit.collider.gameObject : null;
        }

        // つなぐ先の目印を探すとき、クリックした物から親をたどる段数
        private const int TERMINAL_SEARCH_PARENTS = 3;

        /// <summary>
        /// クリックした物の近くにある、つなぐ先の目印（Transform だけで、子も無い空オブジェクト）。
        /// クリックした物の子から探し、無ければ親を 1 段ずつ上がって探す。point から maxDistance 以内で、いちばん近いものを返す。
        /// </summary>
        public static Transform FindNearbyTerminal(GameObject picked, Vector3 point, float maxDistance)
        {
            var scopes = new List<List<Transform>>();
            CollectTerminalScopes(picked, scopes);
            return NearestTerminal(scopes, point, maxDistance);
        }

        /// <summary>
        /// picked から親を TERMINAL_SEARCH_PARENTS 段までたどり、段ごとに、その下にある目印（Transform だけで、子も無い空オブジェクト）を集める。
        /// 段が上がるほど範囲が広い（前の段の目印も含む）
        /// </summary>
        private static void CollectTerminalScopes(GameObject picked, List<List<Transform>> scopes)
        {
            scopes.Clear();
            if (picked == null) return;
            Transform scope = picked.transform;
            for (int level = 0; level <= TERMINAL_SEARCH_PARENTS && scope != null; level++, scope = scope.parent)
            {
                var markers = new List<Transform>();
                foreach (Transform t in scope.GetComponentsInChildren<Transform>(false))
                {
                    if (t == scope || t.childCount > 0) continue;
                    if (t.GetComponents<Component>().Length != 1) continue;
                    markers.Add(t);
                }
                scopes.Add(markers);
            }
        }

        /// <summary>狭い段から順に見て、point から maxDistance 以内の目印がある最初の段で、いちばん近いもの</summary>
        private static Transform NearestTerminal(List<List<Transform>> scopes, Vector3 point, float maxDistance)
        {
            foreach (List<Transform> markers in scopes)
            {
                Transform best = null;
                float bestDistance = maxDistance * maxDistance;
                foreach (Transform t in markers)
                {
                    if (t == null) continue;
                    float d = (t.position - point).sqrMagnitude;
                    if (d > bestDistance) continue;
                    best = t;
                    bestDistance = d;
                }
                if (best != null) return best;
            }
            return null;
        }

        /// <summary>
        /// マウスの光線から maxDistance 以内を通る目印のうち、いちばん光線に近いもの（狭い段から順に見る）。光線が当たった点 hitPoint より
        /// maxDistance を超えて奥にある目印（機材の裏側など、見えていないもの）は選ばない。
        /// 画面で見える丸の中を押せばつながるよう、当たった点からの距離ではなく光線からの距離で見る。
        /// 同梱の小物のように Collider の無い物では、光線は床に当たるので、当たった点からは目印が遠くなる。
        /// 光線上の点までの距離は光線までの距離以上なので、当たった点から maxDistance 以内の目印は必ず選ばれる
        /// </summary>
        public static Transform FindTerminalOnRay(GameObject picked, Ray ray, Vector3 hitPoint, float maxDistance)
        {
            var scopes = new List<List<Transform>>();
            CollectTerminalScopes(picked, scopes);
            return NearestTerminalOnRay(scopes, ray, hitPoint, maxDistance);
        }

        private static Transform NearestTerminalOnRay(List<List<Transform>> scopes, Ray ray, Vector3 hitPoint, float maxDistance)
        {
            Vector3 direction = ray.direction.normalized;
            float farthest = Vector3.Dot(hitPoint - ray.origin, direction) + maxDistance;
            foreach (List<Transform> markers in scopes)
            {
                Transform best = null;
                float bestDistance = maxDistance * maxDistance;
                foreach (Transform t in markers)
                {
                    if (t == null) continue;
                    Vector3 v = t.position - ray.origin;
                    float along = Vector3.Dot(v, direction);
                    if (along < 0f || along > farthest) continue;
                    float d = (v - direction * along).sqrMagnitude;
                    if (d > bestDistance) continue;
                    best = t;
                    bestDistance = d;
                }
                if (best != null) return best;
            }
            return null;
        }

        /// <summary>
        /// 端を置くときに見せる目印：picked から親をたどり、point から maxDistance 以内に目印がある最初の段の、その範囲の目印をすべて into に入れる
        /// </summary>
        public static void FindTerminalsAround(GameObject picked, Vector3 point, float maxDistance, List<Transform> into)
        {
            var scopes = new List<List<Transform>>();
            CollectTerminalScopes(picked, scopes);
            into.Clear();
            TerminalsAround(scopes, point, maxDistance, into);
        }

        private static void TerminalsAround(List<List<Transform>> scopes, Vector3 point, float maxDistance, List<Transform> into)
        {
            float limit = maxDistance * maxDistance;
            foreach (List<Transform> markers in scopes)
            {
                foreach (Transform t in markers)
                {
                    if (t != null && (t.position - point).sqrMagnitude <= limit) into.Add(t);
                }
                if (into.Count > 0) return;
            }
        }

        /// <summary>
        /// マウスの下の差し込み口の目印を調べ直す。狭い段から順に見て、TERMINAL_REVEAL_DISTANCE 以内に目印がある最初の段の目印を見せ、
        /// そのうちマウスの光線から TERMINAL_SNAP_DISTANCE 以内でいちばん近いもの（クリックしたらつながるもの）を portSnap にする
        /// </summary>
        private void UpdatePorts(Vector2 mousePosition, CableSettings settings, bool onCollider, Vector3 surfacePoint)
        {
            portShown.Clear();
            portSnap = null;
            portConnector = mode == Mode.PlaceStart ? settings.startConnector : settings.endConnector;
            if (!onCollider)
            {
                portHoverObject = null;
                portScopes.Clear();
                return;
            }
            GameObject picked = PickTarget(mousePosition, settings);
            if (picked != portHoverObject || portScopes.Count == 0)
            {
                portHoverObject = picked;
                CollectTerminalScopes(picked, portScopes);
            }
            TerminalsAround(portScopes, surfacePoint, TERMINAL_REVEAL_DISTANCE, portShown);
            portSnap = NearestTerminalOnRay(portScopes, HandleUtility.GUIPointToWorldRay(mousePosition), surfacePoint, TERMINAL_SNAP_DISTANCE);
        }

        private void ClearPorts()
        {
            portHoverObject = null;
            portScopes.Clear();
            portShown.Clear();
            portSnap = null;
        }

        /// <summary>開いているシーンの保存したケーブルが、どの目印につながっているかを集める（編集中のケーブル自身は除く）</summary>
        private void CollectUsedPorts()
        {
            portUsedBy.Clear();
            if (mode != Mode.PlaceStart && mode != Mode.PlaceEnd) return;
            foreach (MeshFilter filter in UnityEngine.Object.FindObjectsOfType<MeshFilter>())
            {
                GameObject go = filter.gameObject;
                if (go == followExclude) continue;
                CableData asset;
                if (!CableAssetBaker.TryFindAsset(go, out asset)) continue;
                for (int end = 0; end < 2; end++)
                {
                    string path = end == 0 ? asset.fromPath : asset.toPath;
                    if (string.IsNullOrEmpty(path)) continue;
                    Transform t = CableAutoRouter.FindTerminal(go.transform, path, CableAutoRouter.EndWorld(asset, go, end == 0));
                    if (t != null && !portUsedBy.ContainsKey(t)) portUsedBy.Add(t, go.name);
                }
            }
        }

        /// <summary>見せている目印に、水色の丸（クリックでつながる範囲）と名前を出す。クリックしたらつながる目印は緑、ほかのケーブルが使っている目印は灰色</summary>
        private void DrawPorts()
        {
            if (portShown.Count == 0) return;
            Camera camera = SceneView.currentDrawingSceneView != null ? SceneView.currentDrawingSceneView.camera : null;
            Color old = Handles.color;
            var labels = new List<KeyValuePair<Transform, Vector2>>();
            foreach (Transform t in portShown)
            {
                if (t == null) continue;
                if (camera != null && camera.WorldToViewportPoint(t.position).z <= 0f) continue;
                bool snap = t == portSnap;
                Color color = snap ? PORT_SNAP_COLOR : portUsedBy.ContainsKey(t) ? PORT_USED_COLOR : PORT_COLOR;
                if (snap)
                {
                    Handles.color = new Color(color.r, color.g, color.b, 0.35f);
                    Handles.DrawSolidDisc(t.position, t.forward, TERMINAL_SNAP_DISTANCE);
                }
                Handles.color = color;
                Handles.DrawWireDisc(t.position, t.forward, TERMINAL_SNAP_DISTANCE, snap ? 3f : 2f);
                labels.Add(new KeyValuePair<Transform, Vector2>(t, HandleUtility.WorldToGUIPoint(t.position)));
            }

            // 名前の札。差し込み口は近くに並ぶことが多いので、上から順に置き、前の札と重なれば下へずらして線で結ぶ
            labels.Sort((a, b) => a.Value.y.CompareTo(b.Value.y));
            Handles.BeginGUI();
            var placed = new List<Rect>();
            foreach (var label in labels)
            {
                Transform t = label.Key;
                string user;
                string text = t.name;
                if (t == portSnap) text = L.F("クリックでつなぐ：{0}", text);
                if (portUsedBy.TryGetValue(t, out user)) text += L.F("（「{0}」が使用中）", user);
                CableConnectorType expected;
                string expectedLabel;
                if (t == portSnap && portConnector != CableConnectorType.Custom && CablePort.Mismatch(t, portConnector, out expected, out expectedLabel))
                {
                    text += L.F("（{0} 用。いまの端子と違います）", expectedLabel);
                }
                var content = new GUIContent(text);
                GUIStyle style = t == portSnap ? PortSnapStyle : LabelStyle;
                Vector2 size = style.CalcSize(content);
                Vector2 anchor = label.Value;
                var rect = new Rect(anchor.x + 10f, anchor.y - size.y * 0.5f, size.x, size.y);
                for (int i = 0; i < placed.Count; i++)
                {
                    if (!placed[i].Overlaps(rect)) continue;
                    rect.y = placed[i].yMax + 1f;
                    i = -1;
                }
                if (rect.y - (anchor.y - size.y * 0.5f) > 0.5f)
                {
                    Handles.color = new Color(1f, 1f, 1f, 0.6f);
                    Handles.DrawLine(anchor, new Vector3(rect.x, rect.center.y));
                }
                GUI.Label(rect, content, style);
                placed.Add(rect);
            }
            Handles.EndGUI();
            Handles.color = old;
        }

        private static GUIStyle portSnapStyle;
        private static GUIStyle PortSnapStyle
        {
            get
            {
                if (portSnapStyle == null || portSnapStyle.normal.background == null)
                {
                    portSnapStyle = new GUIStyle(LabelStyle) { fontStyle = FontStyle.Bold };
                    portSnapStyle.normal.textColor = PORT_SNAP_COLOR;
                }
                return portSnapStyle;
            }
        }

        /// <summary>
        /// 端点をクリックした位置に置く。point は面からケーブルの半径ぶん浮かせた位置。
        /// 端子の付いた端を壁や機材の側面に置いたときは、端子が面に挿さるよう面の上に置き、ケーブルが面に垂直に出るよう向きを指定する。
        /// 床や机の上のような上向きの面では、端子ごと寝かせて置く（挿したいときは、ウィンドウの「面に垂直」を押す）。
        /// </summary>
        internal static void PlaceEndpoint(CableData data, CableControlPoint cp, bool isStart, Vector3 point, Vector3 surfaceNormal)
        {
            CableSettings s = data.settings;
            CableConnectorType connector = s.ResolvedConnector(isStart);
            cp.surfaceNormal = surfaceNormal;
            cp.surfacePoint = point - surfaceNormal * s.Radius;
            if (connector != CableConnectorType.None && cp.HasSurfaceNormal)
            {
                if (cp.SurfaceFacesUp) cp.LayOnSurface(s.Radius);
                else cp.StandOnSurface(s.Radius, true);
            }
            else
            {
                cp.position = point;
            }
        }

        /// <summary>マウスの下の面を探す。Collider がなければ仮の床（なければ高さ 0 の平面）に置く。</summary>
        public static bool TryPick(Vector2 mousePosition, CableSettings settings, out Vector3 point, out Vector3 normal)
        {
            bool onCollider;
            return TryPick(mousePosition, settings, out point, out normal, out onCollider);
        }

        /// <param name="onCollider">Collider の面に当たったら true（仮の床や高さ 0 の平面なら false）</param>
        public static bool TryPick(Vector2 mousePosition, CableSettings settings, out Vector3 point, out Vector3 normal, out bool onCollider)
        {
            onCollider = false;
            Ray ray = HandleUtility.GUIPointToWorldRay(mousePosition);
            float radius = settings.Radius;
            RaycastHit hit;
            if (settings.environmentCollision &&
                Physics.Raycast(ray, out hit, 2000f, settings.collisionMask, QueryTriggerInteraction.Ignore))
            {
                normal = hit.normal;
                point = hit.point + hit.normal * radius;
                onCollider = true;
                return true;
            }
            float height = settings.useFloorPlane ? settings.floorHeight : 0f;
            var plane = new Plane(Vector3.up, new Vector3(0f, height, 0f));
            float enter;
            if (plane.Raycast(ray, out enter))
            {
                normal = Vector3.up;
                point = ray.GetPoint(enter) + Vector3.up * radius;
                return true;
            }
            point = Vector3.zero;
            normal = Vector3.up;
            return false;
        }

        // ---------- 棒に巻きつける ----------

        private void HandleWrapPick(SceneView view, CableData data, Event e)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);

            bool click = e.type == EventType.MouseDown && e.button == 0 && !e.alt;
            double now = EditorApplication.timeSinceStartup;
            if (click || (e.type == EventType.MouseMove && now - rodPickTime >= ROD_PICK_INTERVAL))
            {
                // マウスの下の物を調べるのは重い。クリックのときと、動いているあいだは間をあけて調べる
                rodPickTime = now;
                Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
                rodHover = TryPickRod(ray, PickVisible(e.mousePosition), data.settings,
                    out rodAxisPoint, out rodRadius, out rodSurfacePoint);
                view.Repaint();
            }
            if (e.type == EventType.Repaint)
            {
                Handles.color = WRAP_COLOR;
                if (wrapStartPicked)
                {
                    DrawWrapRange(wrapAxisStart, rodHover ? rodAxisPoint : wrapAxisStart, wrapStartRadius);
                    Handles.DrawWireDisc(wrapAxisStart, view.camera.transform.forward, HandleUtility.GetHandleSize(wrapAxisStart) * 0.05f);
                }
                if (rodHover)
                {
                    Handles.DrawLine(rodSurfacePoint, rodAxisPoint);
                    Handles.SphereHandleCap(0, rodSurfacePoint, Quaternion.identity, HandleUtility.GetHandleSize(rodSurfacePoint) * 0.06f, EventType.Repaint);
                }
            }
            if (!click) return;
            if (!rodHover)
            {
                ShowNotice(L.T("ここは棒として測れません。棒の上をクリックしてください（細い棒は、寄ると当てやすい）"));
            }
            else
            {
                if (!wrapStartPicked)
                {
                    notice = null;
                    wrapStartPicked = true;
                    wrapAxisStart = rodAxisPoint;
                    wrapStartRadius = rodRadius;
                    if (StateChanged != null) StateChanged();
                }
                else if ((rodAxisPoint - wrapAxisStart).sqrMagnitude <= 1e-4f)
                {
                    ShowNotice(L.T("巻き始めと同じ所です。棒の、離れた所をクリックしてください"));
                }
                else if (rodRadius > wrapStartRadius * ROD_RADIUS_RATIO || rodRadius * ROD_RADIUS_RATIO < wrapStartRadius)
                {
                    ShowNotice(L.T("巻き始めと太さが大きく違います。同じ棒の上をクリックしてください"));
                }
                else
                {
                    Undo.RecordObject(data, "Add Cable Wrap");
                    selectedPoint = AddWrap(data, wrapAxisStart, rodAxisPoint, (wrapStartRadius + rodRadius) * 0.5f);
                    SetMode(Mode.None);
                    if (ControlPointsChanged != null) ControlPointsChanged();
                }
            }
            e.Use();
        }

        /// <summary>
        /// 巻きつけの中間点を足す。入れる位置は、巻きの中ほどにいちばん近い区間のあいだ。
        /// 巻き始めは、ひとつ前の点（ケーブルが来る側）のほうを向ける。戻り値は足した位置。
        /// </summary>
        public static int AddWrap(CableData data, Vector3 axisStart, Vector3 axisEnd, float rodRadius)
        {
            var cps = data.controlPoints;
            int index = FindInsertIndex(data, (axisStart + axisEnd) * 0.5f);
            Vector3 toward = cps[index - 1].position;
            if (index - 1 > 0 && CableFollow.IsValid(cps[index - 1])) toward = cps[index - 1].followPath[cps[index - 1].followPath.Length - 1];
            else if (index - 1 > 0 && CableWrap.IsValid(cps[index - 1])) toward = cps[index - 1].wrapEnd;
            // クリックの順が逆（ケーブルが来る側から遠いほうを先にクリックした）なら入れ替える。
            // そのままだと、ケーブルが棒の向こうの端まで行ってから巻きながら戻り、もう一度同じ所を通って次の点へ向かう
            Vector3 next = cps[index].position;
            float asClicked = Vector3.Distance(toward, axisStart) + Vector3.Distance(axisEnd, next);
            float swapped = Vector3.Distance(toward, axisEnd) + Vector3.Distance(axisStart, next);
            if (swapped < asClicked - 1e-4f)
            {
                Vector3 keep = axisStart;
                axisStart = axisEnd;
                axisEnd = keep;
            }
            cps.Insert(index, CableWrap.Create(axisStart, axisEnd, rodRadius, toward));
            return index;
        }

        // ---------- ほかのケーブルに沿わせる ----------

        internal const string NOT_FASTENED_NOTICE = "留めていないケーブルとは束ねられません。束ねる相手は、テープやクリップで留めて保存したケーブルです";
        private readonly List<bool> followCandidateOk = new List<bool>();
        private bool followHoverOk;

        private void HandleFollowPick(SceneView view, CableData data, Event e)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);

            bool click = e.type == EventType.MouseDown && e.button == 0 && !e.alt;
            double now = EditorApplication.timeSinceStartup;
            if (click || (e.type == EventType.MouseMove && now - rodPickTime >= ROD_PICK_INTERVAL))
            {
                rodPickTime = now;
                int found = FindFollowCandidate(e.mousePosition);
                GameObject picked = found >= 0 ? followCandidates[found] : null;
                if (picked != followHover)
                {
                    followHover = picked;
                    followHoverPath = found >= 0 ? followCandidatePaths[found] : null;
                    followHoverOk = found >= 0 && followCandidateOk[found];
                    view.Repaint();
                }
            }
            if (e.type == EventType.Repaint && data.HasShape)
            {
                // 作っている途中のケーブルは、メッシュを隠して（ウィンドウが隠す）中心線だけを薄く出す。沿わせる元のケーブルと見分けるため
                Handles.color = new Color(1f, 1f, 1f, 0.35f);
                Handles.DrawAAPolyLine(2f, data.positions);
            }
            if (e.type == EventType.Repaint && followHoverPath != null)
            {
                // 沿わせられるケーブルの上では、その形を太い線でなぞる
                // 束ねられないケーブル（留めていない）は、灰色でなぞる
                Handles.color = followHoverOk ? FOLLOW_COLOR : new Color(0.6f, 0.6f, 0.6f, 0.8f);
                Handles.DrawAAPolyLine(6f, followHoverPath);
            }
            if (!click) return;
            if (followHover == null)
            {
                if (mode == Mode.PickBundle)
                {
                    ShowNotice(!followCandidateOk.Contains(true)
                        ? L.T("束ねられるケーブルがありません。先に、1 本目をテープやクリップで留めて保存してください")
                        : L.T("ここにはケーブルがありません。留めて保存したケーブルにマウスを近づけ、緑の線が出たらクリックしてください"));
                }
                else
                {
                    ShowNotice(followCandidates.Count == 0
                        ? L.T("沿わせられるケーブルがありません。先に、ほかのケーブルを保存してください")
                        : L.T("ここには沿わせられるケーブルがありません。ケーブルにマウスを近づけ、緑の線が出たらクリックしてください"));
                }
            }
            else if (!followHoverOk)
            {
                ShowNotice(L.T(NOT_FASTENED_NOTICE));
            }
            else if (mode == Mode.PickBundle)
            {
                if (BundlePicked != null) BundlePicked(followHover);
            }
            else if (FollowPicked != null)
            {
                FollowPicked(followHover);
            }
            e.Use();
        }

        /// <summary>沿わせるモードのときだけ、シーンの保存したケーブル（編集中のものを除く）と、その形を集める</summary>
        private void CollectFollowCandidates()
        {
            followCandidates.Clear();
            followCandidatePaths.Clear();
            followCandidateOk.Clear();
            if (mode != Mode.PickFollow && mode != Mode.PickBundle) return;
            foreach (MeshFilter filter in UnityEngine.Object.FindObjectsOfType<MeshFilter>())
            {
                GameObject go = filter.gameObject;
                if (go == followExclude || (go.hideFlags & HideFlags.HideInHierarchy) != 0) continue;
                Vector3[] path;
                float halfWidth, radius;
                if (!CableFollow.TryGetCable(go, out path, out halfWidth, out radius) || path.Length < 2) continue;
                // 束ねる相手は、留める点のあるケーブルだけ。留めていないケーブルも候補には入れ、押されたら理由を知らせる
                // （候補から外すと「ここにはケーブルがありません」としか言えず、なぜ選べないのかが分からない）
                CableData asset;
                bool ok = mode != Mode.PickBundle || (CableAssetBaker.TryFindAsset(go, out asset) && CableFasten.Any(asset.controlPoints));
                followCandidates.Add(go);
                followCandidatePaths.Add(path);
                followCandidateOk.Add(ok);
            }
        }

        /// <summary>
        /// マウスの下の、沿わせられるケーブル（候補の番号、無ければ -1）。真上に見えている物を先に見て、
        /// 外れていれば、画面の上で FOLLOW_PICK_PIXELS 以内にあるいちばん近いケーブルを返す
        /// </summary>
        private int FindFollowCandidate(Vector2 mousePosition)
        {
            int index = followCandidates.IndexOf(PickVisible(mousePosition));
            if (index >= 0) return index;
            float best = FOLLOW_PICK_PIXELS;
            for (int i = 0; i < followCandidates.Count; i++)
            {
                if (followCandidates[i] == null) continue;
                float d = HandleUtility.DistanceToPolyLine(followCandidatePaths[i]);
                if (d < best)
                {
                    best = d;
                    index = i;
                }
            }
            return index;
        }

        /// <summary>マウスの下に見えている物。このツールのプレビューのような、隠しオブジェクトは飛ばす</summary>
        private static GameObject PickVisible(Vector2 mousePosition)
        {
            GameObject picked = HandleUtility.PickGameObject(mousePosition, false);
            if (picked != null && (picked.hideFlags & HideFlags.HideInHierarchy) != 0)
            {
                picked = HandleUtility.PickGameObject(mousePosition, false, new[] { picked });
            }
            return picked;
        }

        /// <summary>
        /// マウスの下の面（差し込み口を置く所）。見えているメッシュの面を先に取り、取れなければ Collider の面。
        /// target は面の持ち主。何も無ければ false
        /// </summary>
        public static bool TryPickSurface(Vector2 mousePosition, out GameObject target, out Vector3 point, out Vector3 normal)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(mousePosition);
            target = PickVisible(mousePosition);
            if (target != null)
            {
                var filter = target.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null &&
                    RaycastMesh(ray, filter.sharedMesh, target.transform.localToWorldMatrix, 2000f, out point, out normal))
                {
                    // 裏から見えている面（片面のメッシュの裏など）でも、法線は見ている側へ向ける
                    if (Vector3.Dot(normal, ray.direction) > 0f) normal = -normal;
                    return true;
                }
            }
            RaycastHit hit;
            if (Physics.Raycast(ray, out hit, 2000f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                target = hit.collider.gameObject;
                point = hit.point;
                normal = hit.normal;
                return true;
            }
            target = null;
            point = Vector3.zero;
            normal = Vector3.up;
            return false;
        }

        // HandleUtility.IntersectRayMesh（Unity の内部メソッド）。Collider の無い物でも、見えているメッシュの面を取れる
        private static System.Reflection.MethodInfo intersectRayMesh;
        private static bool intersectRayMeshSearched;

        internal static bool RaycastMesh(Ray ray, Mesh mesh, Matrix4x4 matrix, float maxDistance, out Vector3 point, out Vector3 normal)
        {
            point = Vector3.zero;
            normal = Vector3.up;
            if (!intersectRayMeshSearched)
            {
                intersectRayMeshSearched = true;
                intersectRayMesh = typeof(HandleUtility).GetMethod("IntersectRayMesh",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            }
            if (intersectRayMesh == null || mesh == null) return false;
            var args = new object[] { ray, mesh, matrix, null };
            if (!(bool)intersectRayMesh.Invoke(null, args)) return false;
            var hit = (RaycastHit)args[3];
            if (Vector3.Distance(ray.origin, hit.point) > maxDistance) return false;
            point = hit.point;
            normal = hit.normal;
            return true;
        }

        /// <summary>
        /// レイの先の棒を調べ、軸の上の点と半径を返す。
        /// picked（マウスの下に見えている物）にメッシュがあればその面を使い、なければ Collider を使う。
        /// </summary>
        public static bool TryPickRod(Ray ray, GameObject picked, CableSettings settings,
            out Vector3 axisPoint, out float radius, out Vector3 surfacePoint)
        {
            axisPoint = Vector3.zero;
            surfacePoint = Vector3.zero;
            radius = 0f;
            Vector3 normal;
            CableWrap.SurfaceCast cast = null;

            MeshFilter filter = picked != null ? picked.GetComponent<MeshFilter>() : null;
            if (filter != null && filter.sharedMesh != null)
            {
                Mesh mesh = filter.sharedMesh;
                Matrix4x4 matrix = filter.transform.localToWorldMatrix;
                if (RaycastMesh(ray, mesh, matrix, 2000f, out surfacePoint, out normal))
                {
                    cast = (Ray r, float max, out Vector3 p, out Vector3 n) => RaycastMesh(r, mesh, matrix, max, out p, out n);
                    if (CableWrap.MeasureRod(cast, surfacePoint, normal, out axisPoint, out radius)) return true;
                }
            }

            RaycastHit hit;
            if (!Physics.Raycast(ray, out hit, 2000f, settings.collisionMask, QueryTriggerInteraction.Ignore)) return false;
            Collider collider = hit.collider;
            surfacePoint = hit.point;
            cast = (Ray r, float max, out Vector3 p, out Vector3 n) =>
            {
                RaycastHit h;
                bool ok = collider.Raycast(r, out h, max);
                p = h.point;
                n = h.normal;
                return ok;
            };
            return CableWrap.MeasureRod(cast, surfacePoint, hit.normal, out axisPoint, out radius);
        }

        /// <summary>新しい中間点を入れる位置（いちばん近い区間のあいだ）</summary>
        private static int FindInsertIndex(CableData data, Vector3 point)
        {
            var cps = data.controlPoints;
            int best = cps.Count - 1;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < cps.Count - 1; i++)
            {
                float t;
                Vector3 closest = CableMath.ClosestPointOnSegment(point, cps[i].position, cps[i + 1].position, out t);
                float d = (closest - point).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = i + 1;
                }
            }
            return best;
        }

        // ---------- つまんで直す ----------

        private void DrawGrab(CableData data)
        {
            if (!data.HasShape) return;
            Vector3[] pos = data.positions;
            int count = pos.Length;
            float segLen = data.settings.cableLength / Mathf.Max(count - 1, 1);
            int stride = Mathf.Max(1, Mathf.RoundToInt(0.06f / segLen));

            for (int i = 0; i < count; i += stride)
            {
                if (i == grabbedParticle) continue;
                bool pinned = data.IsPinned(i);
                Handles.color = pinned ? PINNED_COLOR : new Color(1f, 1f, 1f, 0.8f);
                float size = HandleUtility.GetHandleSize(pos[i]) * 0.03f;
                if (Handles.Button(pos[i], Quaternion.identity, size, size * 1.8f, Handles.DotHandleCap))
                {
                    grabbedParticle = i;
                    if (StateChanged != null) StateChanged();
                }
            }
            // 手動で固定した粒子は、間引き表示に当たらなくても見せる
            if (data.userPinned != null && Event.current.type == EventType.Repaint)
            {
                Handles.color = PINNED_COLOR;
                for (int i = 0; i < count && i < data.userPinned.Length; i++)
                {
                    if (!data.userPinned[i] || i == grabbedParticle) continue;
                    float size = HandleUtility.GetHandleSize(pos[i]) * 0.045f;
                    Handles.DotHandleCap(0, pos[i], Quaternion.identity, size, EventType.Repaint);
                }
            }

            if (grabbedParticle < 0 || grabbedParticle >= count) return;
            Vector3 p = pos[grabbedParticle];
            Handles.color = data.IsPinned(grabbedParticle) ? PINNED_COLOR : Color.cyan;
            if (Event.current.type == EventType.Repaint)
            {
                Handles.SphereHandleCap(0, p, Quaternion.identity, HandleUtility.GetHandleSize(p) * 0.07f, EventType.Repaint);
            }
            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.PositionHandle(p, Quaternion.identity);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(data, "Move Cable");
                MoveWithFalloff(data, grabbedParticle, moved - p, segLen);
                if (ShapeEdited != null) ShapeEdited();
            }
        }

        /// <summary>つまんだ粒子を動かし、近くの粒子も離れるほど小さく一緒に動かす</summary>
        private void MoveWithFalloff(CableData data, int index, Vector3 delta, float segLen)
        {
            Vector3[] pos = data.positions;
            float range = Mathf.Max(grabRadius, segLen);
            int reach = Mathf.CeilToInt(range * 2f / segLen);
            for (int k = index - reach; k <= index + reach; k++)
            {
                if (k < 0 || k >= pos.Length) continue;
                // 端子につながっている端は、つなぐ先だけで位置を決める。つまんでも動かさない
                if ((k == 0 && startLocked) || (k == pos.Length - 1 && endLocked)) continue;
                if (k != index && data.IsPinned(k)) continue;
                if (k == index && data.anchorPinned != null && data.anchorPinned[k]) continue;
                float d = Mathf.Abs(k - index) * segLen / range;
                float w = Mathf.Exp(-2f * d * d);
                pos[k] += delta * w;
            }
        }
    }
}
#endif
