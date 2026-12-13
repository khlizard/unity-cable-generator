#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ケーブルの初期形状を作る。
    /// 制御点を結ぶ基準の経路に、乱数の種から作った「寄り道」を足して、指定の全長ちょうどになるよう寄り道の大きさを決める。
    /// </summary>
    public static class CableShapeInitializer
    {
        /// <summary>position の真下の面の高さを返す。fromY より上の面は見ない。面がなければ false。</summary>
        public delegate bool GroundSampler(Vector3 position, float fromY, out float groundY);

        /// <summary>position が、机の上の機材のような物の中にあれば true（面に触れているだけなら false）。</summary>
        public delegate bool ObstacleTest(Vector3 position);

        public class Result
        {
            public Vector3[] positions;
            public bool[] pinned;
            // 固定点を結ぶのに最低限必要な長さ
            public float requiredLength;
            // 問題がなければ null
            public string warning;
            // warning が、対処の要らない案内のとき true（なじませれば解消する、など）
            public bool warningIsNote;
        }

        // 端点の向きを指定したとき、まっすぐにする長さ（直径の何倍か）
        private const float PLUG_LENGTH_DIAMETERS = 4f;
        // 向き指定を使うのに要る余長（直線部の何倍か）
        private const float DIRECTION_RESERVE_FACTOR = 4f;
        // ほかのケーブルに沿わせたときの、向き指定に要る余長（直線部の何倍か）。
        // 余長は沿わない両端の短い区間だけに出るので、多いと輪になる。端点から直線部の先へ回る分（2 倍）だけにする
        private const float FOLLOW_DIRECTION_RESERVE_FACTOR = 2f;
        // 沿わせた区間の前後で、沿う向きの延長に置くガイドの距離 (m)。束へ横から入らず、沿う向きに合流させる
        private const float FOLLOW_MERGE_GUIDE = 0.06f;
        // 蛇行で向きが振れる最大角（ラジアン）
        private const float MEANDER_MAX_ANGLE = 2.2f;
        // 面を探すとき、今の高さからどれだけ上まで見るか
        private const float STEP_UP = 0.05f;
        private const int MAX_LOOPS = 16;
        // 1 か所に巻くとき、1 巻きごとに外へずらす量（直径に対する比）。隣の巻きと重ならないよう 1 より大きくする
        private const float COIL_PITCH = 1.6f;
        // つなぎ目の折れをならす反復の上限
        private const int KINK_SMOOTH_ITERATIONS = 64;

        private class Span
        {
            public Vector3 a;
            public Vector3 b;
            public List<Vector3> guides = new List<Vector3>();
            // 端点の向き指定による、まっすぐで動かない区間
            public bool rigid;
            public float straightLength;
            public float baseLength;
            public float length;
            public int segments;
            public List<Vector3> basePath;
            // 棒への巻きつけの経路（rigid のときだけ）。あれば、a〜b の直線の代わりにこの経路をたどる
            public List<Vector3> fixedPath;
            // ほかのケーブルに沿わせた区間の前後で、うねりを出す側（水平）。ゼロなら決めない
            public Vector3 outward;
            // 留めた点と点の間（ほぼ張る区間）。segments は BuildSpans が決める
            public bool taut;
            public Vector3 tautDirA;
            public Vector3 tautDirB;
            // 留めた 2 点の間の線（物をよけて回ることがある）
            public List<Vector3> tautLine;
            public Vector3 sag;
            // 留めた点に隣り合う、柔らかい区間
            public bool nearFastener;
            // 壁に留めた点に隣り合う区間で、その壁の面（点と、外向きの法線）。形がこの面より奥へ出ないようにする。ゼロなら決めない
            public Vector3 wallNormal;
            public Vector3 wallPoint;
        }

        private class Loop
        {
            public float start;
            public float arc;
            public float sign;
            public float shape;
            // 1 か所に巻くとき（growth > 0）だけ使う。巻き始めの半径と、1 ラジアン回るごとに半径が広がる量
            public float radius;
            public float growth;
        }

        // ---------- 公開 API ----------

        /// <summary>固定点を順に結ぶ折れ線の長さ（これより短いケーブルは張れない）。巻きつけの長さは、太さを 0 として数える</summary>
        public static float RequiredLength(List<CableControlPoint> controlPoints)
        {
            return KeyPathLength(controlPoints, null, false);
        }

        /// <summary>固定点を順に結ぶ長さ（これより短いケーブルは張れない）。棒への巻きつけは、螺旋の長さで数える</summary>
        public static float RequiredLength(List<CableControlPoint> controlPoints, CableSettings settings)
        {
            return KeyPathLength(controlPoints, settings, false);
        }

        /// <summary>制御点（ガイドも含む）を順に結ぶ折れ線の長さ。巻きつけの長さは、太さを 0 として数える</summary>
        public static float RouteLength(List<CableControlPoint> controlPoints)
        {
            return KeyPathLength(controlPoints, null, true);
        }

        /// <summary>制御点（ガイドも含む）を順に結ぶ長さ。棒への巻きつけは、螺旋の長さで数える</summary>
        public static float RouteLength(List<CableControlPoint> controlPoints, CableSettings settings)
        {
            return KeyPathLength(controlPoints, settings, true);
        }

        /// <summary>巻きつけのばらつきに使う乱数の種。中間点ごとに変える</summary>
        private static int WrapSeed(CableSettings settings, int index)
        {
            return (settings != null ? settings.seed : 0) + index * 7919;
        }

        /// <summary>
        /// 決まった経路をそのままたどる中間点（ほかのケーブルに沿わせた区間、棒に巻きつけた螺旋）なら、その経路。ほかは null。
        /// 経路は動かない区間になり、たるみも足さない
        /// </summary>
        private static List<Vector3> FixedPath(List<CableControlPoint> cps, int index, CableSettings settings)
        {
            if (index <= 0 || index >= cps.Count - 1) return null;
            CableControlPoint cp = cps[index];
            if (CableFollow.IsValid(cp)) return new List<Vector3>(cp.followPath);
            if (CableWrap.IsValid(cp)) return CableWrap.BuildPath(cp, settings != null ? settings.Radius : 0f, WrapSeed(settings, index));
            if (CableFasten.IsValid(cp)) return CableFasten.BuildPath(cps, index, settings, 0f, 0f);
            return null;
        }

        /// <summary>向き指定を使うのに要る余長の倍率。ほかのケーブルに沿わせていれば小さくする</summary>
        private static float ReserveFactor(List<CableControlPoint> cps)
        {
            for (int i = 1; i < cps.Count - 1; i++)
            {
                if (CableFollow.IsValid(cps[i])) return FOLLOW_DIRECTION_RESERVE_FACTOR;
            }
            return DIRECTION_RESERVE_FACTOR;
        }

        private static float KeyPathLength(List<CableControlPoint> cps, CableSettings settings, bool includeGuides)
        {
            float len = 0f;
            bool has = false;
            Vector3 prev = Vector3.zero;
            for (int i = 0; i < cps.Count; i++)
            {
                var cp = cps[i];
                bool isEnd = i == 0 || i == cps.Count - 1;
                List<Vector3> path = FixedPath(cps, i, settings);
                if (path != null)
                {
                    if (has) len += Vector3.Distance(prev, path[0]);
                    len += CableMath.PolylineLength(path);
                    prev = path[path.Count - 1];
                    has = true;
                    continue;
                }
                if (!cp.pinned && !isEnd && !includeGuides) continue;
                if (has) len += Vector3.Distance(prev, cp.position);
                prev = cp.position;
                has = true;
            }
            return len;
        }

        /// <summary>
        /// 生成に最低限必要な全長。固定点を結ぶ長さに、端点の向き指定（端点からまっすぐ出す）に必要な余長を足す。
        /// </summary>
        public static float MinimumLength(CableSettings settings, List<CableControlPoint> controlPoints)
        {
            float required = RequiredLength(controlPoints, settings);
            int last = controlPoints.Count - 1;
            bool wanted = controlPoints[0].useDirection || controlPoints[last].useDirection;
            if (!wanted) return required + 0.01f;
            // BuildSpans は、余長が直線部の 4 倍を超えないと向き指定を使わない。
            // 直線部はセグメント長の整数倍で、セグメント長は全長で決まるので、数回繰り返して求める
            float length = required;
            for (int iter = 0; iter < 4; iter++)
            {
                CableSettings probe = settings.Clone();
                probe.cableLength = Mathf.Max(length, 0.05f);
                float segLen = probe.EffectiveSegmentLength;
                float reserve = Mathf.Max(PlugLength(probe, true, segLen),
                    PlugLength(probe, false, segLen)) * ReserveFactor(controlPoints);
                length = required + reserve + segLen * 2f + 0.02f;
            }
            return length;
        }

        /// <summary>
        /// 端点の向き指定を使うのに足りない長さ (m)。足りていれば（または向き指定がなければ）0。
        /// 足りないと、生成は向き指定を使わずに形を作る（BuildSpans と同じ判定）。
        /// </summary>
        public static float DirectionShortage(CableSettings settings, List<CableControlPoint> cps)
        {
            if (cps == null || cps.Count < 2) return 0f;
            return DirectionShortage(settings, cps, settings.cableLength / settings.SegmentCount);
        }

        /// <summary>
        /// 端の向き指定を、生成が実際に使うか（BuildSpans と同じ判定）。向き指定が ON で向きがあり、余長が足りているときだけ true。
        /// </summary>
        public static bool DirectionUsed(CableSettings settings, List<CableControlPoint> cps, bool isStart)
        {
            if (cps == null || cps.Count < 2) return false;
            return DirectionUsed(settings, cps, isStart, settings.cableLength / settings.SegmentCount);
        }

        private static bool DirectionUsed(CableSettings settings, List<CableControlPoint> cps, bool isStart, float segLen)
        {
            CableControlPoint cp = isStart ? cps[0] : cps[cps.Count - 1];
            if (!cp.useDirection || cp.direction.sqrMagnitude <= 1e-8f) return false;
            float free = settings.cableLength - RequiredLength(cps, settings);
            float reserve = Mathf.Max(PlugLength(settings, true, segLen),
                PlugLength(settings, false, segLen)) * ReserveFactor(cps);
            return free > reserve;
        }

        private static float DirectionShortage(CableSettings settings, List<CableControlPoint> cps, float segLen)
        {
            int last = cps.Count - 1;
            bool wanted = (cps[0].useDirection && cps[0].direction.sqrMagnitude > 1e-8f) ||
                          (cps[last].useDirection && cps[last].direction.sqrMagnitude > 1e-8f);
            if (!wanted) return 0f;
            float free = settings.cableLength - RequiredLength(cps, settings);
            float reserve = Mathf.Max(PlugLength(settings, true, segLen),
                PlugLength(settings, false, segLen)) * ReserveFactor(cps);
            return free <= reserve ? reserve - free : 0f;
        }

        /// <summary>
        /// 長さを自動で決めるときの全長。経路の長さにたるみ（slack、0.2 で 20 %）を足し、最低限必要な全長は下回らない。
        /// 棒に巻きつけた螺旋と、ほかのケーブルに沿わせた区間は、決まった経路をたどるので、たるみは足さない（足すと、その分が床の部分に出て、たるみを 0 にしても短くならない）
        /// </summary>
        public static float AutoLength(CableSettings settings, List<CableControlPoint> controlPoints, float slack)
        {
            float route = RouteLength(controlPoints, settings);
            float wrapped = WrappedLength(controlPoints, settings);
            float wanted = (route - wrapped) * (1f + Mathf.Max(0f, slack)) + wrapped;
            if (CableFasten.Any(controlPoints))
            {
                // 留めた点と点の間は、たるみではなく「留めた間の余り」で決める（留めた所は張る。たるみは留めていない所に出る）
                float tautCurve;
                float tautChord = TautLength(controlPoints, settings, out tautCurve);
                float fastenSlack = settings != null ? settings.fastenSlack : 0f;
                wanted = (route - wrapped - tautChord) * (1f + Mathf.Max(0f, slack)) + tautCurve * (1f + fastenSlack) + wrapped;
            }
            return Mathf.Max(wanted, MinimumLength(settings, controlPoints));
        }

        /// <summary>留めた点と点の間で、点を結んだ長さより足される長さ (m)。面をまたぐ所の曲がりと「留めた間の余り」のぶん（AutoLength と同じ数え方）</summary>
        public static float FastenExtraLength(CableSettings settings, List<CableControlPoint> controlPoints)
        {
            if (!CableFasten.Any(controlPoints)) return 0f;
            float tautCurve;
            float tautChord = TautLength(controlPoints, settings, out tautCurve);
            float fastenSlack = settings != null ? settings.fastenSlack : 0f;
            return Mathf.Max(0f, tautCurve * (1f + fastenSlack) - tautChord);
        }

        /// <summary>留めた点と点の間（隣り合う留める点どうし）の、直線の長さの合計。curve は、留めた向きをなめらかにつないだ線の長さの合計</summary>
        private static float TautLength(List<CableControlPoint> cps, CableSettings settings, out float curve)
        {
            float chord = 0f;
            curve = 0f;
            for (int i = 1; i < cps.Count - 2; i++)
            {
                if (!CableFasten.IsValid(cps[i]) || !CableFasten.IsValid(cps[i + 1])) continue;
                List<Vector3> a = CableFasten.BuildPath(cps, i, settings, 0f, 0f);
                List<Vector3> b = CableFasten.BuildPath(cps, i + 1, settings, 0f, 0f);
                Vector3 from = a[a.Count - 1];
                chord += Vector3.Distance(from, b[0]);
                curve += CableMath.PolylineLength(CableFasten.Route(cps[i], cps[i + 1], from, CableFasten.EndDirection(a), b[0], CableFasten.StartDirection(b), settings));
            }
            return chord;
        }

        /// <summary>決まった経路（棒に巻きつけた螺旋、ほかのケーブルに沿わせた区間）の長さの合計（KeyPathLength と同じ数え方）</summary>
        public static float WrappedLength(List<CableControlPoint> cps, CableSettings settings)
        {
            float len = 0f;
            for (int i = 0; i < cps.Count; i++)
            {
                List<Vector3> path = FixedPath(cps, i, settings);
                if (path != null) len += CableMath.PolylineLength(path);
            }
            return len;
        }

        /// <summary>生成できるか確かめる。できなければ error に理由を入れて false。</summary>
        public static bool Validate(CableSettings settings, List<CableControlPoint> controlPoints, out string error)
        {
            error = null;
            if (controlPoints == null || controlPoints.Count < 2)
            {
                error = L.T("始点と終点を指定してください。");
                return false;
            }
            float required = RequiredLength(controlPoints, settings);
            if (settings.cableLength < required - 1e-4f)
            {
                error = L.F("ケーブルが短すぎます。固定点を結ぶには {0:0.00} m 以上が必要です（今は {1:0.00} m）。", required, settings.cableLength);
                return false;
            }
            return true;
        }

        /// <summary>初期形状を作る。ground が null なら高さは制御点の間を直線で補う。</summary>
        public static Result Generate(CableSettings settings, List<CableControlPoint> controlPoints, GroundSampler ground)
        {
            return Generate(settings, controlPoints, ground, null);
        }

        /// <param name="inside">物の中かどうかを調べる関数。渡すと、うねりが機材の中を通る形を避ける（null なら調べない）</param>
        public static Result Generate(CableSettings settings, List<CableControlPoint> controlPoints, GroundSampler ground, ObstacleTest inside)
        {
            var result = new Result();
            result.requiredLength = controlPoints != null ? RequiredLength(controlPoints, settings) : 0f;
            string error;
            if (!Validate(settings, controlPoints, out error))
            {
                result.warning = error;
                return result;
            }

            float radius = settings.Radius;
            int totalSegments = settings.SegmentCount;
            float segLen = settings.cableLength / totalSegments;

            float directionShortage;
            List<Span> spans = BuildSpans(settings, controlPoints, segLen, out directionShortage);
            AllocateLength(spans, settings.cableLength, segLen, ref totalSegments);

            var positions = new List<Vector3>(totalSegments + 1);
            var pinned = new List<bool>(totalSegments + 1);
            // 巻きつけの区間は、粒子を結ぶ折れ線が螺旋より少し短くなる。長さの確認ではそのぶんを足す
            float chordLoss = 0f;
            for (int k = 0; k < spans.Count; k++)
            {
                Span sp = spans[k];
                Vector3[] pts = sp.rigid
                    ? GenerateRigidSpan(sp)
                    : sp.taut
                        ? GenerateTautSpan(sp)
                        : GenerateSpan(sp, settings, settings.seed + k * 104729, ground, radius, inside);
                if (sp.fixedPath != null) chordLoss += Mathf.Max(0f, sp.length - CableMath.PolylineLength(pts, pts.Length));
                int from = k == 0 ? 0 : 1; // 区間のつなぎ目は前の区間の終点と同じなので飛ばす
                for (int i = from; i < pts.Length; i++)
                {
                    positions.Add(pts[i]);
                    bool isAnchor = i == 0 || i == pts.Length - 1;
                    pinned.Add(sp.rigid || isAnchor);
                }
            }

            result.positions = positions.ToArray();
            result.pinned = pinned.ToArray();

            if (settings.selfCollision)
            {
                LiftCrossings(result.positions, result.pinned, settings.diameter, segLen);
            }

            float actual = CableMath.PolylineLength(result.positions, result.positions.Length) + chordLoss;
            if (actual > settings.cableLength * 1.05f)
            {
                // 長すぎるぶんは、なじませると粒子の間隔が詰まって全長に合う
                result.warning = L.F("初期形状 ({0:0.00} m) は全長 ({1:0.00} m) より長めです。「重力でなじませる」を押すと全長に合います。", actual, settings.cableLength);
                result.warningIsNote = true;
            }
            else if (actual < settings.cableLength * 0.95f)
            {
                result.warning = L.F("初期形状 ({0:0.00} m) が全長 ({1:0.00} m) より短めです。「重力でなじませる」を押すと伸びます。足りないままなら「たるみ」を減らすか、詳細の「3 置き方」で「広がる範囲」を広げてください。", actual, settings.cableLength);
            }
            else if (settings.cableLength < result.requiredLength * 1.02f && !CableFasten.Any(controlPoints))
            {
                // 留める点があるケーブルは、張るのがねらいどおりなので知らせない
                result.warning = L.T("余長がほとんどありません。ケーブルはほぼ張った状態になります。");
            }
            else if (directionShortage > 0f)
            {
                result.warning = L.F("余長が足りないので、端点の向き指定を使っていません（端子は根元のケーブルの向きに付きます）。全長をあと {0:0.00} m 以上長くしてください。", directionShortage + 0.01f);
            }
            return result;
        }

        // ---------- 区間の組み立て ----------

        /// <param name="directionShortage">端点の向き指定を使えなかったとき、足りなかった長さ (m)。使えたら 0</param>
        private static List<Span> BuildSpans(CableSettings settings, List<CableControlPoint> cps, float segLen, out float directionShortage)
        {
            var spans = new List<Span>();
            int last = cps.Count - 1;
            // 端子を付ける端は、端子の長さぶんまでまっすぐにする（端子の根元でケーブルが折れて見えないように）
            float startPlugLength = PlugLength(settings, true, segLen);
            float endPlugLength = PlugLength(settings, false, segLen);
            // 向き指定の区間で全長を使い切らないようにする（DirectionUsed が余長を見る）
            bool startPlug = DirectionUsed(settings, cps, true, segLen);
            bool endPlug = DirectionUsed(settings, cps, false, segLen);
            directionShortage = DirectionShortage(settings, cps, segLen);

            Vector3 startPos = cps[0].position;
            Vector3 endPos = cps[last].position;
            Vector3 cursor = startPos;
            Vector3 tail = endPos;
            if (startPlug)
            {
                if (CableConnectorBuilder.IsLShaped(settings.ResolvedConnector(true)))
                {
                    // L字は、端点から角まで挿す向きの逆へ進み、そこで直角に曲がって、ケーブルが出る向きへ進む
                    List<Vector3> path = LPlugPath(settings, true, startPos, cps[0].direction.normalized, startPlugLength);
                    cursor = path[path.Count - 1];
                    spans.Add(new Span { a = startPos, b = cursor, rigid = true, fixedPath = path });
                }
                else
                {
                    Vector3 p = startPos + cps[0].direction.normalized * startPlugLength;
                    spans.Add(new Span { a = startPos, b = p, rigid = true });
                    cursor = p;
                }
            }
            List<Vector3> endPath = null;
            if (endPlug)
            {
                if (CableConnectorBuilder.IsLShaped(settings.ResolvedConnector(false)))
                {
                    // 端点から出る向きの順の経路を作り、向きを逆にしてケーブル側からたどる
                    endPath = LPlugPath(settings, false, endPos, cps[last].direction.normalized, endPlugLength);
                    endPath.Reverse();
                    tail = endPath[0];
                }
                else
                {
                    tail = endPos + cps[last].direction.normalized * endPlugLength;
                }
            }

            // 留める点：留めた点と点の間の粒子の数が「留めた間の余り」に合うよう、動かない区間の端を少し延ばす
            Dictionary<int, List<Vector3>> fastenPaths = null;
            Dictionary<int, int> tautSegments = null;
            if (CableFasten.Any(cps)) BuildFastenPaths(settings, cps, segLen, out fastenPaths, out tautSegments);

            var current = new Span { a = cursor };
            for (int i = 1; i <= last; i++)
            {
                if (i == last)
                {
                    current.b = tail;
                    spans.Add(current);
                }
                else if (fastenPaths != null && fastenPaths.ContainsKey(i))
                {
                    List<Vector3> path = fastenPaths[i];
                    current.b = path[0];
                    if (!current.taut) current.nearFastener = true;
                    Vector3 fastenNormal = CableFasten.Normal(cps[i]);
                    bool onWall = Mathf.Abs(fastenNormal.y) < CableControlPoint.FACING_UP_NORMAL_Y;
                    if (onWall && !current.taut)
                    {
                        current.wallNormal = fastenNormal;
                        current.wallPoint = path[0];
                    }
                    spans.Add(current);
                    Vector3 pathEnd = path[path.Count - 1];
                    spans.Add(new Span { a = path[0], b = pathEnd, rigid = true, fixedPath = path });
                    current = new Span { a = pathEnd, nearFastener = true };
                    if (onWall)
                    {
                        current.wallNormal = fastenNormal;
                        current.wallPoint = pathEnd;
                    }
                    int count;
                    if (tautSegments.TryGetValue(i, out count))
                    {
                        List<Vector3> next = fastenPaths[i + 1];
                        current.nearFastener = false;
                        current.taut = true;
                        current.wallNormal = Vector3.zero;
                        current.segments = count;
                        current.tautDirA = CableFasten.EndDirection(path);
                        current.tautDirB = CableFasten.StartDirection(next);
                        float sign = CableNoise.Hash01(i, settings.seed + 31) < 0.5f ? -1f : 1f;
                        current.sag = CableFasten.SagDirection(cps[i], cps[i + 1], pathEnd, next[0], sign);
                        bool detoured;
                        current.tautLine = CableFasten.Route(cps[i], cps[i + 1], pathEnd, current.tautDirA, next[0], current.tautDirB, settings, out detoured);
                        // 物の角の外を回る所の余りは、下ではなく、外へふくらませる（下へふくらませると物の中へ入る）
                        if (detoured) current.sag = (CableFasten.Normal(cps[i]) + CableFasten.Normal(cps[i + 1])).normalized;
                    }
                }
                else if (FixedPath(cps, i, settings) != null)
                {
                    // 棒に巻きつける区間と、ほかのケーブルに沿わせた区間。経路をそのまま動かない区間にして、前後の区間をその両端につなぐ
                    List<Vector3> path = FixedPath(cps, i, settings);
                    bool follow = CableFollow.IsValid(cps[i]);
                    int n = path.Count;
                    // 沿わせた区間には、沿う向きに合流し、沿う向きのまま離れる（束を横切って入らない）
                    if (follow)
                    {
                        current.guides.Add(path[0] - (path[1] - path[0]).normalized * FOLLOW_MERGE_GUIDE);
                        current.outward = CableFollow.Outward(cps[i], true);
                    }
                    current.b = path[0];
                    spans.Add(current);
                    spans.Add(new Span { a = path[0], b = path[n - 1], rigid = true, fixedPath = path });
                    current = new Span { a = path[n - 1] };
                    if (follow)
                    {
                        current.guides.Add(path[n - 1] + (path[n - 1] - path[n - 2]).normalized * FOLLOW_MERGE_GUIDE);
                        current.outward = CableFollow.Outward(cps[i], false);
                    }
                }
                else if (cps[i].pinned)
                {
                    current.b = cps[i].position;
                    spans.Add(current);
                    current = new Span { a = cps[i].position };
                }
                else
                {
                    current.guides.Add(cps[i].position);
                }
            }
            if (endPlug) spans.Add(new Span { a = tail, b = endPos, rigid = true, fixedPath = endPath });
            return spans;
        }

        /// <summary>
        /// 留める点の動かない経路と、留めた点と点の間の粒子の数を決める。
        /// 留めた間の実際の長さは「粒子の数 × 粒子の間隔」に丸まるので、そのままでは余りが区間ごとにばらつく。
        /// 粒子の数を先に決め、間の長さがそれに合うよう、動かない区間の端を粒子 1 つぶんまで延ばす
        /// </summary>
        private static void BuildFastenPaths(CableSettings settings, List<CableControlPoint> cps, float segLen,
            out Dictionary<int, List<Vector3>> paths, out Dictionary<int, int> tautSegments)
        {
            paths = new Dictionary<int, List<Vector3>>();
            tautSegments = new Dictionary<int, int>();
            int last = cps.Count - 1;
            var back = new float[cps.Count];
            var front = new float[cps.Count];
            float stretch = 1f + Mathf.Max(0f, settings.fastenSlack);
            for (int i = 1; i < last - 1; i++)
            {
                if (!CableFasten.IsValid(cps[i]) || !CableFasten.IsValid(cps[i + 1])) continue;
                int count = 0;
                for (int it = 0; it < 8; it++)
                {
                    List<Vector3> a = CableFasten.BuildPath(cps, i, settings, 0f, front[i]);
                    List<Vector3> b = CableFasten.BuildPath(cps, i + 1, settings, back[i + 1], 0f);
                    bool detoured;
                    float length = CableMath.PolylineLength(CableFasten.Route(cps[i], cps[i + 1], a[a.Count - 1], CableFasten.EndDirection(a), b[0], CableFasten.StartDirection(b), settings, out detoured));
                    if (it == 0) count = Mathf.Max(1, Mathf.FloorToInt(length * stretch / segLen + 1e-3f));
                    float diff = length - count * segLen / stretch;
                    if (diff <= 1e-5f) break; // 短すぎて合わせられない区間は、そのまま張る
                    if (detoured)
                    {
                        // 物の角の外を回る所は、動かない区間を延ばした先も面の上にあるときだけ延ばす（角の先まで延ばすと物の中へ入る）。
                        // どちらも延ばせなければ、粒子の数を切り上げ、余りは角の外のふくらみになる
                        bool canFront = OnSurface(cps, i, settings, 0f, front[i] + diff);
                        bool canBack = OnSurface(cps, i + 1, settings, back[i + 1] + diff, 0f);
                        if (!canFront && !canBack)
                        {
                            count = Mathf.Max(1, Mathf.CeilToInt(length * stretch / segLen - 1e-3f));
                            break;
                        }
                        if (canFront && canBack)
                        {
                            front[i] += diff * 0.5f;
                            back[i + 1] += diff * 0.5f;
                        }
                        else if (canFront) front[i] += diff;
                        else back[i + 1] += diff;
                        continue;
                    }
                    front[i] += diff * 0.5f;
                    back[i + 1] += diff * 0.5f;
                }
                tautSegments[i] = count;
            }
            for (int i = 1; i < last; i++)
            {
                if (CableFasten.IsValid(cps[i])) paths[i] = CableFasten.BuildPath(cps, i, settings, back[i], front[i]);
            }
        }

        /// <summary>
        /// 留める点 index の動かない区間を、手前へ back・先へ front だけ延ばしても、延ばした端が留めた面の上にあるか
        /// （面のすぐ上にあり、そこまでの間に物が無い）
        /// </summary>
        private static bool OnSurface(List<CableControlPoint> cps, int index, CableSettings settings, float back, float front)
        {
            List<Vector3> path = CableFasten.BuildPath(cps, index, settings, back, front);
            Vector3 end = front > 0f ? path[path.Count - 1] : path[0];
            Vector3 normal = CableFasten.Normal(cps[index]);
            int mask = settings.collisionMask;
            if (Physics.Linecast(cps[index].position, end, mask, QueryTriggerInteraction.Ignore)) return false;
            return Physics.Raycast(end, -normal, settings.Radius + 0.004f, mask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// L字の端子の端の、まっすぐに保つ経路（端点から始まる）。端点から角まで direction へ進み、
        /// そこで曲がって、ケーブルが出る向き（Scene ビューの黄色い線）へ plugLength まで進む
        /// </summary>
        private static List<Vector3> LPlugPath(CableSettings settings, bool isStart, Vector3 endpoint, Vector3 direction, float plugLength)
        {
            float seat = settings.ConnectorSeatLength(isStart);
            Vector3 corner = endpoint + direction * seat;
            Vector3 exit = CableConnectorBuilder.LExitDirection(-direction, isStart ? settings.startConnectorRoll : settings.endConnectorRoll);
            return new List<Vector3> { endpoint, corner, corner + exit * (plugLength - seat) };
        }

        /// <summary>
        /// 突き抜けを調べないでよい、端からの長さ (m)。端子は機材の面に挿さっているのが正しいので、
        /// まっすぐに保つ長さに、太さのぶんを足す
        /// </summary>
        public static float EndClearance(CableSettings settings, bool isStart)
        {
            return PlugLength(settings, isStart, Mathf.Max(settings.segmentLength, 0.001f)) + settings.diameter;
        }

        /// <summary>向き指定の端で、まっすぐに保つ長さ（セグメント長の整数倍）</summary>
        private static float PlugLength(CableSettings settings, bool isStart, float segLen)
        {
            float length = PLUG_LENGTH_DIAMETERS * settings.diameter;
            CableConnectorType connector = settings.ResolvedConnector(isStart);
            if (connector != CableConnectorType.None)
            {
                float seat = settings.ConnectorSeatLength(isStart);
                length = Mathf.Max(length, seat + settings.diameter);
                // L字は、角まで（seat）と、腕の長さと、ケーブルの太さぶんまっすぐにする
                if (CableConnectorBuilder.IsLShaped(connector))
                {
                    float arm = CableConnectorBuilder.GetLArmLength(connector, settings.connectorScale, settings.WireRadius);
                    length = Mathf.Max(length, seat + arm + settings.diameter);
                }
            }
            return Mathf.Max(1, Mathf.CeilToInt(length / segLen - 1e-4f)) * segLen;
        }

        /// <summary>全長とセグメント数を各区間へ配る</summary>
        private static void AllocateLength(List<Span> spans, float cableLength, float segLen, ref int totalSegments)
        {
            float rigidTotal = 0f;
            int rigidSegments = 0;
            float straightTotal = 0f;
            foreach (var sp in spans)
            {
                sp.straightLength = Vector3.Distance(sp.a, sp.b);
                if (sp.taut)
                {
                    // 留めた点と点の間は、粒子の数が決まっている。長さの配分では動かない区間と同じに数える
                    sp.length = sp.segments * segLen;
                    rigidTotal += sp.length;
                    rigidSegments += sp.segments;
                }
                else if (sp.rigid)
                {
                    sp.length = sp.fixedPath != null ? CableMath.PolylineLength(sp.fixedPath) : sp.straightLength;
                    sp.segments = Mathf.Max(1, Mathf.RoundToInt(sp.length / segLen));
                    rigidTotal += sp.length;
                    rigidSegments += sp.segments;
                }
                else
                {
                    straightTotal += sp.straightLength;
                }
            }

            float available = Mathf.Max(cableLength - rigidTotal, 0f);

            // ガイド点を通る経路。長さが足りなければガイドを無視して直線にする
            float baseTotal = 0f;
            foreach (var sp in spans)
            {
                if (sp.rigid || sp.taut) continue;
                sp.basePath = BuildBasePath(sp, segLen, true);
                sp.baseLength = CableMath.PolylineLength(sp.basePath);
                baseTotal += sp.baseLength;
            }
            if (baseTotal > available)
            {
                baseTotal = 0f;
                foreach (var sp in spans)
                {
                    if (sp.rigid || sp.taut) continue;
                    sp.basePath = BuildBasePath(sp, segLen, false);
                    sp.baseLength = sp.straightLength;
                    baseTotal += sp.baseLength;
                }
            }

            // 余長は基準長に比例して配る（長さ 0 の区間にも少しは配る）
            float excess = Mathf.Max(available - baseTotal, 0f);
            float weightTotal = 0f;
            int flexCount = 0;
            foreach (var sp in spans)
            {
                if (sp.rigid || sp.taut) continue;
                weightTotal += sp.baseLength + 0.05f;
                flexCount++;
            }
            foreach (var sp in spans)
            {
                if (sp.rigid || sp.taut) continue;
                sp.length = sp.baseLength + excess * (sp.baseLength + 0.05f) / weightTotal;
            }

            // セグメント数は端数を持ち越しながら配り、合計を合わせる
            int flexSegments = Mathf.Max(totalSegments - rigidSegments, flexCount * 2);
            float flexLength = 0f;
            foreach (var sp in spans) if (!sp.rigid && !sp.taut) flexLength += sp.length;
            float carry = 0f;
            int assigned = 0;
            int seen = 0;
            foreach (var sp in spans)
            {
                if (sp.rigid || sp.taut) continue;
                seen++;
                if (seen == flexCount)
                {
                    sp.segments = Mathf.Max(2, flexSegments - assigned);
                }
                else
                {
                    float exact = flexLength > 1e-6f ? flexSegments * sp.length / flexLength + carry : 2f;
                    sp.segments = Mathf.Max(2, Mathf.RoundToInt(exact));
                    carry = exact - sp.segments;
                    assigned += sp.segments;
                }
            }
            totalSegments = rigidSegments;
            foreach (var sp in spans) if (!sp.rigid && !sp.taut) totalSegments += sp.segments;
        }

        /// <summary>区間の基準経路（ガイド点があればなめらかにつなぐ）</summary>
        private static List<Vector3> BuildBasePath(Span sp, float segLen, bool useGuides)
        {
            var path = new List<Vector3>();
            if (!useGuides || sp.guides.Count == 0)
            {
                path.Add(sp.a);
                path.Add(sp.b);
                return path;
            }
            var keys = new List<Vector3>(sp.guides.Count + 2);
            keys.Add(sp.a);
            keys.AddRange(sp.guides);
            keys.Add(sp.b);
            for (int i = 0; i < keys.Count - 1; i++)
            {
                Vector3 p0 = i > 0 ? keys[i - 1] : keys[i] * 2f - keys[i + 1];
                Vector3 p1 = keys[i];
                Vector3 p2 = keys[i + 1];
                Vector3 p3 = i + 2 < keys.Count ? keys[i + 2] : keys[i + 1] * 2f - keys[i];
                int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(p1, p2) / Mathf.Max(segLen, 0.005f)), 2, 200);
                for (int s = 0; s < steps; s++)
                {
                    path.Add(CatmullRom(p0, p1, p2, p3, s / (float)steps));
                }
            }
            path.Add(sp.b);
            return path;
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        private static Vector3[] GenerateRigidSpan(Span sp)
        {
            if (sp.fixedPath != null) return CableMath.ResampleUniform(sp.fixedPath, sp.segments + 1);
            var pts = new Vector3[sp.segments + 1];
            for (int i = 0; i <= sp.segments; i++) pts[i] = Vector3.Lerp(sp.a, sp.b, i / (float)sp.segments);
            return pts;
        }

        /// <summary>留めた点と点の間。留めた向きをなめらかにつなぎ、余りのぶんだけ弓なりにふくらませる（蛇行は使わない）</summary>
        private static Vector3[] GenerateTautSpan(Span sp)
        {
            List<Vector3> line = sp.tautLine ?? CableFasten.Curve(sp.a, sp.tautDirA, sp.b, sp.tautDirB);
            Vector3[] pts = CableMath.ResampleUniform(CableFasten.Bow(line, sp.sag, sp.length), sp.segments + 1);
            pts[0] = sp.a;
            pts[sp.segments] = sp.b;
            return pts;
        }

        /// <summary>
        /// 宙に張った形（a〜b の直線を、長さに合うよう下へふくらませる）。床をたどると長さが足りない区間に使う。
        /// ふくらませた所が床や机より下へ出たら、その面の上に乗せる（余った長さは、なじませると面の上に広がる）
        /// </summary>
        private static Vector3[] GenerateHangingSpan(Span sp, GroundSampler ground, float radius)
        {
            var line = new List<Vector3>(33);
            for (int i = 0; i <= 32; i++) line.Add(Vector3.Lerp(sp.a, sp.b, i / 32f));
            List<Vector3> bowed = CableFasten.Bow(line, CableFasten.HangDirection(sp.a, sp.b), sp.length);
            if (ground != null && !ReferenceEquals(bowed, line))
            {
                for (int i = 1; i < bowed.Count - 1; i++)
                {
                    // 直線の高さから下を見る（直線より上にある机の天板などには乗せない）
                    float g;
                    if (ground(bowed[i], line[i].y + STEP_UP + radius, out g) && g + radius > bowed[i].y)
                    {
                        Vector3 p = bowed[i];
                        p.y = g + radius;
                        bowed[i] = p;
                    }
                }
            }
            Vector3[] pts = CableMath.ResampleUniform(bowed, sp.segments + 1);
            pts[0] = sp.a;
            pts[sp.segments] = sp.b;
            return pts;
        }

        // ---------- 区間の形状 ----------

        /// <summary>
        /// 固定点から固定点までの 1 区間を作る。
        /// 上から見た形（水平面の曲線）を先に作り、面の高さをたどって立体にする。
        /// 机から床へ落ちるような高さの変化で長さを使うぶんは、水平の長さを減らして合わせる。
        /// </summary>
        private static Vector3[] GenerateSpan(Span sp, CableSettings s, int seed, GroundSampler ground, float radius, ObstacleTest inside)
        {
            Vector3[] points = GenerateSpanFree(sp, s, seed, ground, radius, inside);
            if (sp.wallNormal == Vector3.zero) return points;
            // 壁に留めた点から床へ下りる区間：うねりが壁の奥へ出ると、なじませても壁の中に残る。壁の面まで戻す
            // （壁のすぐ下の床に端を置いたとき、下りる所がまるごと壁の中にできていた）
            for (int i = 1; i < points.Length - 1; i++)
            {
                float behind = Vector3.Dot(points[i] - sp.wallPoint, sp.wallNormal);
                if (behind < 0f) points[i] -= sp.wallNormal * behind;
            }
            return points;
        }

        private static Vector3[] GenerateSpanFree(Span sp, CableSettings s, int seed, GroundSampler ground, float radius, ObstacleTest inside)
        {
            float error;
            Vector3[] result = GenerateSpanOnce(sp, s, seed, false, ground, radius, out error);
            // 机の上の機材のような、面に載った背の高い物：面の高さをたどるだけでは、うねりが物の中を通ってしまう
            // （なじませると、物と面のすき間に挟まって面の中に残る）。物の中を通る形になったときだけ、
            // うねりを反対側へ向けた形や別の形を試して、物の中を通る点がいちばん少ないものを使う
            if (inside != null && ground != null && sp.outward == Vector3.zero)
            {
                int blocked = CountInside(result, sp, inside);
                if (blocked > 0)
                {
                    for (int k = 1; k <= RETRY_COUNT * 2 + 1 && blocked > 0; k++)
                    {
                        float e;
                        Vector3[] r = GenerateSpanOnce(sp, s, seed + (k / 2) * 7919, k % 2 == 1, ground, radius, out e);
                        int b = CountInside(r, sp, inside);
                        if (b < blocked)
                        {
                            blocked = b;
                            error = e;
                            result = r;
                        }
                    }
                    // 物を避けた形は、長さが少し合わなくても使う（縁から落ちる形へ選び直すと、また物の中を通ることがある）
                    return result;
                }
            }
            if (sp.outward != Vector3.zero)
            {
                // 沿わせた区間の前後：うねりが元のケーブルの側へ出ると突き抜けるので、裏返した形と比べて、外側へ出るほうを使う
                float mirroredError;
                Vector3[] mirrored = GenerateSpanOnce(sp, s, seed, true, ground, radius, out mirroredError);
                if (Intrusion(mirrored, sp.a, sp.b, sp.outward) < Intrusion(result, sp.a, sp.b, sp.outward)) return mirrored;
                return result;
            }
            if (ground == null || error <= sp.length * RETRY_ERROR) return result;
            // 留めた点に隣り合う区間で、床をたどると長さが合わないとき（壁の高い所に留めた、など）は、宙に張った形にする。
            // あとは「重力でなじませる」に任せる
            if (sp.nearFastener && CableMath.PolylineLength(result, result.Length) > sp.length) return GenerateHangingSpan(sp, ground, radius);
            // 机の縁の近くでは、うねりが縁を越えると床まで落ちて長さが合わず、まっすぐな形しか残らないことがある。
            // うねりを反対側へ向けた形や、別の形をいくつか試して、長さがいちばん合うものを使う（合っているときは試さないので、今までの形は変わらない）
            for (int k = 1; k <= RETRY_COUNT * 2 + 1 && error > sp.length * RETRY_ERROR; k++)
            {
                float e;
                Vector3[] r = GenerateSpanOnce(sp, s, seed + (k / 2) * 7919, k % 2 == 1, ground, radius, out e);
                if (e < error)
                {
                    error = e;
                    result = r;
                }
            }
            return result;
        }

        // 端から、この長さまでは物の中でも数えない（端子は機材の面に挿さっているのが正しい）
        private const float INSIDE_END_MARGIN = 0.03f;

        /// <summary>物の中にある点の数。区間の両端の近くは数えない</summary>
        private static int CountInside(Vector3[] points, Span sp, ObstacleTest inside)
        {
            int count = 0;
            for (int i = 1; i < points.Length - 1; i++)
            {
                if ((points[i] - sp.a).sqrMagnitude < INSIDE_END_MARGIN * INSIDE_END_MARGIN) continue;
                if ((points[i] - sp.b).sqrMagnitude < INSIDE_END_MARGIN * INSIDE_END_MARGIN) continue;
                if (inside(points[i])) count++;
            }
            return count;
        }

        /// <summary>a〜b の線から、outward の反対側へいちばん出た量 (m)。0 なら反対側へ出ていない</summary>
        private static float Intrusion(Vector3[] points, Vector3 a, Vector3 b, Vector3 outward)
        {
            float worst = 0f;
            foreach (Vector3 p in points)
            {
                float t;
                Vector3 onLine = CableMath.ClosestPointOnSegment(p, a, b, out t);
                worst = Mathf.Max(worst, -Vector3.Dot(p - onLine, outward));
            }
            return worst;
        }

        // 長さのずれがこの割合を超えたら、別の形を試す
        private const float RETRY_ERROR = 0.04f;
        private const int RETRY_COUNT = 6;

        /// <param name="mirror">上から見た形を、経由点を結ぶ線で裏返す（うねりが反対側へ出る）</param>
        /// <param name="lengthError">できた形の長さと、区間の長さの差 (m)</param>
        private static Vector3[] GenerateSpanOnce(Span sp, CableSettings s, int seed, bool mirror, GroundSampler ground, float radius, out float lengthError)
        {
            int n = sp.segments;
            float segLen = sp.length / n;
            float minBendRadius = s.MinBendRadius;

            // 経由する点（始点・ガイド・終点）
            var keys = new List<Vector3>();
            keys.Add(sp.a);
            if (sp.basePath != null && sp.basePath.Count > 2) keys.AddRange(sp.guides);
            keys.Add(sp.b);
            int parts = keys.Count - 1;

            // 区間の長さを、経由点の間隔に比例して配る
            var partLength = new float[parts];
            var planned = new float[parts];
            var chord2D = new float[parts];
            float weightTotal = 0f;
            for (int j = 0; j < parts; j++) weightTotal += Vector3.Distance(keys[j], keys[j + 1]) + 0.02f;
            for (int j = 0; j < parts; j++)
            {
                partLength[j] = sp.length * (Vector3.Distance(keys[j], keys[j + 1]) + 0.02f) / weightTotal;
                chord2D[j] = Vector2.Distance(ToXZ(keys[j]), ToXZ(keys[j + 1]));
                // 経由点の高さの差は、まっすぐ落ちるぶんとして先に引いておく
                planned[j] = Mathf.Max(partLength[j] - Mathf.Abs(keys[j + 1].y - keys[j].y), chord2D[j]);
            }

            var dense = new List<Vector3>();
            var best = new List<Vector3>();
            var measured = new float[parts];
            var partEnd = new int[parts];
            float bestError = float.PositiveInfinity;
            for (int pass = 0; pass < 12; pass++)
            {
                dense.Clear();
                dense.Add(sp.a);
                float currentY = sp.a.y;
                for (int j = 0; j < parts; j++)
                {
                    int m = Mathf.Max(8, Mathf.CeilToInt(planned[j] / (segLen * 0.5f)));
                    Vector2[] curve = BuildCurve2D(ToXZ(keys[j]), ToXZ(keys[j + 1]), planned[j], m, s, seed + j * 15485863, minBendRadius);
                    if (mirror) Mirror(curve, ToXZ(keys[j]), ToXZ(keys[j + 1]));
                    bool rising = keys[j + 1].y > keys[j].y + 1e-4f;
                    for (int i = 1; i <= m; i++)
                    {
                        Vector3 p;
                        if (i == m && j == parts - 1)
                        {
                            p = sp.b; // 区間の終わりは固定点そのもの
                        }
                        else
                        {
                            float lerpY = Mathf.Lerp(keys[j].y, keys[j + 1].y, i / (float)m);
                            p = new Vector3(curve[i].x, lerpY, curve[i].y);
                            if (ground != null)
                            {
                                // 今いる面の少し上から真下を見る。机の上では机、縁を越えたら床に落ちる。
                                // 次の経由点が高いときだけ、そこへ向けて見上げる高さを上げる（段の上へ登れるように）。
                                float fromY = currentY + STEP_UP + radius;
                                if (rising) fromY = Mathf.Max(fromY, lerpY + STEP_UP + radius);
                                float g;
                                if (ground(p, fromY, out g)) p.y = g + radius;
                                // 登る先が机の天板のように下の空いた面だと、上の見方では机の下へ潜り込み、あとで天板を下から突き抜ける。
                                // 行き先の高さから見て高い面があり、手前の点の真上が空いていれば、その縁で登る。
                                if (rising)
                                {
                                    float top = keys[j + 1].y + STEP_UP + radius;
                                    float high;
                                    if (top > fromY && ground(p, top, out high) && high + radius > p.y + STEP_UP
                                        && IsOpenAbove(ground, dense[dense.Count - 1], top, radius))
                                    {
                                        p.y = high + radius;
                                    }
                                }
                            }
                        }
                        dense.Add(p);
                        currentY = p.y;
                    }
                    partEnd[j] = dense.Count - 1;
                }

                // 段差を真下に落ちるのではなく、硬さに応じた弧で越えるようにする
                if (ground != null) RoundHeights(dense, s.DropRadius);
                for (int j = 0; j < parts; j++)
                {
                    float length3D = 0f;
                    for (int i = (j == 0 ? 0 : partEnd[j - 1]) + 1; i <= partEnd[j]; i++)
                    {
                        length3D += Vector3.Distance(dense[i - 1], dense[i]);
                    }
                    measured[j] = length3D;
                }

                // 長さは区間全体で合わせる（どの経由点の間で机から落ちても合うように）
                float measuredTotal = 0f;
                for (int j = 0; j < parts; j++) measuredTotal += measured[j];
                float shortage = sp.length - measuredTotal;
                float error = Mathf.Abs(shortage);
                if (error < bestError)
                {
                    bestError = error;
                    best.Clear();
                    best.AddRange(dense);
                }
                if (error <= sp.length * 0.003f) break;

                // 高さの変化に使ったぶんだけ、水平の長さを増減する。
                // 減らすときは余裕（経由点間の直線より長いぶん）のある所から、増やすときは長さの配分に比例して配る。
                // 形が変わると落ちる場所も変わるので、控えめに近づける。
                float weightSum = 0f;
                for (int j = 0; j < parts; j++)
                {
                    weightSum += shortage < 0f ? Mathf.Max(planned[j] - chord2D[j], 0f) : partLength[j];
                }
                if (weightSum < 1e-6f) break; // これ以上は縮められない（ケーブルは張った状態になる）
                for (int j = 0; j < parts; j++)
                {
                    float weight = shortage < 0f ? Mathf.Max(planned[j] - chord2D[j], 0f) : partLength[j];
                    planned[j] = Mathf.Max(planned[j] + shortage * 0.8f * weight / weightSum, chord2D[j]);
                }
            }

            lengthError = bestError;
            Vector3[] result = CableMath.ResampleUniform(best, n + 1);
            result[0] = sp.a;
            result[n] = sp.b;
            SmoothKinks(result, minBendRadius);
            return result;
        }

        /// <summary>点の並びを、a と b を結ぶ線で裏返す</summary>
        private static void Mirror(Vector2[] points, Vector2 a, Vector2 b)
        {
            Vector2 along = b - a;
            if (along.sqrMagnitude < 1e-10f) return;
            along.Normalize();
            for (int i = 0; i < points.Length; i++)
            {
                Vector2 d = points[i] - a;
                points[i] = a + along * (2f * Vector2.Dot(d, along)) - d;
            }
        }

        /// <summary>点 p の真上（高さ top まで）に、何も無いか。すでに机の下にいるときは false</summary>
        private static bool IsOpenAbove(GroundSampler ground, Vector3 p, float top, float radius)
        {
            float g;
            if (!ground(p, top, out g)) return true;
            return g + radius <= p.y + STEP_UP;
        }

        /// <summary>
        /// 経路の高さを、半径 radius の円が転がれる形にならす（横軸は水平に進んだ距離）。
        /// 机の縁のような出っ張った角は、縁から先へ弧を描いて降りる。床との角のようなへこんだ角は、弧でつなぐ。
        /// 元の高さより下がることはない。両端の点は動かさない。
        /// </summary>
        private static void RoundHeights(List<Vector3> pts, float radius)
        {
            int n = pts.Count;
            if (n < 3 || radius <= 1e-4f) return;
            var u = new float[n];
            var original = new float[n];
            bool stepped = false;
            for (int i = 0; i < n; i++)
            {
                original[i] = pts[i].y;
                if (i == 0) continue;
                u[i] = u[i - 1] + Vector2.Distance(ToXZ(pts[i - 1]), ToXZ(pts[i]));
                if (Mathf.Abs(pts[i].y - pts[i - 1].y) > 1e-4f) stepped = true;
            }
            if (!stepped) return; // 平らな面の上だけなら何もしない

            // 出っ張った角を丸める: 円を上に載せて転がしたときの上端 − 半径
            float[] rounded = Roll(original, u, radius, true);
            for (int i = 0; i < n; i++) rounded[i] -= radius;
            // へこんだ角を丸める: もう一度上を転がしてから、下から同じ円で押し戻す
            float[] closed = Roll(Roll(rounded, u, radius, true), u, radius, false);
            for (int i = 1; i < n - 1; i++)
            {
                Vector3 p = pts[i];
                p.y = Mathf.Max(closed[i], original[i]);
                pts[i] = p;
            }
        }

        /// <summary>半径 radius の円を、高さの列の上（up）または下に沿わせたときの、円の反対側の端の高さ</summary>
        private static float[] Roll(float[] height, float[] u, float radius, bool up)
        {
            int n = height.Length;
            var result = new float[n];
            int from = 0;
            for (int i = 0; i < n; i++)
            {
                while (u[i] - u[from] > radius) from++;
                float best = height[i] + (up ? radius : -radius);
                for (int j = from; j < n && u[j] - u[i] <= radius; j++)
                {
                    float t = u[j] - u[i];
                    float arc = Mathf.Sqrt(Mathf.Max(radius * radius - t * t, 0f));
                    float value = up ? height[j] + arc : height[j] - arc;
                    if (up ? value > best : value < best) best = value;
                }
                result[i] = best;
            }
            return result;
        }

        private static Vector2 ToXZ(Vector3 v)
        {
            return new Vector2(v.x, v.z);
        }

        /// <summary>
        /// 上から見て minRadius よりきつく曲がっている所を、水平方向にだけならす（経由点のつなぎ目の折れを取る）。
        /// 高さは変えず、真上・真下に並ぶ点は動かさないので、机の縁から落ちる角はそのまま残る。
        /// </summary>
        private static void SmoothKinks(Vector3[] pts, float minRadius)
        {
            int last = pts.Length - 1;
            for (int iteration = 0; iteration < KINK_SMOOTH_ITERATIONS; iteration++)
            {
                bool any = false;
                for (int i = 1; i < last; i++)
                {
                    Vector2 a = ToXZ(pts[i - 1]);
                    Vector2 b = ToXZ(pts[i]);
                    Vector2 c = ToXZ(pts[i + 1]);
                    float ab = (b - a).magnitude;
                    float bc = (c - b).magnitude;
                    float ca = (a - c).magnitude;
                    // 高さ方向へ進んでいる所（水平にはほとんど動いていない）は対象外
                    if (ab < 1e-4f || bc < 1e-4f) continue;
                    float area2 = Mathf.Abs((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
                    if (area2 < 1e-12f) continue;
                    float circumRadius = ab * bc * ca / (2f * area2);
                    // 曲げ半径ぎりぎりの円弧まで触ると細かく波打つので、はっきり折れている所だけを対象にする
                    if (circumRadius >= minRadius * 0.7f) continue;
                    Vector2 moved = Vector2.Lerp(b, (a + c) * 0.5f, 0.5f);
                    pts[i].x = moved.x;
                    pts[i].z = moved.y;
                    any = true;
                }
                if (!any) break;
            }
        }

        /// <summary>
        /// 水平面上で、a から b まで長さ length ちょうどの曲線を作る（m+1 点）。
        /// 一定の速さで進みながら向きを変える線を引き、「蛇行の効き具合」だけを調整して終点にぴったり届かせる。
        /// 常に同じ速さで進むので尖った折り返しができず、向きの変わる速さに上限があるので曲げ半径も保たれる。
        /// </summary>
        private static Vector2[] BuildCurve2D(Vector2 a, Vector2 b, float length, int m, CableSettings s, int seed, float minBendRadius)
        {
            var points = new Vector2[m + 1];
            float chord = Vector2.Distance(a, b);
            float excess = length - chord;
            if (excess <= length * 1e-4f || m < 4)
            {
                for (int i = 0; i <= m; i++) points[i] = Vector2.Lerp(a, b, i / (float)m);
                return points;
            }

            float ds = length / m;
            // 蛇行・巻き癖・ループの曲がりが重なっても、これより小さく巻かない
            float loopRadius = s.EffectiveLoopRadius;
            float meanderWavelength = s.EffectiveMeanderWavelength;
            float turnRadius = Mathf.Max(minBendRadius, loopRadius * 0.55f);
            float maxTurn = ds / Mathf.Max(turnRadius, 1e-4f);
            float wavelength = meanderWavelength;
            // うねり 1 つが最小の曲げ半径で曲がりきれる長さより短くはしない
            float minWavelength = Mathf.Min(meanderWavelength, Mathf.Max(minBendRadius * 15f, meanderWavelength * 0.4f));
            float curlRadius = Mathf.Max(loopRadius * 1.2f, minBendRadius);
            float curlFlip = curlRadius * 2f * Mathf.PI * 1.5f;
            float meanArc = 2f * Mathf.PI * loopRadius;
            int loopCount = Mathf.Min(Mathf.FloorToInt(s.loopAmount * excess / Mathf.Max(meanArc, 1e-4f) + CableNoise.Hash01(0, seed + 17)), MAX_LOOPS);
            float curlScale = 1f;
            // 蛇行をどこまで強くしてよいか。足りないぶんはループで吸収する
            float gainMax = 0.25f + 1.35f * s.meanderStrength;
            bool loopsReduced = false;

            var meander = new float[m];
            var fixedAngle = new float[m];
            var work = new Vector2[m + 1];
            float bestScore = float.PositiveInfinity;
            bool haveBest = false;

            for (int attempt = 0; attempt < 14; attempt++)
            {
                // ループの位置を先に決める。1 か所に巻くときは、巻いている区間で蛇行と巻き癖を止める
                // （足すと円がずれながら並び、巻いた束にならない）
                List<Loop> loops = s.gatherLoops
                    ? BuildCoil(loopCount, length, loopRadius, s.diameter, seed)
                    : BuildLoops(loopCount, length, loopRadius, seed);
                bool coiled = s.gatherLoops && loops.Count > 0;
                float coilStart = coiled ? loops[0].start : 0f;
                float coilEnd = coiled ? loops[0].start + loops[0].arc : 0f;
                float coilMargin = loopRadius;

                // 蛇行（効き具合を掛ける成分）。
                // うねりの細かさと振れ幅を場所ごとにゆっくり変えて、同じ幅の S 字が並ぶのを避ける。
                float phase = 0f;
                for (int i = 0; i < m; i++)
                {
                    float sp = (i + 0.5f) * ds;
                    float stretch = 1f + 0.45f * CableNoise.Noise1D(sp / (meanderWavelength * 3.1f), seed + 7);
                    float swing = 0.55f + 0.75f * (0.5f + 0.5f * CableNoise.Noise1D(sp / (meanderWavelength * 2.3f), seed + 13));
                    phase += ds / (wavelength * stretch);
                    meander[i] = MEANDER_MAX_ANGLE * swing * CableNoise.Fbm1D(phase, seed, 2, 2f, 0.5f);
                    if (coiled) meander[i] *= OutsideCoil(sp, coilStart, coilEnd, coilMargin);
                }
                // 巻き癖とループ（そのまま足す成分）
                float curlAngle = 0f;
                for (int i = 0; i < m; i++)
                {
                    float sp = (i + 0.5f) * ds;
                    float side = Mathf.Clamp(2.5f * CableNoise.Noise1D(sp / curlFlip, seed + 101), -1f, 1f);
                    float vary = 0.6f + 0.8f * (0.5f + 0.5f * CableNoise.Noise1D(sp / (curlRadius * 3f), seed + 211));
                    float curlStep = curlScale * s.curlStrength / curlRadius * side * vary * ds;
                    if (coiled) curlStep *= OutsideCoil(sp, coilStart, coilEnd, coilMargin);
                    curlAngle += curlStep;
                    float angle = curlAngle;
                    for (int j = 0; j < loops.Count; j++)
                    {
                        Loop lp = loops[j];
                        if (lp.growth > 0f)
                        {
                            // 外へ広がる渦。進んだ長さ t に対して、回った角度は (sqrt(r^2 + 2ct) - r) / c
                            float t = Mathf.Clamp(sp - lp.start, 0f, lp.arc);
                            angle += lp.sign * (Mathf.Sqrt(lp.radius * lp.radius + 2f * lp.growth * t) - lp.radius) / lp.growth;
                            continue;
                        }
                        float u = Mathf.Clamp01((sp - lp.start) / lp.arc);
                        // 等速の円と、出入りがゆるい円を混ぜて、きれいな円になりすぎないようにする
                        angle += lp.sign * 2f * Mathf.PI * Mathf.Lerp(u, CableMath.Smooth01(u), lp.shape);
                    }
                    fixedAngle[i] = angle;
                }

                // 蛇行なしでも終点に届かない: ループと巻き癖で余長を使いすぎている
                if (Integrate(0f, meander, fixedAngle, ds, maxTurn, null).magnitude < chord)
                {
                    if (loopCount > 0) loopCount--;
                    else curlScale *= 0.6f;
                    loopsReduced = true;
                    continue;
                }

                // 蛇行を強めていき、始点と終点の距離がちょうど合うところを探す
                const float GAIN_STEP = 0.04f;
                float lo = 0f;
                float hi = 0f;
                bool found = false;
                for (float gain = GAIN_STEP; gain <= gainMax + 1e-4f; gain += GAIN_STEP)
                {
                    if (Integrate(gain, meander, fixedAngle, ds, maxTurn, null).magnitude <= chord)
                    {
                        hi = gain;
                        found = true;
                        break;
                    }
                    lo = gain;
                }
                if (!found)
                {
                    // 蛇行だけでは余長を使い切れない: ループを足す（減らした直後なら蛇行の上限を上げる）
                    if (!loopsReduced && loopCount < MAX_LOOPS && (loopCount + 1) * meanArc < length * 0.85f) loopCount++;
                    else gainMax *= 1.35f;
                    continue;
                }
                for (int it = 0; it < 22; it++)
                {
                    float mid = (lo + hi) * 0.5f;
                    if (Integrate(mid, meander, fixedAngle, ds, maxTurn, null).magnitude <= chord) hi = mid;
                    else lo = mid;
                }

                // 終点の向きへ回して置く
                Vector2 end = Integrate(hi, meander, fixedAngle, ds, maxTurn, work);
                float rotation = chord > 1e-5f && end.sqrMagnitude > 1e-10f
                    ? Mathf.Atan2(b.y - a.y, b.x - a.x) - Mathf.Atan2(end.y, end.x)
                    : 0f;
                float cos = Mathf.Cos(rotation);
                float sin = Mathf.Sin(rotation);
                float lateral = 0f;
                for (int i = 0; i <= m; i++)
                {
                    Vector2 v = work[i];
                    work[i] = a + new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
                }
                // わずかに残る終点のずれは全体に配る
                Vector2 residual = b - work[m];
                for (int i = 0; i <= m; i++)
                {
                    work[i] += residual * (i / (float)m);
                    lateral = Mathf.Max(lateral, DistanceToSegment(work[i], a, b));
                }

                float score = Mathf.Max(0f, lateral - s.spreadWidth);
                if (score < bestScore)
                {
                    bestScore = score;
                    System.Array.Copy(work, points, m + 1);
                    haveBest = true;
                }
                if (score <= 0f) break;
                // 広がる範囲に収まらない: うねりを細かくしてやり直す。
                // 細かくしすぎると粒子の間隔で波打つので下限を設け、そこから先はループを増やして余長を吸収する。
                if (wavelength > minWavelength)
                {
                    wavelength = Mathf.Max(wavelength * 0.78f, minWavelength);
                }
                else if (!loopsReduced && loopCount < MAX_LOOPS && (loopCount + 1) * meanArc < length * 0.85f)
                {
                    loopCount++;
                }
                else
                {
                    break;
                }
            }

            if (!haveBest)
            {
                for (int i = 0; i <= m; i++) points[i] = Vector2.Lerp(a, b, i / (float)m);
            }
            return points;
        }

        /// <summary>向きを積分して線を引く。戻り値は終点（始点は原点）。output があれば途中の点も入れる。</summary>
        private static Vector2 Integrate(float gain, float[] meander, float[] fixedAngle, float ds, float maxTurn, Vector2[] output)
        {
            int m = meander.Length;
            Vector2 pos = Vector2.zero;
            float previous = 0f;
            if (output != null) output[0] = pos;
            for (int i = 0; i < m; i++)
            {
                float angle = gain * meander[i] + fixedAngle[i];
                // 向きの変わる速さに上限を付ける（最小の曲げ半径より鋭く曲がらない）
                if (i > 0) angle = previous + Mathf.Clamp(angle - previous, -maxTurn, maxTurn);
                previous = angle;
                pos.x += Mathf.Cos(angle) * ds;
                pos.y += Mathf.Sin(angle) * ds;
                if (output != null) output[i + 1] = pos;
            }
            return pos;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lengthSq = ab.sqrMagnitude;
            float t = lengthSq > 1e-12f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lengthSq) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>ループの位置と大きさを決める（同じ種と個数なら同じ結果）</summary>
        private static List<Loop> BuildLoops(int loopCount, float length, float loopRadius, int seed)
        {
            var loops = new List<Loop>(loopCount);
            if (loopCount <= 0) return loops;
            float usable = length * 0.9f;
            float slot = usable / loopCount;
            for (int j = 0; j < loopCount; j++)
            {
                float r = loopRadius * (0.7f + 0.7f * CableNoise.Hash01(j * 4 + 1, seed + 31));
                float arc = Mathf.Min(2f * Mathf.PI * r, slot);
                loops.Add(new Loop
                {
                    start = length * 0.05f + slot * j + (slot - arc) * CableNoise.Hash01(j * 4 + 2, seed + 31),
                    arc = arc,
                    sign = CableNoise.Hash01(j * 4 + 3, seed + 31) < 0.5f ? -1f : 1f,
                    shape = CableNoise.Hash01(j * 4 + 4, seed + 31),
                });
            }
            return loops;
        }

        /// <summary>巻いている区間の中で 0、margin より外で 1 になる重み（境目はなめらか）</summary>
        private static float OutsideCoil(float sp, float coilStart, float coilEnd, float margin)
        {
            float outside = Mathf.Max(coilStart - sp, sp - coilEnd);
            return CableMath.Smooth01(Mathf.Clamp01(outside / Mathf.Max(margin, 1e-4f)));
        }

        /// <summary>
        /// ループを 1 か所に、同じ向きで巻く（同じ種と巻き数なら同じ結果）。
        /// 同じ円を何度もなぞると線が重なるので、1 巻きごとに少し外へ広がる渦にする。
        /// </summary>
        private static List<Loop> BuildCoil(int turns, float length, float loopRadius, float diameter, int seed)
        {
            var loops = new List<Loop>(1);
            float usable = length * 0.9f;
            float growth = diameter * COIL_PITCH / (2f * Mathf.PI);
            float arc = 0f;
            for (; turns > 0; turns--)
            {
                float theta = 2f * Mathf.PI * turns;
                arc = loopRadius * theta + growth * theta * theta * 0.5f;
                if (arc <= usable) break;
            }
            if (turns <= 0) return loops;
            loops.Add(new Loop
            {
                start = length * 0.05f + (usable - arc) * CableNoise.Hash01(2, seed + 31),
                arc = arc,
                sign = CableNoise.Hash01(3, seed + 31) < 0.5f ? -1f : 1f,
                radius = loopRadius,
                growth = growth,
            });
            return loops;
        }

        // ---------- 交差の持ち上げ ----------

        /// <summary>
        /// 上から見て交差している箇所で、あとから通る側を直径ぶん持ち上げる。
        /// これで「一方がもう一方の上に乗る」状態からシミュレーションを始められる。
        /// </summary>
        private static void LiftCrossings(Vector3[] pos, bool[] pinned, float diameter, float segLen)
        {
            int count = pos.Length;
            int skip = Mathf.Max(3, Mathf.CeilToInt(3f * diameter / segLen));
            int half = Mathf.Max(3, Mathf.CeilToInt(12f * diameter / segLen));
            for (int j = skip + 1; j < count - 1; j++)
            {
                Vector3 b1 = pos[j];
                Vector3 b2 = pos[j + 1];
                float bMinX = Mathf.Min(b1.x, b2.x), bMaxX = Mathf.Max(b1.x, b2.x);
                float bMinZ = Mathf.Min(b1.z, b2.z), bMaxZ = Mathf.Max(b1.z, b2.z);
                for (int i = 0; i < j - skip; i++)
                {
                    Vector3 a1 = pos[i];
                    Vector3 a2 = pos[i + 1];
                    if (Mathf.Max(a1.x, a2.x) < bMinX || Mathf.Min(a1.x, a2.x) > bMaxX) continue;
                    if (Mathf.Max(a1.z, a2.z) < bMinZ || Mathf.Min(a1.z, a2.z) > bMaxZ) continue;
                    float ta, tb;
                    if (!CableMath.SegmentsIntersectXZ(a1, a2, b1, b2, out ta, out tb)) continue;
                    float ya = Mathf.Lerp(a1.y, a2.y, ta);
                    float yb = Mathf.Lerp(pos[j].y, pos[j + 1].y, tb);
                    float gap = yb - ya;
                    if (Mathf.Abs(gap) >= diameter * 1.05f) continue; // すでに上下に離れている
                    float lift = diameter * 1.08f - gap;
                    float center = j + tb;
                    for (int k = j - half; k <= j + 1 + half; k++)
                    {
                        if (k <= 0 || k >= count - 1 || pinned[k]) continue;
                        float d = Mathf.Abs(k - center) / (half + 1f);
                        if (d >= 1f) continue;
                        float w = 0.5f + 0.5f * Mathf.Cos(d * Mathf.PI);
                        pos[k].y += lift * w;
                    }
                    b1 = pos[j];
                    b2 = pos[j + 1];
                }
            }
        }
    }
}
#endif
