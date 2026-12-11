#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// シーンにある、ほかの保存したケーブル。なじませるケーブルから見ると動かない相手で、
    /// 重なった所は押し出される（あとから引いたケーブルが、先にあるケーブルの上に乗る）。
    /// 相手は中心線の線分と太さで持つ。Collider は付けない。
    /// </summary>
    public class CableNeighbors
    {
        /// <summary>相手にしないケーブル（スクリプトで、同じ呼び出しのケーブルを相手にしないときに使う）</summary>
        public static readonly HashSet<GameObject> ignored = new HashSet<GameObject>();

        private struct Segment
        {
            public Vector3 a;
            public Vector3 b;
            public float radius;
        }

        private readonly List<Segment> segments = new List<Segment>();
        private readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();
        private float maxLength;
        private float maxRadius;
        private float cellSize;
        private Bounds bounds;
        private bool built;

        /// <summary>相手の線分の数</summary>
        public int Count => segments.Count;

        /// <summary>
        /// シーンの保存したケーブルを集める。positions（ワールド座標）のケーブルが届かない所にある線分は入れない。
        /// 相手が 1 本も無ければ null。
        /// </summary>
        /// <param name="self">編集中のケーブル自身（GameObject か CableData）。相手に入れない</param>
        public static CableNeighbors Collect(Vector3[] positions, CableSettings settings, Object self)
        {
            if (positions == null || positions.Length < 2) return null;
            Bounds region = new Bounds(positions[0], Vector3.zero);
            for (int i = 1; i < positions.Length; i++) region.Encapsulate(positions[i]);
            // 両端は動かないので、ケーブルは今の範囲から全長より遠くへは行かない
            region.Expand(2f * (settings.cableLength + 0.1f));

            CableNeighbors result = null;
            foreach (MeshFilter filter in Object.FindObjectsOfType<MeshFilter>())
            {
                GameObject go = filter.gameObject;
                if (go == self || ignored.Contains(go) || (go.hideFlags & HideFlags.HideInHierarchy) != 0) continue;
                CableData asset;
                if (!CableAssetBaker.TryFindAsset(go, out asset) || asset == self || !asset.HasShape) continue;
                Vector3[] path;
                float halfWidth, radius;
                if (!CableFollow.TryGetCable(go, out path, out halfWidth, out radius) || path.Length < 2) continue;
                if (result == null) result = new CableNeighbors();
                result.Add(path, radius, halfWidth, region);
            }
            return result != null && result.Count > 0 ? result : null;
        }

        /// <summary>
        /// 相手のケーブルを 1 本足す。halfWidth が radius より大きければ 3 本並びとみなし、横に並んだ 3 本の線として入れる
        /// </summary>
        public void Add(IList<Vector3> path, float radius, float halfWidth, Bounds? region = null)
        {
            if (path == null || path.Count < 2 || radius <= 0f) return;
            built = false;
            if (halfWidth <= radius * 1.01f)
            {
                AddLine(path, Vector3.zero, 0f, radius, region);
                return;
            }
            // 3 本並びは、メッシュと同じに「上 × 進む向き」の向きへ並べる
            float pitch = halfWidth - radius;
            AddLine(path, Vector3.zero, 0f, radius, region);
            AddLine(path, Vector3.up, pitch, radius, region);
            AddLine(path, Vector3.up, -pitch, radius, region);
        }

        private void AddLine(IList<Vector3> path, Vector3 up, float offset, float radius, Bounds? region)
        {
            Vector3 lastSide = Vector3.right;
            Vector3 previous = Vector3.zero;
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 p = path[i];
                if (offset != 0f)
                {
                    Vector3 t = path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)];
                    Vector3 side = Vector3.Cross(up, t);
                    if (side.sqrMagnitude > 1e-10f) lastSide = side.normalized;
                    p += lastSide * offset;
                }
                if (i > 0)
                {
                    bool near = !region.HasValue || region.Value.Contains(p) || region.Value.Contains(previous);
                    if (near)
                    {
                        segments.Add(new Segment { a = previous, b = p, radius = radius });
                        maxLength = Mathf.Max(maxLength, Vector3.Distance(previous, p));
                        maxRadius = Mathf.Max(maxRadius, radius);
                    }
                }
                previous = p;
            }
        }

        private static long Key(int x, int y, int z)
        {
            unchecked
            {
                return ((long)(x & 0x1FFFFF) << 42) | ((long)(y & 0x1FFFFF) << 21) | (long)(z & 0x1FFFFF);
            }
        }

        private void Build(float movingLength, float movingReach)
        {
            cells.Clear();
            cellSize = Mathf.Max(maxLength, movingLength) + 2f * (maxRadius + movingReach) + 0.001f;
            float inv = 1f / cellSize;
            for (int i = 0; i < segments.Count; i++)
            {
                Segment s = segments[i];
                Vector3 m = (s.a + s.b) * 0.5f;
                if (i == 0) bounds = new Bounds(s.a, Vector3.zero);
                bounds.Encapsulate(s.a);
                bounds.Encapsulate(s.b);
                long key = Key(Mathf.FloorToInt(m.x * inv), Mathf.FloorToInt(m.y * inv), Mathf.FloorToInt(m.z * inv));
                List<int> list;
                if (!cells.TryGetValue(key, out list))
                {
                    list = new List<int>();
                    cells.Add(key, list);
                }
                list.Add(i);
            }
            bounds.Expand(2f * cellSize);
            built = true;
        }

        /// <summary>
        /// ケーブルの線分のうち、相手に重なっているものを押し出す。戻り値は押し出した回数。
        /// </summary>
        /// <param name="radius">動かすケーブルの 1 本の線の半径</param>
        /// <param name="halfWidth">動かすケーブルの横幅の半分（3 本並びなら 3 本ぶん。ふつうは radius と同じ）</param>
        /// <param name="restLength">動かすケーブルの粒子の間隔</param>
        public int Solve(Vector3[] pos, Vector3[] prev, float[] invMass, int count, float radius, float halfWidth, float restLength, float friction)
        {
            if (segments.Count == 0 || count < 2 || radius <= 0f) return 0;
            halfWidth = Mathf.Max(halfWidth, radius);
            // 粒子の間隔は、伸びを見込んで少し長めに取る
            if (!built || cellSize < Mathf.Max(maxLength, restLength * 1.5f) + 2f * (maxRadius + halfWidth)) Build(restLength * 1.5f, halfWidth);
            float inv = 1f / cellSize;
            float extraWidth = halfWidth - radius;
            int pushed = 0;
            for (int i = 0; i < count - 1; i++)
            {
                if (invMass[i] <= 0f && invMass[i + 1] <= 0f) continue;
                Vector3 m = (pos[i] + pos[i + 1]) * 0.5f;
                if (!bounds.Contains(m)) continue;
                int cx = Mathf.FloorToInt(m.x * inv);
                int cy = Mathf.FloorToInt(m.y * inv);
                int cz = Mathf.FloorToInt(m.z * inv);
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            List<int> list;
                            if (!cells.TryGetValue(Key(cx + dx, cy + dy, cz + dz), out list)) continue;
                            for (int e = 0; e < list.Count; e++)
                            {
                                if (SolvePair(pos, prev, invMass, i, segments[list[e]], radius, extraWidth, friction)) pushed++;
                            }
                        }
                    }
                }
            }
            return pushed;
        }

        private static bool SolvePair(Vector3[] pos, Vector3[] prev, float[] invMass, int i, Segment other, float radius, float extraWidth, float friction)
        {
            float s, t;
            Vector3 c1, c2;
            float d2 = CableMath.ClosestPointsSegmentSegment(pos[i], pos[i + 1], other.a, other.b, out s, out t, out c1, out c2);
            float reach = radius + other.radius + extraWidth;
            if (d2 >= reach * reach) return false;

            float d = Mathf.Sqrt(d2);
            Vector3 n = d >= 1e-7f ? (c1 - c2) / d : Vector3.up;
            // 3 本並びは平たいので、横から当たるときだけ幅のぶんを足す
            float sum = radius + other.radius + extraWidth * (1f - Mathf.Abs(n.y));
            if (d >= sum) return false;

            // 中心線が相手の中まで入っているときは、上へ出す。初期形状は相手を貫いて始まるので、
            // 下や横へ押すと、床と相手にはさまれて抜けられない
            float deep = Mathf.Max(other.radius, 0.5f * sum);
            if (d < deep)
            {
                if (n.y < 0f) n.y = -n.y;
                n = (n + Vector3.up * (1f - d / deep)).normalized;
            }

            float pen = sum - d;
            float b0 = 1f - s;
            float b1 = s;
            float w0 = invMass[i];
            float w1 = invMass[i + 1];
            float wSum = w0 * b0 * b0 + w1 * b1 * b1;
            if (wSum < 1e-9f) return false;

            float k = pen / wSum;
            pos[i] += n * (k * b0 * w0);
            pos[i + 1] += n * (k * b1 * w1);

            // 摩擦：相手は動かないので、接触点のすべる動きを減らす
            if (friction > 0f && prev != null)
            {
                Vector3 rel = b0 * (pos[i] - prev[i]) + b1 * (pos[i + 1] - prev[i + 1]);
                Vector3 relT = rel - n * Vector3.Dot(rel, n);
                float relMag = relT.magnitude;
                if (relMag > 1e-9f)
                {
                    Vector3 cancel = relT * Mathf.Min(1f, friction * pen / relMag);
                    float kc = 1f / wSum;
                    pos[i] -= cancel * (kc * b0 * w0);
                    pos[i + 1] -= cancel * (kc * b1 * w1);
                }
            }
            return true;
        }

        /// <summary>
        /// 検証用：ケーブルと相手の表面どうしのすき間の最小値（総当たり）。負なら、その深さだけ重なっている。
        /// index には、いちばん近い線分の番号が入る
        /// </summary>
        public float MinClearance(Vector3[] pos, int count, float radius, out int index)
        {
            float min = float.PositiveInfinity;
            index = -1;
            for (int i = 0; i < count - 1; i++)
            {
                for (int j = 0; j < segments.Count; j++)
                {
                    float s, t;
                    Vector3 c1, c2;
                    float d2 = CableMath.ClosestPointsSegmentSegment(pos[i], pos[i + 1], segments[j].a, segments[j].b, out s, out t, out c1, out c2);
                    float clearance = Mathf.Sqrt(d2) - radius - segments[j].radius;
                    if (clearance < min)
                    {
                        min = clearance;
                        index = i;
                    }
                }
            }
            return min;
        }
    }
}
#endif
