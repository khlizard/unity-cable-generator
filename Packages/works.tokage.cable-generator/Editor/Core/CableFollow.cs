#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ほかのケーブルに沿わせる。保存したケーブルの形の横に、太さぶんずらした経路を作り、
    /// 中間点（CableControlPoint.followPath）として持つ。経路は動かない区間になり、たるみは両端の、沿わない所に出る。
    /// 沿わせるのは置くときだけで、あとで元のケーブルを作り直しても、この経路は変わらない。
    /// </summary>
    public static class CableFollow
    {
        // 元のケーブルを取り直す間隔 (m)
        private const float SAMPLE_SPACING = 0.01f;
        // 元のケーブルとのすき間 (m)
        private const float GAP = 0.0005f;
        // 端の、沿わずに自分の端点へ向かう長さ (m)。端点と元のケーブルの離れ具合の END_MARGIN_SCALE 倍に、この余りを足す。
        // 余長（たるみと、端子をまっすぐ出すための余り）は、この区間だけに出る。短いと余長が輪になるので、長めに取る
        private const float END_MARGIN_SCALE = 1.5f;
        private const float END_MARGIN_EXTRA = 0.15f;
        private const float END_MARGIN_MIN = 0.15f;
        private const float END_MARGIN_MAX = 0.6f;
        // 沿う区間がこれより短ければ、沿わせない (m)
        private const float MIN_SHARED_LENGTH = 0.05f;
        // 横へずらす向きを取るとき、元のケーブルがこれより立っていれば（水平の成分が小さければ）、前の向きを使う
        private const float VERTICAL_LIMIT = 0.3f;
        // 曲がりの内側で、ずらした点が元のケーブルにこれより近づいたら（ずらす量に対する比）、その点は使わない
        private const float INNER_BEND_LIMIT = 0.85f;

        /// <summary>ほかのケーブルに沿わせた中間点か</summary>
        public static bool IsValid(CableControlPoint cp)
        {
            return cp != null && cp.followPath != null && cp.followPath.Length >= 2;
        }

        /// <summary>
        /// GameObject が保存したケーブルなら、その形（ワールド座標）と太さを返す。
        /// halfWidth は横幅の半分（3 本並びなら 3 本ぶん）、radius は 1 本の線の半径（床からの高さを合わせるのに使う）
        /// </summary>
        public static bool TryGetCable(GameObject go, out Vector3[] path, out float halfWidth, out float radius)
        {
            path = null;
            halfWidth = 0f;
            radius = 0f;
            CableData asset;
            if (!CableAssetBaker.TryFindAsset(go, out asset) || !asset.HasShape) return false;
            Matrix4x4 m = go.transform.localToWorldMatrix;
            path = new Vector3[asset.positions.Length];
            for (int i = 0; i < path.Length; i++) path[i] = m.MultiplyPoint3x4(asset.positions[i]);
            CableSettings s = asset.settings;
            float scale = go.transform.lossyScale.x;
            radius = s.Radius * scale;
            halfWidth = HalfWidth(s) * scale;
            return true;
        }

        /// <summary>ケーブルの横幅の半分（3 本並びなら 3 本ぶん）</summary>
        public static float HalfWidth(CableSettings s)
        {
            return s.TripleCordActive ? s.Radius + s.diameter : s.Radius;
        }

        /// <summary>
        /// 元のケーブル（leader）の横に沿う経路を作る。始点 start と終点 end に近い所から先は沿わず、自分の端点へ向かう余地を残す。
        /// 横へずらす向きは、端点のある側。高さは、同じ面に寝るよう太さの差だけ合わせる。
        /// </summary>
        /// <param name="leaderHalfWidth">元のケーブルの横幅の半分</param>
        /// <param name="leaderRadius">元のケーブルの 1 本の線の半径</param>
        /// <param name="radius">沿わせるケーブルの半径</param>
        /// <param name="side">どちら側へずらしたか（CableControlPoint.followSide）</param>
        public static bool TryBuildPath(IList<Vector3> leader, float leaderHalfWidth, float leaderRadius, float radius,
            Vector3 start, Vector3 end, out Vector3[] path, out float side, out string error)
        {
            return TryBuildPath(leader, leaderHalfWidth, leaderRadius, radius, radius, start, end, out path, out side, out error);
        }

        /// <summary>
        /// 沿わせるケーブルが 3 本並びのときに使う。halfWidth は沿わせるケーブルの横幅の半分（横へずらす量に使う）、
        /// radius は 1 本の線の半径（高さを合わせるのに使う）
        /// </summary>
        public static bool TryBuildPath(IList<Vector3> leader, float leaderHalfWidth, float leaderRadius, float halfWidth, float radius,
            Vector3 start, Vector3 end, out Vector3[] path, out float side, out string error)
        {
            return TryBuildPath(leader, leaderHalfWidth, leaderRadius, halfWidth, radius, null, start, end, out path, out side, out error);
        }

        /// <summary>
        /// 元のケーブルが寝ている面の向きを渡すときに使う。restNormal は、元のケーブルの点と向きから、
        /// その点が寝ている面の法線を返す（分からなければゼロ）。null か、ゼロを返した所は、床や机の上（上向き）とみなす。
        /// 壁に沿って横に走るケーブルでも、壁に沿った向き（上下）へずらし、壁の中や宙へずらさない
        /// </summary>
        public static bool TryBuildPath(IList<Vector3> leader, float leaderHalfWidth, float leaderRadius, float halfWidth, float radius,
            System.Func<Vector3, Vector3, Vector3> restNormal,
            Vector3 start, Vector3 end, out Vector3[] path, out float side, out string error)
        {
            path = null;
            side = 1f;
            error = null;
            var source = new List<Vector3>(leader);
            float total = CableMath.PolylineLength(source);
            if (source.Count < 2 || total < MIN_SHARED_LENGTH)
            {
                error = L.T("沿わせるケーブルが短すぎます。");
                return false;
            }
            int n = Mathf.Max(2, Mathf.CeilToInt(total / SAMPLE_SPACING) + 1);
            Vector3[] line = CableMath.ResampleUniform(source, n);
            float step = total / (n - 1);

            // 自分の始点に近い側から、終点に近い側へ向かうようにそろえる
            int iS = Closest(line, start);
            int iE = Closest(line, end);
            if (iS > iE)
            {
                System.Array.Reverse(line);
                iS = n - 1 - iS;
                iE = n - 1 - iE;
            }
            int a = iS + Mathf.CeilToInt(EndMargin(start, line[iS]) / step);
            int b = iE - Mathf.CeilToInt(EndMargin(end, line[iE]) / step);
            if ((b - a) * step < MIN_SHARED_LENGTH)
            {
                error = L.T("沿わせられる所がありません。始点と終点を、沿わせるケーブルの離れた 2 か所の近くに置いてください。");
                return false;
            }

            // 横へずらす向き（寝ている面に沿い、ケーブルに直交）。床や机の上なら水平、壁なら壁に沿う。
            // 面の法線に近い向きへ立っている所は、前後の向きを使う
            var sides = new Vector3[n];
            var normals = new Vector3[n];
            Vector3 last = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                Vector3 t = line[Mathf.Min(i + 1, n - 1)] - line[Mathf.Max(i - 1, 0)];
                Vector3 normal = Vector3.up;
                if (restNormal != null && t.sqrMagnitude > 1e-12f)
                {
                    Vector3 got = restNormal(line[i], t.normalized);
                    if (got.sqrMagnitude > 1e-8f) normal = got.normalized;
                }
                normals[i] = normal;
                Vector3 h = Vector3.Cross(normal, t);
                if (t.sqrMagnitude > 1e-12f && h.magnitude > VERTICAL_LIMIT * t.magnitude) last = h.normalized;
                sides[i] = last;
            }
            Vector3 first = Vector3.zero;
            for (int i = 0; i < n && first == Vector3.zero; i++) first = sides[i];
            if (first == Vector3.zero) first = Vector3.right; // 全部が立っている（真下へ垂れている）とき
            for (int i = 0; i < n && sides[i] == Vector3.zero; i++) sides[i] = first;

            // 端点のある側へずらす（両端で食い違えば、離れているほうに合わせる）
            float toward = Vector3.Dot(start - line[iS], sides[iS]) + Vector3.Dot(end - line[iE], sides[iE]);
            float sign = toward < 0f ? -1f : 1f;

            float offset = leaderHalfWidth + halfWidth + GAP;
            // 同じ面に寝るよう、面から離す量を太さの差だけ合わせる
            float liftAmount = radius - leaderRadius;
            int window = Mathf.CeilToInt(4f * offset / step) + 2;
            var points = new List<Vector3>(b - a + 1);
            for (int i = a; i <= b; i++)
            {
                Vector3 lift = normals[i] * liftAmount;
                Vector3 p = line[i] + sides[i] * (sign * offset) + lift;
                // 曲がりの内側では、ずらした点が元のケーブルに食い込む。その点は飛ばす
                if (NearestNearby(line, i, window, p - lift) < offset * INNER_BEND_LIMIT) continue;
                points.Add(p);
            }
            if (points.Count < 2 || CableMath.PolylineLength(points) < MIN_SHARED_LENGTH)
            {
                error = L.T("沿わせられる所がありません。曲がりがきつすぎます。");
                return false;
            }
            path = points.ToArray();
            // 記録するのは、できた経路の向きに対する側（立っている所を飛ばしても、始めの向きで決まる）
            Vector3 startSide = Vector3.Cross(Vector3.up, path[1] - path[0]);
            side = Vector3.Dot(startSide, sides[a] * sign) < 0f ? -1f : 1f;
            return true;
        }

        /// <summary>
        /// 沿わせた区間の始め（atStart）か終わりで、元のケーブルから離れる向き（水平）。分からなければゼロ。
        /// 沿わない区間のうねりを、こちら側へ出すのに使う（反対へ出ると元のケーブルを突き抜ける）
        /// </summary>
        public static Vector3 Outward(CableControlPoint cp, bool atStart)
        {
            if (!IsValid(cp)) return Vector3.zero;
            Vector3[] p = cp.followPath;
            int n = p.Length;
            Vector3 t = atStart ? p[1] - p[0] : p[n - 1] - p[n - 2];
            Vector3 h = Vector3.Cross(Vector3.up, t);
            if (h.sqrMagnitude < 1e-10f) return Vector3.zero;
            return h.normalized * (cp.followSide < 0f ? -1f : 1f);
        }

        /// <summary>
        /// 中間点を、沿わせた経路 1 つに置き換える（前の中間点と巻きつけは消す）。消した数を返す
        /// </summary>
        public static int Apply(CableData data, Vector3[] path, float side, string name)
        {
            var cps = data.controlPoints;
            int removed = Mathf.Max(cps.Count - 2, 0);
            if (removed > 0) cps.RemoveRange(1, removed);
            cps.Insert(1, new CableControlPoint
            {
                position = path[0],
                pinned = true,
                followPath = (Vector3[])path.Clone(),
                followName = name,
                followSide = side,
            });
            return removed;
        }

        // 元のケーブルが寝ている面を探すとき、中心から撃つレイの長さ（線の半径に足す量, m）
        private const float REST_REACH_EXTRA = 0.01f;

        /// <summary>
        /// 元のケーブルの点（point、中心線の上）が寝ている面の法線を、ケーブルに直交する 8 方向へレイを撃って調べる。
        /// 床と壁の角のように両方に触れているときは、上向きの面（床や机）を選ぶ。何も無ければゼロ
        /// </summary>
        public static Vector3 FindRestNormal(Vector3 point, Vector3 tangent, float leaderRadius, int mask)
        {
            Vector3 a = Vector3.Cross(tangent, Vector3.up);
            if (a.sqrMagnitude < 1e-6f) a = Vector3.Cross(tangent, Vector3.right);
            a.Normalize();
            Vector3 b = Vector3.Cross(tangent, a).normalized;
            float reach = leaderRadius + REST_REACH_EXTRA;
            Vector3 best = Vector3.zero;
            float bestScore = float.PositiveInfinity;
            for (int k = 0; k < 8; k++)
            {
                float angle = k * Mathf.PI / 4f;
                Vector3 direction = a * Mathf.Cos(angle) + b * Mathf.Sin(angle);
                RaycastHit hit;
                if (!Physics.Raycast(point, direction, out hit, reach, mask, QueryTriggerInteraction.Ignore)) continue;
                // 上向きの面は、横の面より少し遠くても選ぶ
                float score = hit.distance - (hit.normal.y > CableControlPoint.FACING_UP_NORMAL_Y ? REST_REACH_EXTRA : 0f);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = hit.normal;
                }
            }
            return best;
        }

        /// <summary>
        /// ケーブルの向きを逆にしたとき（始点と終点を入れ替えたとき）に、沿わせた経路を反対の端からたどるようにする。
        /// 経路の向きが逆になるので、どちら側へずらしたか（followSide）も逆になる
        /// </summary>
        public static void Reverse(CableControlPoint cp)
        {
            if (!IsValid(cp)) return;
            System.Array.Reverse(cp.followPath);
            cp.position = cp.followPath[0];
            cp.followSide = cp.followSide < 0f ? 1f : -1f;
        }

        private static float EndMargin(Vector3 endpoint, Vector3 onLeader)
        {
            return Mathf.Clamp(Vector3.Distance(endpoint, onLeader) * END_MARGIN_SCALE + END_MARGIN_EXTRA, END_MARGIN_MIN, END_MARGIN_MAX);
        }

        private static int Closest(Vector3[] line, Vector3 point)
        {
            int best = 0;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < line.Length; i++)
            {
                float d = (line[i] - point).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }
            return best;
        }

        // i の前後 window 個の範囲で、元のケーブルの点までのいちばん近い距離
        private static float NearestNearby(Vector3[] line, int index, int window, Vector3 point)
        {
            float best = float.PositiveInfinity;
            int from = Mathf.Max(0, index - window);
            int to = Mathf.Min(line.Length - 1, index + window);
            for (int j = from; j <= to; j++) best = Mathf.Min(best, Vector3.Distance(line[j], point));
            return best;
        }
    }
}
#endif
