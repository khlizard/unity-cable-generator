#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 留めた点と点の間で、ケーブルが面から浮いていないかを調べる。
    /// 面が変わる所（机の脚 → 天板の縁 → 天板の上）では、間のケーブルが物から離れて輪になることがある。
    /// 形は直さず、どの間がどれだけ浮いているかを返すだけ（知らせと、テストで使う）。
    /// </summary>
    public static class CableFloatCheck
    {
        /// <summary>浮いている 1 つの間（留めた点 fromPoint と toPoint の間）</summary>
        public struct Span
        {
            public int fromPoint;      // 手前の留める点（制御点の番号）
            public int toPoint;        // 先の留める点
            public float gap;          // ケーブルの表面から、いちばん近い物の面までの距離の最大 (m)
            public float length;       // 許す距離より浮いている長さ (m)
            public Vector3 position;   // いちばん浮いている所
        }

        // 近くの物を探す範囲 (m)。これより遠ければ、この距離だけ浮いているとみなす
        private const float REACH = 0.5f;

        private static readonly Collider[] overlapBuffer = new Collider[32];
        private static readonly Vector3[] AXES =
        {
            Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back,
        };

        /// <summary>
        /// 隣り合う留める点の間ごとに、ケーブルの表面が面から tolerance (m) より離れている所を調べる。
        /// positions はワールド座標の中心線、controlPoints もワールド座標。浮いている間だけを返す
        /// </summary>
        public static List<Span> Find(Vector3[] positions, List<CableControlPoint> controlPoints, CableSettings settings, float tolerance)
        {
            var spans = new List<Span>();
            if (positions == null || positions.Length < 2 || controlPoints == null || settings == null) return spans;
            if (!settings.environmentCollision || settings.collisionMask == 0) return spans;
            Physics.SyncTransforms();
            float radius = settings.Radius;
            int search = 0;
            for (int i = 1; i < controlPoints.Count; i++)
            {
                CableControlPoint a = controlPoints[i - 1];
                CableControlPoint b = controlPoints[i];
                if (a.fastener == CableFastenerType.None || b.fastener == CableFastenerType.None) continue;
                int from = Nearest(positions, a.position, search);
                int to = Nearest(positions, b.position, from);
                search = to;
                var span = new Span { fromPoint = i - 1, toPoint = i };
                for (int k = from + 1; k < to; k++)
                {
                    float gap = Mathf.Max(0f, SurfaceDistance(positions[k], a.surfaceNormal, b.surfaceNormal, settings.collisionMask) - radius);
                    if (gap > tolerance) span.length += Vector3.Distance(positions[k - 1], positions[k]);
                    if (gap > span.gap)
                    {
                        span.gap = gap;
                        span.position = positions[k];
                    }
                }
                if (span.gap > tolerance) spans.Add(span);
            }
            return spans;
        }

        /// <summary>いちばん浮いている距離 (m)。浮いている間が無ければ 0</summary>
        public static float MaxGap(List<Span> spans)
        {
            float max = 0f;
            if (spans != null) foreach (Span span in spans) max = Mathf.Max(max, span.gap);
            return max;
        }

        /// <summary>知らせる文。浮いている間が無ければ null</summary>
        public static string Describe(List<Span> spans)
        {
            if (spans == null || spans.Count == 0) return null;
            Span worst = spans[0];
            foreach (Span span in spans) if (span.gap > worst.gap) worst = span;
            return L.F("留めた点の間で、ケーブルが面から {0:0} cm 浮いています（Scene ビューの橙の印の所）。間の面にも留めると沿います。", worst.gap * 100f);
        }

        /// <summary>start より後ろで、target にいちばん近い点の番号</summary>
        private static int Nearest(Vector3[] positions, Vector3 target, int start)
        {
            int best = start;
            float bestDistance = float.MaxValue;
            for (int i = start; i < positions.Length; i++)
            {
                float d = (positions[i] - target).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }
            return best;
        }

        /// <summary>点から、いちばん近い物の面までの距離 (m)。近くに物が無ければ REACH</summary>
        private static float SurfaceDistance(Vector3 point, Vector3 normalA, Vector3 normalB, LayerMask mask)
        {
            float best = REACH;
            int found = Physics.OverlapSphereNonAlloc(point, REACH, overlapBuffer, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < found; i++)
            {
                Collider other = overlapBuffer[i];
                var mesh = other as MeshCollider;
                if (mesh != null && !mesh.convex)
                {
                    // 凸でないメッシュは ClosestPoint が使えない。留めた面の向きと、軸の 6 方向の光線で測る
                    best = Mathf.Min(best, RayDistance(other, point, -normalA, best));
                    best = Mathf.Min(best, RayDistance(other, point, -normalB, best));
                    foreach (Vector3 axis in AXES) best = Mathf.Min(best, RayDistance(other, point, axis, best));
                }
                else
                {
                    best = Mathf.Min(best, Vector3.Distance(point, other.ClosestPoint(point)));
                }
            }
            return best;
        }

        private static float RayDistance(Collider collider, Vector3 point, Vector3 direction, float reach)
        {
            if (direction.sqrMagnitude < 1e-6f || reach <= 0f) return reach;
            RaycastHit hit;
            return collider.Raycast(new Ray(point, direction.normalized), out hit, reach) ? hit.distance : reach;
        }
    }
}
#endif
