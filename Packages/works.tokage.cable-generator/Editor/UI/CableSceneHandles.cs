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
        // 引き寄せる中間点。水色と黄の間（緑）は始点と紛れるので、ほかの点に無い紫にする
        private static readonly Color PULL_COLOR = new Color(0.74f, 0.62f, 1f);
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
        // シーンの差し込み口（名前が Port で始まるもの）。端を置くモードに入ったときに集め、マウスを乗せる前から薄い丸で見せる
        private readonly List<Transform> portAll = new List<Transform>();
        private readonly List<Transform> portFacing = new List<Transform>();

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
                Handles.color = isStart ? START_COLOR : isEnd ? END_COLOR : isFollow ? FOLLOW_COLOR : isWrap ? WRAP_COLOR : isFastened ? FASTEN_COLOR : cp.pinned ? PINNED_COLOR : cp.IsPulled ? PULL_COLOR : GUIDE_COLOR;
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
                            CableSceneEdits.MoveWrapEnd(data, cp, movedEnd);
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

                string label = isStart ? L.T("始点") : isEnd ? L.T("終点") : (isFollow ? L.T("沿う ") : isWrap ? L.T("巻きつけ ") : isFastened ? L.T("留め ") : cp.pinned ? L.T("固定 ") : cp.IsPulled ? L.T("引寄 ") : L.T("中間 ")) + i;
                // かんたんでは、留める点を「区間」で呼ぶ（ウィンドウの行と同じ名前）
                if (isFastened && sectionLabels) label = L.F("区間 {0}", CableFasten.SectionNumber(data.controlPoints, i, data.settings.Radius));
                if (locked) label += L.T("（つなぐ先）");
                // 留める点は数が多い。札は、置いているあいだと選んだ点にだけ出す（札で留め具が隠れないように）
                if (isFastened && i != selectedPoint && mode != Mode.AddFastened) continue;
                Handles.Label(pos + Vector3.up * size * 4f, label, LabelStyle);
            }
        }

        /// <summary>
        /// 選んだ点を、矢印で動かした先へ移す。つなぐ先（差し込み口）につないだ端でも、動くのはケーブルの端だけで、
        /// つなぐ先の Transform には触らない（LockedEndMoved で、ウィンドウに「離れた」ことだけを伝える）
        /// </summary>
        public void MovePoint(CableData data, int index, Vector3 moved)
        {
            if (CableSceneEdits.MovePoint(data, index, moved, startLocked, endLocked, LockedEndMoved))
            {
                if (ControlPointsChanged != null) ControlPointsChanged();
            }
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
                CableSceneEdits.TurnFastener(data, cp, normal, turned);
                if (ControlPointsChanged != null) ControlPointsChanged();
            }
            Handles.color = old;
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
                if (CableSceneEdits.RotateEnd(data, cp, movedTip))
                {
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
            if (!locked || (CableConnectorBuilder.IsLShaped(connector) && !CableConnectorBuilder.LExitFollowsPort(connector)))
            {
                EditorGUI.BeginChangeCheck();
                Quaternion rotated = Handles.Disc(rotation, cp.position, axis, radius, false, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    float next = Vector3.SignedAngle(baseUp, rotated * baseUp, axis);
                    CableSceneEdits.RollConnector(data, isStart, next);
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
                case Mode.AddPoint: text = L.T("クリックで中間点を追加（Esc で終了）　置いた点は、ウィンドウで寄せ方（ガイド・引き寄せる・固定）を選べます"); break;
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
            if ((mode == Mode.PlaceStart || mode == Mode.PlaceEnd) && (portShown.Count > 0 || portAll.Count > 0))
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
            bool picked = CableSceneQueries.TryPick(mouse, data.settings, out point, out normal, out onCollider);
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
                int anchor = CableSceneEdits.FastenAnchor(data, point, selectedPoint);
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
                    if (snapped && CableSceneQueries.ProbeSurface(data.settings, aligned + normal * 0.05f, -normal, 0.1f, out hit, out hitNormal))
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
                        CableSceneQueries.ProbeSurface(data.settings, point + normal * 0.02f, Vector3.down, 5f, out below, out belowNormal))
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
                        CableSceneQueries.ProbeSurface(data.settings, point + normal * 0.02f, Vector3.down, 5f, out below, out belowNormal))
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
                GameObject fastenMissed = CableSceneQueries.FindUncollided(e.mousePosition, data.settings, out fastenedOn);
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
                    string fastenNotice;
                    bool added = CableSceneEdits.AddFastened(data, point - normal * data.settings.Radius, normal, fastenType, fastenInterval, ref selectedPoint, out fastenNotice);
                    if (fastenNotice != null) ShowNotice(fastenNotice);
                    if (added)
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
                bool hadStart = cps.Count > 0;
                CableSceneEdits.PlaceKind kind = mode == Mode.PlaceStart ? CableSceneEdits.PlaceKind.Start
                    : mode == Mode.PlaceEnd ? CableSceneEdits.PlaceKind.End
                    : mode == Mode.AddPoint ? CableSceneEdits.PlaceKind.AddPoint : CableSceneEdits.PlaceKind.None;
                int placedIndex = CableSceneEdits.PlacePoint(data, kind, point, surfaceNormal);
                if (mode == Mode.PlaceStart)
                {
                    // 置いた直後は選ばない。選ぶと大きなハンドルが出て、機材の差し込み口を隠す（動かすときは点を押して選ぶ）
                    selectedPoint = -1;
                    SetMode(cps.Count < 2 && !endLocked ? Mode.PlaceEnd : Mode.None);
                }
                else if (mode == Mode.PlaceEnd)
                {
                    selectedPoint = -1;
                    if (hadStart) SetMode(Mode.None);
                }
                else if (mode == Mode.AddPoint && placedIndex >= 0)
                {
                    selectedPoint = placedIndex;
                }
                if (ControlPointsChanged != null) ControlPointsChanged();
                if (found != null && TerminalFound != null) TerminalFound(foundForStart, found);
                if (missedPort && TerminalMissed != null) TerminalMissed(foundForStart);
                // 見えている物を通り抜けて、奥に置いたときは知らせる（Collider の無い机や機材。黙って床に置くと、気づけない）
                string placedOn = null;
                GameObject missed = found == null ? CableSceneQueries.FindUncollided(e.mousePosition, data.settings, out placedOn) : null;
                if (missed != null && ColliderMissing != null) ColliderMissing(missed, placedOn);
                if (StateChanged != null) StateChanged();
                e.Use();
            }
        }

        /// <summary>
        /// マウスの下に見えている物が、ケーブルの当たる Collider を持たず、クリックが通り抜けるなら、その物。
        /// placedOn は、通り抜けた先（奥の Collider の物の名前。無ければ「高さ 0 の平面」か「仮の床」）。
        /// 見えている面のすぐ近くに Collider の面があれば（見た目のメッシュと別に、当たり用の Collider を置いた物）、通り抜けとはみなさない
        /// </summary>
        public static GameObject FindUncollided(Vector2 mousePosition, CableSettings settings, out string placedOn)
        {
            return CableSceneQueries.FindUncollided(mousePosition, settings, out placedOn);
        }

        /// <summary>
        /// クリックした物の近くにある、つなぐ先の目印（Transform だけで、子も無い空オブジェクト）。
        /// クリックした物の子から探し、無ければ親を 1 段ずつ上がって探す。point から maxDistance 以内で、いちばん近いものを返す。
        /// </summary>
        public static Transform FindNearbyTerminal(GameObject picked, Vector3 point, float maxDistance)
        {
            return CableSceneQueries.FindNearbyTerminal(picked, point, maxDistance);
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
            return CableSceneQueries.FindTerminalOnRay(picked, ray, hitPoint, maxDistance);
        }

        /// <summary>
        /// 端を置くときに見せる目印：picked から親をたどり、point から maxDistance 以内に目印がある最初の段の、その範囲の目印をすべて into に入れる
        /// </summary>
        public static void FindTerminalsAround(GameObject picked, Vector3 point, float maxDistance, List<Transform> into)
        {
            CableSceneQueries.FindTerminalsAround(picked, point, maxDistance, into);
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
            GameObject picked = CableSceneQueries.PickTarget(mousePosition, settings);
            if (picked != portHoverObject || portScopes.Count == 0)
            {
                portHoverObject = picked;
                CableSceneQueries.CollectTerminalScopes(picked, portScopes);
            }
            CableSceneQueries.TerminalsAround(portScopes, surfacePoint, TERMINAL_REVEAL_DISTANCE, portShown);
            portSnap = CableSceneQueries.NearestTerminalOnRay(portScopes, HandleUtility.GUIPointToWorldRay(mousePosition), surfacePoint, TERMINAL_SNAP_DISTANCE);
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
            portAll.Clear();
            if (mode != Mode.PlaceStart && mode != Mode.PlaceEnd) return;
            portAll.AddRange(CablePort.FindInScene());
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
            Camera camera = SceneView.currentDrawingSceneView != null ? SceneView.currentDrawingSceneView.camera : null;
            Color old = Handles.color;
            // マウスを乗せる前から、シーンの差し込み口を薄い丸と点で見せる（乗せるまで、どこにつなげるか分からなかった）。
            // 遠くからでも場所が分かるよう、真ん中に画面で同じ大きさの点を打つ。名前の札は、乗せた機材のぶんだけ出す
            if (camera != null)
            {
                CableSceneQueries.PortsFacing(portAll, camera.transform.position, camera.transform.forward, camera.orthographic, portFacing);
                foreach (Transform t in portFacing)
                {
                    if (portShown.Contains(t)) continue;
                    if (camera.WorldToViewportPoint(t.position).z <= 0f) continue;
                    Color faint = portUsedBy.ContainsKey(t) ? PORT_USED_COLOR : PORT_COLOR;
                    Handles.color = new Color(faint.r, faint.g, faint.b, 0.6f);
                    Handles.DrawWireDisc(t.position, t.forward, TERMINAL_SNAP_DISTANCE, 1.5f);
                    Handles.DrawSolidDisc(t.position, camera.transform.forward, HandleUtility.GetHandleSize(t.position) * 0.022f);
                }
                Handles.color = old;
            }
            if (portShown.Count == 0) return;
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

        /// <summary>マウスの下の面を探す。Collider がなければ仮の床（なければ高さ 0 の平面）に置く。</summary>
        public static bool TryPick(Vector2 mousePosition, CableSettings settings, out Vector3 point, out Vector3 normal)
        {
            return CableSceneQueries.TryPick(mousePosition, settings, out point, out normal);
        }

        /// <param name="onCollider">Collider の面に当たったら true（仮の床や高さ 0 の平面なら false）</param>
        public static bool TryPick(Vector2 mousePosition, CableSettings settings, out Vector3 point, out Vector3 normal, out bool onCollider)
        {
            return CableSceneQueries.TryPick(mousePosition, settings, out point, out normal, out onCollider);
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
                rodHover = CableSceneQueries.TryPickRod(ray, CableSceneQueries.PickVisible(e.mousePosition), data.settings,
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
                    selectedPoint = CableSceneEdits.AddWrap(data, wrapAxisStart, rodAxisPoint, (wrapStartRadius + rodRadius) * 0.5f);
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
            return CableSceneEdits.InsertWrap(data, axisStart, axisEnd, rodRadius);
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
            int index = followCandidates.IndexOf(CableSceneQueries.PickVisible(mousePosition));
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

        /// <summary>
        /// マウスの下の面（差し込み口を置く所）。見えているメッシュの面を先に取り、取れなければ Collider の面。
        /// target は面の持ち主。何も無ければ false
        /// </summary>
        public static bool TryPickSurface(Vector2 mousePosition, out GameObject target, out Vector3 point, out Vector3 normal)
        {
            return CableSceneQueries.TryPickSurface(mousePosition, out target, out point, out normal);
        }

        /// <summary>
        /// レイの先の棒を調べ、軸の上の点と半径を返す。
        /// picked（マウスの下に見えている物）にメッシュがあればその面を使い、なければ Collider を使う。
        /// </summary>
        public static bool TryPickRod(Ray ray, GameObject picked, CableSettings settings,
            out Vector3 axisPoint, out float radius, out Vector3 surfacePoint)
        {
            return CableSceneQueries.TryPickRod(ray, picked, settings, out axisPoint, out radius, out surfacePoint);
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
                CableSceneEdits.MoveShape(data, grabbedParticle, moved - p, segLen, grabRadius, startLocked, endLocked);
                if (ShapeEdited != null) ShapeEdited();
            }
        }
    }
}
#endif
