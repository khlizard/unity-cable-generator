#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 棒への巻きつけ。中間点（CableControlPoint）の設定から、棒のまわりの螺旋の経路を作る。
    /// 軸は position（巻き始め側）から wrapEnd（巻き終わり側）へ向かう。
    /// </summary>
    public static class CableWrap
    {
        // 螺旋を作るときの、1 巻きあたりの点の数
        private const int SAMPLES_PER_TURN = 48;
        // ばらつき最大のとき、巻きの間隔が変わる割合
        private const float JITTER_PITCH = 0.7f;
        // ばらつき最大のとき、棒から浮く量（ケーブルの直径に対する比）
        private const float JITTER_LIFT = 0.8f;
        // 棒の太さを測るとき、最初に試す奥行きと上限 (m)
        private const float MEASURE_FIRST_DEPTH = 0.01f;
        private const float MEASURE_MAX_DEPTH = 2f;

        /// <summary>棒の表面を狙うレイを撃つ。当たったら位置と法線を返す</summary>
        public delegate bool SurfaceCast(Ray ray, float maxDistance, out Vector3 point, out Vector3 normal);

        /// <summary>巻きつけとして使えるか（巻きつけが ON で、軸に長さがあり、巻き数が 0 でない）</summary>
        public static bool IsValid(CableControlPoint cp)
        {
            return cp != null && cp.wrap &&
                   (cp.wrapEnd - cp.position).sqrMagnitude > 1e-6f &&
                   Mathf.Abs(cp.wrapTurns) > 1e-3f;
        }

        /// <summary>巻き始めの向きが 0 度のときの向き（軸に垂直）</summary>
        public static Vector3 ReferenceDirection(Vector3 axis)
        {
            Vector3 basis = Mathf.Abs(Vector3.Dot(axis.normalized, Vector3.forward)) < 0.9f ? Vector3.forward : Vector3.right;
            return Vector3.ProjectOnPlane(basis, axis).normalized;
        }

        /// <summary>軸から巻き始めの点へ向かう向き（軸に垂直、長さ 1）</summary>
        public static Vector3 StartDirection(CableControlPoint cp)
        {
            Vector3 axis = cp.wrapEnd - cp.position;
            Vector3 d = Vector3.ProjectOnPlane(cp.wrapStartDirection, axis);
            return d.sqrMagnitude > 1e-8f ? d.normalized : ReferenceDirection(axis);
        }

        /// <summary>巻き始めの向き（度）。ReferenceDirection から軸まわりに測る</summary>
        public static float GetStartAngle(CableControlPoint cp)
        {
            Vector3 axis = (cp.wrapEnd - cp.position).normalized;
            return Vector3.SignedAngle(ReferenceDirection(axis), StartDirection(cp), axis);
        }

        public static void SetStartAngle(CableControlPoint cp, float degrees)
        {
            Vector3 axis = (cp.wrapEnd - cp.position).normalized;
            cp.wrapStartDirection = Quaternion.AngleAxis(degrees, axis) * ReferenceDirection(axis);
        }

        /// <summary>
        /// 螺旋の経路（ケーブルの中心線）。棒の表面からケーブルの半径ぶん外を通る。
        /// ばらつき（wrapJitter）があると、巻きの間隔を乱し、ところどころ棒から少し浮かせる。同じ seed なら同じ形になる。
        /// </summary>
        public static List<Vector3> BuildPath(CableControlPoint cp, float cableRadius, int seed)
        {
            Vector3 p0 = cp.position;
            Vector3 axisVector = cp.wrapEnd - p0;
            float height = axisVector.magnitude;
            Vector3 axis = axisVector / height;
            Vector3 u = StartDirection(cp);
            Vector3 v = Vector3.Cross(axis, u);
            float turns = Mathf.Abs(cp.wrapTurns);
            float sign = cp.wrapTurns < 0f ? -1f : 1f;
            float baseRadius = Mathf.Max(cp.wrapRadius, 0f) + cableRadius;
            float jitter = Mathf.Clamp01(cp.wrapJitter);
            var random = new System.Random(unchecked(seed * 486187739 + 17));

            // 1 巻きごとの軸方向の進み。重みを乱して、合計が高さになるよう正規化する
            int turnCount = Mathf.Max(1, Mathf.CeilToInt(turns - 1e-4f));
            var advance = new float[turnCount + 1];
            for (int i = 0; i < turnCount; i++)
            {
                float extent = i < turnCount - 1 ? 1f : turns - (turnCount - 1);
                float weight = 1f + jitter * JITTER_PITCH * ((float)random.NextDouble() * 2f - 1f);
                advance[i + 1] = advance[i] + weight * extent;
            }
            // 半巻きごとの浮き。両端は棒に付ける
            int liftCount = Mathf.Max(1, Mathf.CeilToInt(turns * 2f - 1e-4f));
            var lift = new float[liftCount + 1];
            for (int i = 1; i < liftCount; i++)
            {
                float r = (float)random.NextDouble();
                lift[i] = r * r;
            }

            int steps = Mathf.Clamp(Mathf.CeilToInt(turns * SAMPLES_PER_TURN), 8, 20000);
            var path = new List<Vector3>(steps + 1);
            float lastAlong = 0f;
            for (int s = 0; s <= steps; s++)
            {
                float t = s / (float)steps;
                float turn = t * turns;
                int k = Mathf.Min(Mathf.FloorToInt(turn), turnCount - 1);
                float extent = k < turnCount - 1 ? 1f : turns - (turnCount - 1);
                float along = Sample(advance, k, (turn - k) / Mathf.Max(extent, 1e-5f)) / advance[turnCount];
                // 行きつ戻りつしないよう、軸方向には必ず進ませる
                along = Mathf.Clamp(along, lastAlong, 1f);
                if (s == steps) along = 1f;
                lastAlong = along;

                float half = Mathf.Min(turn * 2f, liftCount);
                int h = Mathf.Min(Mathf.FloorToInt(half), liftCount - 1);
                float lifted = Mathf.Max(0f, Sample(lift, h, half - h)) * jitter * JITTER_LIFT * cableRadius * 2f;

                float angle = sign * turn * Mathf.PI * 2f;
                float radius = baseRadius + lifted;
                path.Add(p0 + axis * (height * along) + (u * Mathf.Cos(angle) + v * Mathf.Sin(angle)) * radius);
            }
            return path;
        }

        /// <summary>keys[k]〜keys[k + 1] のあいだを、前後の値も使ってなめらかに補う</summary>
        private static float Sample(float[] keys, int k, float t)
        {
            float p1 = keys[k];
            float p2 = keys[k + 1];
            float p0 = k > 0 ? keys[k - 1] : p1 * 2f - p2;
            float p3 = k + 2 < keys.Length ? keys[k + 2] : p2 * 2f - p1;
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        /// <summary>
        /// 表面の点と法線から、棒の太さを測る。法線の逆向きへ進んだ反対側の面までを直径とみなし、
        /// 軸の上の点（表面から半径ぶん内側）と半径を返す。反対側が見つからなければ false。
        /// </summary>
        public static bool MeasureRod(SurfaceCast cast, Vector3 surfacePoint, Vector3 normal, out Vector3 axisPoint, out float radius)
        {
            axisPoint = surfacePoint;
            radius = 0f;
            normal = normal.normalized;
            // 反対側の外から、こちらへ向けて撃つ。奥行きが足りないうちは棒の中から撃つことになり、当たらないか、手前の面に当たる
            for (float depth = MEASURE_FIRST_DEPTH; depth <= MEASURE_MAX_DEPTH; depth *= 1.5f)
            {
                Vector3 point, hitNormal;
                if (!cast(new Ray(surfacePoint - normal * depth, normal), depth, out point, out hitNormal)) continue;
                float thickness = Vector3.Dot(surfacePoint - point, normal);
                if (thickness < 0.001f) continue;
                radius = thickness * 0.5f;
                axisPoint = surfacePoint - normal * radius;
                return IsRodLike(cast, surfacePoint, normal, radius);
            }
            return false;
        }

        // 棒かどうかを見るとき、クリックした所から横へずらす量（半径に対する比）。直径より少し外
        private const float ROD_SIDE_OFFSET = 2.4f;

        /// <summary>
        /// 壁や箱の広い面ではなく、棒か。クリックした所から面に沿って直径ぶんほど横へずれると、
        /// 棒なら向かい合う 2 方向のどちらでも面が無くなる（丸い棒でも角柱でも、端に寄った所をクリックしても）。
        /// 4 つの向きを試して、そういう向きが 1 つも無ければ、広い面とみなす。
        /// </summary>
        private static bool IsRodLike(SurfaceCast cast, Vector3 surfacePoint, Vector3 normal, float radius)
        {
            Vector3 t1 = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 t2 = Vector3.Cross(normal, t1);
            float offset = radius * ROD_SIDE_OFFSET;
            // 面の手前から奥へ撃つ。クリックした面より半径の半分より深い所にしか当たらなければ、そこに面は無い
            float lift = Mathf.Max(radius, 0.005f);
            for (int k = 0; k < 4; k++)
            {
                float angle = k * Mathf.PI / 4f;
                Vector3 side = t1 * Mathf.Cos(angle) + t2 * Mathf.Sin(angle);
                if (IsOpen(cast, surfacePoint + side * offset, normal, lift, radius) &&
                    IsOpen(cast, surfacePoint - side * offset, normal, lift, radius)) return true;
            }
            return false;
        }

        private static bool IsOpen(SurfaceCast cast, Vector3 onPlane, Vector3 normal, float lift, float radius)
        {
            Vector3 point, hitNormal;
            if (!cast(new Ray(onPlane + normal * lift, -normal), lift + radius * 0.5f, out point, out hitNormal)) return true;
            return Vector3.Dot(onPlane - point, normal) > radius * 0.5f;
        }

        /// <summary>
        /// 棒の 2 か所（巻き始めと巻き終わり）から、巻きつけの中間点を作る。
        /// 巻き数は高さから決め、巻き始めは toward（ケーブルが来る側の点）のほうを向ける。
        /// </summary>
        public static CableControlPoint Create(Vector3 axisStart, Vector3 axisEnd, float rodRadius, Vector3 toward)
        {
            var cp = new CableControlPoint
            {
                position = axisStart,
                pinned = true,
                wrap = true,
                wrapEnd = axisEnd,
                wrapRadius = Mathf.Max(rodRadius, 0f),
                wrapJitter = 0.3f,
            };
            Vector3 axis = axisEnd - axisStart;
            cp.wrapTurns = Mathf.Clamp(Mathf.Round(axis.magnitude / DEFAULT_PITCH), 1f, 30f);
            Vector3 d = Vector3.ProjectOnPlane(toward - axisStart, axis);
            cp.wrapStartDirection = d.sqrMagnitude > 1e-8f ? d.normalized : ReferenceDirection(axis);
            return cp;
        }

        /// <summary>
        /// ケーブルの向きを逆にしたとき（始点と終点を入れ替えたとき）に、同じ螺旋を反対の端からたどるようにする。
        /// 巻き始めと巻き終わりを入れ替え、巻き始めの向きを、今の巻き終わりの向きにする。
        /// 螺旋の向き（右巻き・左巻き）は、どちらの端からたどっても変わらないので、巻き数の符号はそのまま
        /// </summary>
        public static void Reverse(CableControlPoint cp)
        {
            if (!IsValid(cp)) return;
            Vector3 axis = (cp.wrapEnd - cp.position).normalized;
            Vector3 u = StartDirection(cp);
            float angle = cp.wrapTurns * 360f;
            Vector3 endDirection = Quaternion.AngleAxis(angle, axis) * u;
            Vector3 keep = cp.position;
            cp.position = cp.wrapEnd;
            cp.wrapEnd = keep;
            cp.wrapStartDirection = endDirection;
        }

        // 巻き数の初期値を決めるときの、1 巻きで進む長さ (m)
        public const float DEFAULT_PITCH = 0.15f;
    }
}
#endif
