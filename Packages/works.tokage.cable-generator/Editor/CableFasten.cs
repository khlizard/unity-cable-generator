#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 留める点（テープやクリップでケーブルを面に留めた所）。
    /// 留めた所は、短いまっすぐな動かない区間になる。留めた点と点の間はほぼ張り、ほかの所はシミュレーションどおりに緩む。
    /// </summary>
    public static class CableFasten
    {
        // 留めた所でまっすぐに保つ長さの下限（直径の何倍か）
        private const float MIN_LENGTH_DIAMETERS = 4f;
        // まっすぐに保つ長さは、隣の点までの距離のこの割合まで（隣の区間と重ならないように）
        private const float NEIGHBOR_LIMIT = 0.4f;
        private const float DEFAULT_TAPE_WIDTH = 0.05f;
        private const int CURVE_STEPS = 32;

        // 自動で足す点は、前の点と面の向きがこれより違えば足さない（度）。床から壁へ移る所など
        public const float SAME_SURFACE_ANGLE = 30f;
        // 折れがこれより大きければ、角として手前と先の 2 つに分ける（度）
        public const float CORNER_ANGLE = 30f;
        // 角で分けた 2 つを、角からどれだけ離すか（最小の曲げ半径の何倍か）
        private const float CORNER_OFFSET_RADII = 1.5f;
        // 面を探すとき、面からどれだけ浮かせた所から見るか (m)
        private const float PROBE_LIFT = 0.05f;

        /// <summary>from から direction へ distance まで見て、面に当たれば、当たった点と法線を返す</summary>
        public delegate bool SurfaceProbe(Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 normal);

        /// <summary>留める点を作る（面の上の点 surfacePoint に、半径ぶん浮かせて置く）</summary>
        public static CableControlPoint Create(Vector3 surfacePoint, Vector3 normal, float radius, CableFastenerType type)
        {
            normal = normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.up;
            return new CableControlPoint
            {
                position = surfacePoint + normal * radius,
                pinned = true,
                surfaceNormal = normal,
                surfacePoint = surfacePoint,
                fastener = type,
            };
        }

        /// <summary>留める点が乗っている面の上の点</summary>
        public static Vector3 SurfacePoint(CableControlPoint cp, float radius)
        {
            return cp.position - Normal(cp) * radius;
        }

        /// <summary>
        /// 前の留める点 previous から、面の上の点 surfacePoint までを留める。返すのは足す点（順に並ぶ。最後がクリックした所）。
        /// 間隔 interval より離れていれば、その間にも等間隔で足す。面が途切れる所、面の向きが違う所には足さない。
        /// previous が留める点でなければ、クリックした所の 1 つだけ
        /// </summary>
        public static List<CableControlPoint> AddAlong(CableControlPoint previous, Vector3 surfacePoint, Vector3 normal, float radius,
            float interval, CableFastenerType type, SurfaceProbe probe)
        {
            var added = new List<CableControlPoint>();
            normal = normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.up;
            if (previous != null && IsValid(previous) && interval > 1e-3f && Vector3.Angle(Normal(previous), normal) <= SAME_SURFACE_ANGLE)
            {
                Vector3 from = SurfacePoint(previous, radius);
                float distance = Vector3.Distance(from, surfacePoint);
                // 間隔より少し長いだけなら足さない（短い区間を作らない）
                int between = Mathf.CeilToInt(distance / interval - 0.25f) - 1;
                Vector3 middleNormal = (Normal(previous) + normal).normalized;
                for (int i = 1; i <= between; i++)
                {
                    Vector3 onLine = Vector3.Lerp(from, surfacePoint, i / (float)(between + 1));
                    Vector3 hit;
                    Vector3 hitNormal;
                    if (probe == null)
                    {
                        added.Add(Create(onLine, middleNormal, radius, type));
                    }
                    else if (probe(onLine + middleNormal * PROBE_LIFT, -middleNormal, PROBE_LIFT * 2f, out hit, out hitNormal)
                             && Vector3.Angle(hitNormal, middleNormal) <= SAME_SURFACE_ANGLE)
                    {
                        added.Add(Create(hit, hitNormal, radius, type));
                    }
                }
            }
            added.Add(Create(surfacePoint, normal, radius, type));
            return added;
        }

        /// <summary>まっすぐ並んだ列とみなす、向きのずれ（度）</summary>
        public const float STRAIGHT_RUN_ANGLE = 3f;
        /// <summary>そろえる向き（まっすぐ・直角、壁では水平・垂直）に、この角度（度）より近ければ、押さなくてもそろえる</summary>
        public const float SNAP_ANGLE = 6f;

        /// <summary>
        /// まっすぐ並んだ留める点の列を、間隔 interval で留め直す（列の両端と、角・面の変わり目・向きを決めた点は残す）。
        /// interval が 0 なら、列の両端だけを残す。変えたら true
        /// </summary>
        public static bool Respace(List<CableControlPoint> cps, CableSettings settings, float interval, SurfaceProbe probe)
        {
            if (cps == null || settings == null) return false;
            float radius = settings.Radius;
            bool changed = false;
            int a = 1;
            while (a < cps.Count - 2)
            {
                if (!IsValid(cps[a]) || !IsValid(cps[a + 1])) { a++; continue; }
                Vector3 start = SurfacePoint(cps[a], radius);
                Vector3 direction = SurfacePoint(cps[a + 1], radius) - start;
                int b = a + 1;
                while (b + 1 < cps.Count - 1 && IsValid(cps[b + 1]) && cps[b].fastenDirection.sqrMagnitude < 1e-8f
                       && cps[b].fastener == cps[a].fastener
                       && Vector3.Angle(Normal(cps[b]), Normal(cps[a])) <= STRAIGHT_RUN_ANGLE * 2f
                       && Vector3.Angle(SurfacePoint(cps[b + 1], radius) - SurfacePoint(cps[b], radius), direction) <= STRAIGHT_RUN_ANGLE)
                {
                    b++;
                }
                CableControlPoint last = cps[b];
                List<CableControlPoint> between = AddAlong(cps[a], SurfacePoint(last, radius), Normal(last), radius, interval, cps[a].fastener, probe);
                between.RemoveAt(between.Count - 1);
                int old = b - a - 1;
                if (old != between.Count)
                {
                    cps.RemoveRange(a + 1, old);
                    cps.InsertRange(a + 1, between);
                    changed = true;
                    b = a + 1 + between.Count;
                }
                a = b;
            }
            return changed;
        }

        /// <summary>
        /// まっすぐ留めた所（a〜b 番の留める点）の長さを length にする。a は動かさず、b と、その先の点（終点は除く）を同じだけずらす。
        /// 間の点は、同じ割合で並べ直す。ずらした先に面が無ければ、何も変えずに false
        /// </summary>
        public static bool SetRunLength(List<CableControlPoint> cps, int a, int b, float length, CableSettings settings, SurfaceProbe probe)
        {
            if (cps == null || settings == null || a < 1 || b <= a || b >= cps.Count - 1 || length < 0.05f) return false;
            float radius = settings.Radius;
            Vector3 start = SurfacePoint(cps[a], radius);
            Vector3 run = SurfacePoint(cps[b], radius) - start;
            float old = run.magnitude;
            if (old < 1e-4f) return false;
            Vector3 delta = run / old * (length - old);
            var moved = new List<CableControlPoint>();
            for (int i = a + 1; i < cps.Count - 1; i++)
            {
                CableControlPoint copy = cps[i].Clone();
                if (!IsValid(copy))
                {
                    if (i > b) copy.position += delta;
                    moved.Add(copy);
                    continue;
                }
                Vector3 normal = Normal(copy);
                Vector3 surface = SurfacePoint(copy, radius);
                Vector3 target = i >= b ? surface + delta : start + (surface - start) * (length / old);
                Vector3 hit;
                Vector3 hitNormal;
                if (probe == null || !probe(target + normal * 0.05f, -normal, 0.1f, out hit, out hitNormal)) return false;
                copy.surfacePoint = hit;
                copy.surfaceNormal = hitNormal;
                copy.position = hit + hitNormal * radius;
                moved.Add(copy);
            }
            for (int i = a + 1; i < cps.Count - 1; i++) cps[i] = moved[i - a - 1];
            return true;
        }

        /// <summary>まっすぐ並んだ留める点の列（始まりと終わりの番号）。長さを見せるのに使う</summary>
        public static List<Vector2Int> StraightRuns(IList<CableControlPoint> cps, float radius)
        {
            var runs = new List<Vector2Int>();
            if (cps == null) return runs;
            int a = 1;
            while (a < cps.Count - 2)
            {
                if (!IsValid(cps[a]) || !IsValid(cps[a + 1])) { a++; continue; }
                Vector3 direction = SurfacePoint(cps[a + 1], radius) - SurfacePoint(cps[a], radius);
                int b = a + 1;
                while (b + 1 < cps.Count - 1 && IsValid(cps[b + 1])
                       && Vector3.Angle(Normal(cps[b]), Normal(cps[a])) <= STRAIGHT_RUN_ANGLE * 2f
                       && Vector3.Angle(SurfacePoint(cps[b + 1], radius) - SurfacePoint(cps[b], radius), direction) <= STRAIGHT_RUN_ANGLE)
                {
                    b++;
                }
                runs.Add(new Vector2Int(a, b));
                a = b;
            }
            return runs;
        }

        /// <summary>
        /// 留めた「区間」。同じ面でまっすぐ続く留める点のひとまとまりで、角と面の変わり目で切れる。
        /// start〜end がこの区間の留める点（制御点の番号）。runStart は、長さを測る始まりの点
        /// （角の点は手前の区間に入るので、次の区間の長さは、その角の点から測る）
        /// </summary>
        public struct Section
        {
            public int start;
            public int end;
            public int runStart;
            public int Count { get { return end - start + 1; } }
        }

        /// <summary>
        /// 留める点を、始点の側から順に区間へ分ける（どの留める点も、どれか 1 つの区間に入る）。
        /// かんたんの画面は、点の番号ではなく「区間 1、2、…」で見せる
        /// </summary>
        public static List<Section> Sections(IList<CableControlPoint> cps, float radius)
        {
            var sections = new List<Section>();
            if (cps == null) return sections;
            List<Vector2Int> runs = StraightRuns(cps, radius);
            int i = 1;
            while (i < cps.Count - 1)
            {
                if (!IsValid(cps[i])) { i++; continue; }
                var section = new Section { start = i, end = i, runStart = i };
                bool found = false;
                // ここから始まるまっすぐな列があれば、その終わりまで
                foreach (Vector2Int run in runs)
                {
                    if (run.x != i) continue;
                    section.end = run.y;
                    found = true;
                    break;
                }
                // 無ければ、手前の区間の終わり（角の点）から続く列の残り
                if (!found)
                {
                    foreach (Vector2Int run in runs)
                    {
                        if (run.x != i - 1 || run.y < i) continue;
                        section.end = run.y;
                        section.runStart = run.x;
                        break;
                    }
                }
                // 面が変わる所では、まっすぐ並んでいても分ける（脚の面と天板の縁の面、縁の面と天板の上は、別の区間）
                for (int k = section.start + 1; k <= section.end; k++)
                {
                    if (SameFace(cps[k - 1], cps[k])) continue;
                    section.end = k - 1;
                    break;
                }
                // 手前の角の点が別の面なら、長さはこの区間の中だけで測る
                if (section.runStart < section.start && !SameFace(cps[section.runStart], cps[section.start])) section.runStart = section.start;
                sections.Add(section);
                i = section.end + 1;
            }
            return sections;
        }

        /// <summary>2 つの留める点が、同じ向きの面にあるか（面の向きが分からない点は、同じとみなす）</summary>
        private static bool SameFace(CableControlPoint a, CableControlPoint b)
        {
            if (a.surfaceNormal.sqrMagnitude < 1e-6f || b.surfaceNormal.sqrMagnitude < 1e-6f) return true;
            return Vector3.Angle(a.surfaceNormal, b.surfaceNormal) <= 30f;
        }

        /// <summary>留める点 index が入っている区間の番号（1 から）。留める点でなければ 0</summary>
        public static int SectionNumber(IList<CableControlPoint> cps, int index, float radius)
        {
            List<Section> sections = Sections(cps, radius);
            for (int k = 0; k < sections.Count; k++)
            {
                if (index >= sections[k].start && index <= sections[k].end) return k + 1;
            }
            return 0;
        }

        /// <summary>
        /// from から target への向きが、そろえる向きに SNAP_ANGLE より近ければ、そろえた点を返す（そろえなければ target のまま）。
        /// </summary>
        public static Vector3 Snap(Vector3 from, Vector3 normal, Vector3 target, Vector3 previousLeg, out bool snapped)
        {
            Vector3 aligned = Align(from, normal, target, previousLeg);
            Vector3 want = Vector3.ProjectOnPlane(target - from, normal);
            snapped = want.sqrMagnitude > 1e-8f && (aligned - from).sqrMagnitude > 1e-8f && Vector3.Angle(aligned - from, want) <= SNAP_ANGLE;
            return snapped ? aligned : target;
        }

        /// <summary>
        /// 留める点 index が、まっすぐ留めてきた列の終わりで、次に留める所 nextSurfacePoint へ大きく折れるなら、
        /// 角の手前と先の 2 つに分ける（間は自然に曲がる）。分けたら true（index が手前、index + 1 が先になる）
        /// </summary>
        public static bool SplitCorner(List<CableControlPoint> cps, int index, Vector3 nextSurfacePoint, Vector3 nextNormal, CableSettings settings)
        {
            if (!IsValid(cps, index) || !IsValid(cps, index - 1)) return false;
            CableControlPoint cp = cps[index];
            Vector3 normal = Normal(cp);
            // 次に留める所が別の面（壁から床へ下ろすなど）でも分ける。先の点は、この面の上を、次の所へ向かう向きに置く
            float radius = settings.Radius;
            Vector3 corner = SurfacePoint(cp, radius);
            Vector3 incoming = Vector3.ProjectOnPlane(cp.position - cps[index - 1].position, normal);
            Vector3 outgoing = Vector3.ProjectOnPlane(nextSurfacePoint - corner, normal);
            if (incoming.sqrMagnitude < 1e-8f || outgoing.sqrMagnitude < 1e-8f) return false;
            if (Vector3.Angle(incoming, outgoing) < CORNER_ANGLE) return false;
            float offset = Mathf.Max(settings.MinBendRadius * CORNER_OFFSET_RADII, FixedLength(cps, index, settings));
            // 前後の区間が短ければ、分けない（分けた点が前後の点を越える）
            // 分けた 2 点の向きは自動（長いほうの区間の向き）に任せる。向きを書き込むと、あとで点を動かしたり消したりしたときに古い向きが残る。
            // 自動で正しい側を選べるよう、前後の区間が、分けた 2 点の間より長いときだけ分ける
            float gap = 2f * offset * Mathf.Sin(Vector3.Angle(incoming, outgoing) * 0.5f * Mathf.Deg2Rad);
            float needed = Mathf.Max(offset * 2f, offset + gap * 1.1f);
            if (incoming.magnitude < needed || outgoing.magnitude < needed) return false;
            Vector3 dirIn = incoming.normalized;
            Vector3 dirOut = outgoing.normalized;
            CableControlPoint before = Create(corner - dirIn * offset, normal, radius, cp.fastener);
            CableControlPoint after = Create(corner + dirOut * offset, normal, radius, cp.fastener);
            cps[index] = before;
            cps.Insert(index + 1, after);
            return true;
        }

        /// <summary>
        /// from から見た target を、面の上で縦横にそろえる（面の上の点を返す）。
        /// 壁では上下と水平、床や机の上では、前の区間の向きとその直角、または世界の X・Z のうち、いちばん近い向き
        /// </summary>
        public static Vector3 Align(Vector3 from, Vector3 normal, Vector3 target, Vector3 previousLeg)
        {
            normal = normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.up;
            Vector3 delta = Vector3.ProjectOnPlane(target - from, normal);
            if (delta.sqrMagnitude < 1e-10f) return from;
            var axes = new List<Vector3>();
            if (Mathf.Abs(normal.y) < CableControlPoint.FACING_UP_NORMAL_Y)
            {
                Vector3 up = Vector3.ProjectOnPlane(Vector3.up, normal).normalized;
                axes.Add(up);
                axes.Add(Vector3.Cross(normal, up));
            }
            else
            {
                Vector3 leg = Vector3.ProjectOnPlane(previousLeg, normal);
                if (leg.sqrMagnitude > 1e-8f)
                {
                    axes.Add(leg.normalized);
                    axes.Add(Vector3.Cross(normal, leg.normalized));
                }
                Vector3 x = Vector3.ProjectOnPlane(Vector3.right, normal);
                if (x.sqrMagnitude > 1e-6f)
                {
                    axes.Add(x.normalized);
                    axes.Add(Vector3.Cross(normal, x.normalized));
                }
            }
            Vector3 best = delta;
            float bestAlong = 0f;
            foreach (Vector3 axis in axes)
            {
                float along = Vector3.Dot(delta, axis);
                if (Mathf.Abs(along) > Mathf.Abs(bestAlong))
                {
                    bestAlong = along;
                    best = axis * along;
                }
            }
            return from + best;
        }

        /// <summary>留める点か（巻きつけ・沿わせた中間点は、その経路が先）</summary>
        public static bool IsValid(CableControlPoint cp)
        {
            return cp != null && cp.fastener != CableFastenerType.None && !CableFollow.IsValid(cp) && !CableWrap.IsValid(cp);
        }

        /// <summary>中間点 index が留める点か（端点は留める点にならない）</summary>
        public static bool IsValid(IList<CableControlPoint> cps, int index)
        {
            return cps != null && index > 0 && index < cps.Count - 1 && IsValid(cps[index]);
        }

        /// <summary>留める点が 1 つでもあるか</summary>
        public static bool Any(IList<CableControlPoint> cps)
        {
            if (cps == null) return false;
            for (int i = 1; i < cps.Count - 1; i++) if (IsValid(cps[i])) return true;
            return false;
        }

        /// <summary>留めた面の法線。分からなければ上</summary>
        public static Vector3 Normal(CableControlPoint cp)
        {
            return cp.HasSurfaceNormal ? cp.surfaceNormal.normalized : Vector3.up;
        }

        /// <summary>
        /// 留めた所でケーブルが通る向き（始点から終点へ進む向き、面に沿う）。
        /// 指定が無ければ、隣の留める点への向きを使う。隣が両方とも留める点（または、どちらも違う）なら、遠いほうへの向き。
        /// 1 点で折れる角（SingleCorner）では、前後の向きの真ん中（角を丸く回る所の向き）
        /// </summary>
        public static Vector3 Direction(IList<CableControlPoint> cps, int index, CableSettings settings = null)
        {
            Vector3 dirIn, dirOut;
            float tangent;
            if (SingleCorner(cps, index, settings, out dirIn, out dirOut, out tangent)) return (dirIn + dirOut).normalized;
            return RunDirection(cps, index);
        }

        /// <summary>留めた所の、まっすぐな区間の向き（1 点で折れる角かどうかは見ない）</summary>
        private static Vector3 RunDirection(IList<CableControlPoint> cps, int index)
        {
            CableControlPoint cp = cps[index];
            Vector3 normal = Normal(cp);
            if (cp.fastenDirection.sqrMagnitude > 1e-8f)
            {
                Vector3 given = Vector3.ProjectOnPlane(cp.fastenDirection, normal);
                if (given.sqrMagnitude > 1e-8f) return given.normalized;
            }
            Vector3 incoming = cp.position - ExitPoint(cps[index - 1]);
            Vector3 outgoing = cps[index + 1].position - cp.position;
            // 片側だけが留める点なら、そちらへの向き（留めて這わせた直線の向き）。両側とも同じ種類なら、遠いほう
            bool fastenedBefore = IsValid(cps, index - 1);
            bool fastenedAfter = IsValid(cps, index + 1);
            bool useIncoming = fastenedBefore != fastenedAfter ? fastenedBefore : incoming.sqrMagnitude >= outgoing.sqrMagnitude;
            Vector3 first = useIncoming ? incoming : outgoing;
            Vector3 second = useIncoming ? outgoing : incoming;
            Vector3 d = Vector3.ProjectOnPlane(first, normal);
            if (d.sqrMagnitude < first.sqrMagnitude * 1e-4f || d.sqrMagnitude < 1e-10f) d = Vector3.ProjectOnPlane(second, normal);
            if (d.sqrMagnitude < 1e-10f)
            {
                d = Vector3.Cross(normal, Vector3.up);
                if (d.sqrMagnitude < 1e-6f) d = Vector3.Cross(normal, Vector3.right);
            }
            return d.normalized;
        }

        /// <summary>中間点を通り過ぎた所（沿わせた経路なら、その終わり）</summary>
        private static Vector3 ExitPoint(CableControlPoint cp)
        {
            if (CableFollow.IsValid(cp)) return cp.followPath[cp.followPath.Length - 1];
            if (CableWrap.IsValid(cp)) return cp.wrapEnd;
            return cp.position;
        }

        /// <summary>留めた所でまっすぐに保つ長さ (m)</summary>
        public static float FixedLength(IList<CableControlPoint> cps, int index, CableSettings settings)
        {
            float length = settings != null
                ? Mathf.Max(settings.fastenTapeWidth, settings.diameter * MIN_LENGTH_DIAMETERS)
                : DEFAULT_TAPE_WIDTH;
            Vector3 p = cps[index].position;
            float near = Mathf.Min(Vector3.Distance(p, ExitPoint(cps[index - 1])), Vector3.Distance(p, cps[index + 1].position));
            return Mathf.Max(Mathf.Min(length, near * NEIGHBOR_LIMIT), 0.004f);
        }

        /// <summary>留めた所の、まっすぐで動かない経路（2 点）。position が真ん中。back・front は、前後へ延ばす長さ</summary>
        public static List<Vector3> BuildPath(IList<CableControlPoint> cps, int index, CableSettings settings, float back, float front)
        {
            Vector3 dirIn, dirOut;
            float tangent;
            Vector3 c = cps[index].position;
            if (SingleCorner(cps, index, settings, out dirIn, out dirOut, out tangent))
            {
                // 角を丸く回る。前後の区間は、それぞれまっすぐのまま角へ向かう
                var arc = new List<Vector3>();
                if (back > 1e-6f) arc.Add(c - dirIn * (tangent + back));
                float turn = Vector3.Angle(dirIn, dirOut) * Mathf.Deg2Rad;
                float radius = tangent / Mathf.Tan(turn * 0.5f);
                Vector3 start = c - dirIn * tangent;
                Vector3 inward = (dirOut - dirIn * Vector3.Dot(dirIn, dirOut)).normalized;
                Vector3 center = start + inward * radius;
                int steps = Mathf.Max(4, Mathf.CeilToInt(turn * Mathf.Rad2Deg / 8f));
                for (int i = 0; i <= steps; i++)
                {
                    float a = turn * i / steps;
                    arc.Add(center - inward * (radius * Mathf.Cos(a)) + dirIn * (radius * Mathf.Sin(a)));
                }
                if (front > 1e-6f) arc.Add(c + dirOut * (tangent + front));
                return arc;
            }
            Vector3 d = RunDirection(cps, index);
            float half = FixedLength(cps, index, settings) * 0.5f;
            return new List<Vector3> { c - d * (half + back), c + d * (half + front) };
        }

        /// <summary>留め具を置く所（ケーブルの中心）。1 点で折れる角では、丸く回る所の真ん中。ほかは留める点そのもの</summary>
        public static Vector3 HoldPoint(IList<CableControlPoint> cps, int index, CableSettings settings)
        {
            Vector3 dirIn, dirOut;
            float tangent;
            Vector3 c = cps[index].position;
            if (!SingleCorner(cps, index, settings, out dirIn, out dirOut, out tangent)) return c;
            float half = Vector3.Angle(dirIn, dirOut) * 0.5f * Mathf.Deg2Rad;
            float radius = tangent / Mathf.Tan(half);
            return c + (dirOut - dirIn).normalized * (radius * (1f / Mathf.Cos(half) - 1f));
        }

        // 1 点で折れる角を丸く回るとき、角から丸みの始まりまでの長さは、隣の点までの距離のこの割合まで
        private const float CORNER_TANGENT_LIMIT = 0.45f;
        // 丸みの半径（最小の曲げ半径の何倍か）
        private const float CORNER_RADIUS_RADII = 1.5f;
        // 手前と先の 2 つに分けた角（SplitCorner）とみなす、2 点の間の長さの上限（分けたときの間隔の何倍か）
        private const float SPLIT_GAP_FACTOR = 2.2f;

        /// <summary>
        /// 留める点 index が「1 点で折れる角」か。前後とも同じ面の留める点で、ここで CORNER_ANGLE より大きく折れ、向きの指定が無いとき。
        /// 手前と先の 2 つに分けた角（隣の点も同じ向きに折れていて、間が短い）は含めない（その 2 点の間で自然に曲がる）。
        /// dirIn・dirOut は、角へ入る向きと出る向き。tangent は、角から丸みの始まりまでの長さ
        /// </summary>
        public static bool SingleCorner(IList<CableControlPoint> cps, int index, CableSettings settings, out Vector3 dirIn, out Vector3 dirOut, out float tangent)
        {
            dirIn = dirOut = Vector3.zero;
            tangent = 0f;
            float turn;
            if (!Turn(cps, index, out dirIn, out dirOut, out turn) || turn <= CORNER_ANGLE || turn > 170f) return false;
            if (cps[index].fastenDirection.sqrMagnitude > 1e-8f) return false;
            Vector3 normal = Normal(cps[index]);
            float lengthIn = Vector3.ProjectOnPlane(cps[index].position - cps[index - 1].position, normal).magnitude;
            float lengthOut = Vector3.ProjectOnPlane(cps[index + 1].position - cps[index].position, normal).magnitude;
            // 短いほうの隣の点も、同じ向きに半分より大きく折れていて、間が短ければ、2 つに分けた角
            int near = lengthIn <= lengthOut ? index - 1 : index + 1;
            float minBend = settings != null ? settings.MinBendRadius : 0.03f;
            float piece = settings != null ? Mathf.Max(settings.fastenTapeWidth, settings.diameter * MIN_LENGTH_DIAMETERS) : DEFAULT_TAPE_WIDTH;
            float gapLimit = Mathf.Max(minBend * CORNER_OFFSET_RADII, piece) * SPLIT_GAP_FACTOR;
            Vector3 nearIn, nearOut;
            float nearTurn;
            if (Mathf.Min(lengthIn, lengthOut) <= gapLimit && Turn(cps, near, out nearIn, out nearOut, out nearTurn) && nearTurn >= turn * 0.5f
                && Vector3.Dot(Vector3.Cross(dirIn, dirOut), normal) * Vector3.Dot(Vector3.Cross(nearIn, nearOut), normal) > 0f)
            {
                return false;
            }
            float half = turn * 0.5f * Mathf.Deg2Rad;
            tangent = Mathf.Min(minBend * CORNER_RADIUS_RADII * Mathf.Tan(half), Mathf.Min(lengthIn, lengthOut) * CORNER_TANGENT_LIMIT);
            return tangent > 1e-4f;
        }

        /// <summary>留める点 index の前後が、どちらも同じ面の留める点なら、入る向き・出る向き（面の上）と、折れる角度（度）</summary>
        private static bool Turn(IList<CableControlPoint> cps, int index, out Vector3 dirIn, out Vector3 dirOut, out float turn)
        {
            dirIn = dirOut = Vector3.zero;
            turn = 0f;
            if (!IsValid(cps, index) || !IsValid(cps, index - 1) || !IsValid(cps, index + 1)) return false;
            Vector3 normal = Normal(cps[index]);
            if (Vector3.Angle(Normal(cps[index - 1]), normal) > SAME_SURFACE_ANGLE || Vector3.Angle(Normal(cps[index + 1]), normal) > SAME_SURFACE_ANGLE) return false;
            dirIn = Vector3.ProjectOnPlane(cps[index].position - cps[index - 1].position, normal);
            dirOut = Vector3.ProjectOnPlane(cps[index + 1].position - cps[index].position, normal);
            if (dirIn.sqrMagnitude < 1e-8f || dirOut.sqrMagnitude < 1e-8f) return false;
            dirIn.Normalize();
            dirOut.Normalize();
            turn = Vector3.Angle(dirIn, dirOut);
            return true;
        }

        /// <summary>動かない経路の、始まりの向きと終わりの向き</summary>
        public static Vector3 StartDirection(List<Vector3> path) { return (path[1] - path[0]).normalized; }
        public static Vector3 EndDirection(List<Vector3> path) { return (path[path.Count - 1] - path[path.Count - 2]).normalized; }

        // 物をよけて回るとき、外へ出す量の刻みと上限 (m)
        private const float DETOUR_STEP = 0.01f;
        private const float DETOUR_MAX = 0.4f;

        /// <summary>
        /// 留めた 2 点の間の線。ふつうは Curve と同じ。面の違う 2 点（机の脚と天板など）で、その線が物の中を通るなら、
        /// 2 つの面の外側へふくらませて、物の角の外を回る線にする。よけられなければ Curve のまま
        /// </summary>
        public static List<Vector3> Route(CableControlPoint from, CableControlPoint to, Vector3 a, Vector3 dirA, Vector3 b, Vector3 dirB, CableSettings settings)
        {
            bool detoured;
            return Route(from, to, a, dirA, b, dirB, settings, out detoured);
        }

        /// <param name="detoured">物の角の外を回る線にしたら true</param>
        public static List<Vector3> Route(CableControlPoint from, CableControlPoint to, Vector3 a, Vector3 dirA, Vector3 b, Vector3 dirB, CableSettings settings, out bool detoured)
        {
            detoured = false;
            List<Vector3> line = Curve(a, dirA, b, dirB);
            if (settings == null || !settings.environmentCollision) return line;
            Vector3 normalA = Normal(from);
            Vector3 normalB = Normal(to);
            // 同じ面の上の 2 点は、物を見ない。面の向きが違うか、平行でも段になっている 2 面（机の脚の面と、出っぱった天板の縁の面）だけを調べる
            bool sameSurface = Vector3.Angle(normalA, normalB) <= SAME_SURFACE_ANGLE;
            if (sameSurface && Mathf.Abs(Vector3.Dot(b - a, normalA)) < STEP_MIN) return line;
            Vector3 outward = normalA + normalB;
            if (outward.sqrMagnitude < 1e-6f) return line;
            outward.Normalize();
            int mask = settings.collisionMask;
            List<Vector3> start = line;
            if (Blocked(line, mask))
            {
                // 同じ向きの面どうしで物に当たるのは、今までどおりそのまま（間に置いてある物をよける線は作らない）
                if (sameSurface) return line;
                // 2 つの面の外側の平面の上で、a → 通る点 → b の折れ線が物に当たらない、いちばん短い通り道を探す
                Vector3 middle = (a + b) * 0.5f;
                Vector3 side = Vector3.ProjectOnPlane(b - a, outward);
                side = side.sqrMagnitude > 1e-8f ? side.normalized : Vector3.Cross(outward, normalA).normalized;
                bool found = false;
                Vector3 via = middle;
                float best = float.PositiveInfinity;
                for (float d = DETOUR_STEP; d <= DETOUR_MAX; d += DETOUR_STEP)
                {
                    for (float w = -DETOUR_SIDE; w <= DETOUR_SIDE + 1e-4f; w += DETOUR_STEP)
                    {
                        Vector3 p = middle + outward * d + side * w;
                        float length = Vector3.Distance(a, p) + Vector3.Distance(p, b);
                        if (length >= best) continue;
                        if (Physics.Linecast(a, p, mask, QueryTriggerInteraction.Ignore) || Physics.Linecast(p, b, mask, QueryTriggerInteraction.Ignore)) continue;
                        best = length;
                        via = p;
                        found = true;
                    }
                }
                if (!found) return line;
                // 太さのぶん、もう少し外へ
                via += outward * (settings.Radius + 0.003f);
                // なめらかにつなぐ。曲げの大きさを控えめにしても物に当たるなら、いちばん控えめな形を使う（残りは、下で物の外へ押し出される）
                foreach (float scale in DETOUR_HANDLES)
                {
                    start = Curve(a, dirA, via, side, scale);
                    List<Vector3> second = Curve(via, side, b, dirB, scale);
                    second.RemoveAt(0);
                    start.AddRange(second);
                    if (!Blocked(start, mask)) break;
                }
                detoured = true;
            }
            // 物の外を回る線を、糸を張るように物へ引き寄せる（手で押さえて留めた形。角から離れて大きく回ると、その長さが宙の輪になる）
            bool touched;
            List<Vector3> hugged = Tighten(start, settings.Radius, mask, out touched);
            if (touched)
            {
                detoured = true;
                return hugged;
            }
            // どこにも触れなかった（壁から床へ下りる、へこんだ角など）なら、今までどおりのなめらかな線
            return start;
        }

        // 平行な 2 つの面が、これより段になっていれば、別の面として物の角を調べる (m)
        private const float STEP_MIN = 0.005f;
        // 糸を張る計算の、点の間隔の下限 (m) と、繰り返す回数
        private const float TIGHTEN_STEP = 0.006f;
        private const int TIGHTEN_ITERATIONS = 240;
        // 張るのを速く収束させるための、行き過ぎの量（1 でふつうの平均）
        private const float TIGHTEN_RELAX = 1.7f;
        // これより大きく押し出されたら、物に触れたとみなす (m)
        private const float TIGHTEN_TOUCH = 0.0003f;
        private static readonly Collider[] tightenBuffer = new Collider[16];

        /// <summary>
        /// 線を、両端とその向きはそのままに、糸を張るように縮める。物（Collider）の中へは入れず、ケーブルの太さぶん外を通す。
        /// touched は、途中で物に触れたか（触れなければ、線は両端を結ぶだけの形になる）
        /// </summary>
        private static List<Vector3> Tighten(List<Vector3> line, float radius, int mask, out bool touched)
        {
            touched = false;
            float total = CableMath.PolylineLength(line);
            float step = Mathf.Max(radius * 1.5f, TIGHTEN_STEP);
            int count = Mathf.CeilToInt(total / step) + 1;
            if (count < 7) return line;
            Vector3[] pts = CableMath.ResampleUniform(line, count);
            // 物の面にちょうど乗っている点（留めた所のすぐ隣）は、触れたと数えない
            float reach = Mathf.Max(radius - 0.0005f, 0.0005f);
            var probeObject = new GameObject("CableFastenProbe") { hideFlags = HideFlags.HideAndDontSave };
            probeObject.transform.position = new Vector3(0f, -100000f, 0f);
            var probe = probeObject.AddComponent<SphereCollider>();
            probe.radius = reach;
            try
            {
                Physics.SyncTransforms();
                for (int it = 0; it < TIGHTEN_ITERATIONS; it++)
                {
                    float moved = 0f;
                    // 両端の 2 点ずつは動かさない（留めた所から出る向きを保つ）
                    for (int n = 2; n < count - 2; n++)
                    {
                        // 行きと帰りを交互になぞる
                        int i = (it & 1) == 0 ? n : count - 1 - n;
                        Vector3 p = pts[i] + ((pts[i - 1] + pts[i + 1]) * 0.5f - pts[i]) * TIGHTEN_RELAX;
                        int found = Physics.OverlapSphereNonAlloc(p, reach, tightenBuffer, mask, QueryTriggerInteraction.Ignore);
                        for (int k = 0; k < found; k++)
                        {
                            Collider other = tightenBuffer[k];
                            if (other == probe) continue;
                            Vector3 direction;
                            float distance;
                            if (!Physics.ComputePenetration(probe, p, Quaternion.identity, other, other.transform.position, other.transform.rotation, out direction, out distance)) continue;
                            p += direction * distance;
                            if (distance > TIGHTEN_TOUCH) touched = true;
                        }
                        moved = Mathf.Max(moved, (p - pts[i]).sqrMagnitude);
                        pts[i] = p;
                    }
                    if (moved < 1e-10f) break;
                }
            }
            finally
            {
                Object.DestroyImmediate(probeObject);
            }
            return new List<Vector3>(pts);
        }

        private const float DETOUR_SIDE = 0.2f;
        private static readonly float[] DETOUR_HANDLES = { 1f, 0.6f, 0.3f };

        private static bool Blocked(List<Vector3> line, int mask)
        {
            for (int i = 0; i < line.Count - 1; i++)
            {
                if (Physics.Linecast(line[i], line[i + 1], mask, QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        /// <summary>a を dirA の向きに出て、b に dirB の向きで入る、なめらかな線（一直線なら直線）</summary>
        public static List<Vector3> Curve(Vector3 a, Vector3 dirA, Vector3 b, Vector3 dirB, float handleScale = 1f)
        {
            float handle = Vector3.Distance(a, b) / 3f * handleScale;
            Vector3 p1 = a + dirA * handle;
            Vector3 p2 = b - dirB * handle;
            var pts = new List<Vector3>(CURVE_STEPS + 1);
            for (int i = 0; i <= CURVE_STEPS; i++)
            {
                float t = i / (float)CURVE_STEPS;
                float u = 1f - t;
                pts.Add(u * u * u * a + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * b);
            }
            return pts;
        }

        /// <summary>
        /// 線を sag の向きへ弓なりにふくらませて、長さを length に合わせる（両端は動かさず、両端の向きも変えない）。
        /// 元の線が length より長ければ、そのまま返す
        /// </summary>
        public static List<Vector3> Bow(List<Vector3> line, Vector3 sag, float length)
        {
            if (sag.sqrMagnitude < 1e-8f || CableMath.PolylineLength(line) >= length) return line;
            sag.Normalize();
            float lo = 0f;
            float hi = Mathf.Max(length, 0.01f);
            List<Vector3> result = line;
            for (int it = 0; it < 30; it++)
            {
                float mid = (lo + hi) * 0.5f;
                result = Offset(line, sag, mid);
                if (CableMath.PolylineLength(result) > length) hi = mid;
                else lo = mid;
            }
            return result;
        }

        private static List<Vector3> Offset(List<Vector3> line, Vector3 sag, float amount)
        {
            int n = line.Count;
            var pts = new List<Vector3>(n);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)(n - 1);
                float w = 16f * t * t * (1f - t) * (1f - t);
                pts.Add(line[i] + sag * (amount * w));
            }
            return pts;
        }

        /// <summary>宙に張った線がふくらむ向き（真下の、a〜b に直交する成分）。a〜b がほぼ鉛直ならゼロ</summary>
        public static Vector3 HangDirection(Vector3 a, Vector3 b)
        {
            Vector3 chord = b - a;
            if (chord.sqrMagnitude < 1e-10f) return Vector3.zero;
            Vector3 down = Vector3.ProjectOnPlane(Vector3.down, chord.normalized);
            return down.sqrMagnitude > 0.04f ? down.normalized : Vector3.zero;
        }

        /// <summary>
        /// 留めた点と点の間がふくらむ向き。床や机の上（どちらも上向きの面）なら面の上で横へ、壁や宙なら下へ。
        /// 下へ出せない（鉛直に走る）ときは、面の上で横へ
        /// </summary>
        public static Vector3 SagDirection(CableControlPoint from, CableControlPoint to, Vector3 a, Vector3 b, float sign)
        {
            Vector3 chord = b - a;
            if (chord.sqrMagnitude < 1e-10f) return Vector3.zero;
            Vector3 normal = Normal(from);
            bool flat = normal.y > CableControlPoint.FACING_UP_NORMAL_Y && Normal(to).y > CableControlPoint.FACING_UP_NORMAL_Y;
            if (!flat)
            {
                Vector3 down = HangDirection(a, b);
                if (down != Vector3.zero) return down;
            }
            Vector3 side = Vector3.Cross(normal, chord.normalized);
            if (side.sqrMagnitude < 1e-6f) return Vector3.zero;
            return side.normalized * (sign >= 0f ? 1f : -1f);
        }

        // 留めた所からこの距離までにある、ふつうの中間点は消す（留める点が経路を決めるので、同じ所の中間点は要らない）(m)
        public const float GUIDE_ABSORB_DISTANCE = 0.15f;

        /// <summary>点を順に結んだ折れ線で、point にいちばん近い区間の、手前の点の番号（0〜Count-2）</summary>
        public static int NearestSegment(List<CableControlPoint> cps, Vector3 point)
        {
            int best = 0;
            float bestSq = float.PositiveInfinity;
            for (int i = 0; i < cps.Count - 1; i++)
            {
                float sq = (point - ClosestOnSegment(cps[i].position, cps[i + 1].position, point)).sqrMagnitude;
                if (sq >= bestSq) continue;
                bestSq = sq;
                best = i;
            }
            return best;
        }

        /// <summary>
        /// 線分 a-b から distance までにある、ふつうの中間点（留める点・巻きつけ・沿わせた区間でないもの）を消す。
        /// 消した点より後ろを指していた index は、そのぶん前へずらす。消した数を返す
        /// </summary>
        public static int RemoveGuidesNear(List<CableControlPoint> cps, Vector3 a, Vector3 b, float distance, ref int index)
        {
            int removed = 0;
            for (int i = cps.Count - 2; i >= 1; i--)
            {
                CableControlPoint cp = cps[i];
                if (cp.wrap || cp.fastener != CableFastenerType.None || CableFollow.IsValid(cp)) continue;
                if ((cp.position - ClosestOnSegment(a, b, cp.position)).sqrMagnitude > distance * distance) continue;
                cps.RemoveAt(i);
                if (index > i) index--;
                removed++;
            }
            return removed;
        }

        /// <summary>point から、番号 index の点と次の点を結ぶ線分までの距離</summary>
        public static float SegmentDistance(List<CableControlPoint> cps, int index, Vector3 point)
        {
            return (point - ClosestOnSegment(cps[index].position, cps[index + 1].position, point)).magnitude;
        }

        // いまの経路からこの距離までをクリックしたら、その区間の途中に留める点を入れる (m)
        public const float INSERT_DISTANCE = 0.25f;

        private static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 point)
        {
            Vector3 ab = b - a;
            float sq = ab.sqrMagnitude;
            if (sq < 1e-10f) return a;
            return a + ab * Mathf.Clamp01(Vector3.Dot(point - a, ab) / sq);
        }
    }
}
#endif
