#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// Scene ビューのマウスの下を調べる処理（面・棒・差し込み口の目印・Collider の無い物）。シーンに問い合わせるだけで、データは書き換えない。
    /// </summary>
    internal static class CableSceneQueries
    {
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

        // 見えている面より、これより奥の Collider に当たったら、見えている物を通り抜けたとみなす (m)
        private const float PASS_THROUGH_DEPTH = 0.03f;

        /// <summary>
        /// マウスの下に見えている物が、ケーブルの当たる Collider を持たず、クリックが通り抜けるなら、その物。
        /// placedOn は、通り抜けた先（奥の Collider の物の名前。無ければ「高さ 0 の平面」か「仮の床」）。
        /// 見えている面のすぐ近くに Collider の面があれば（見た目のメッシュと別に、当たり用の Collider を置いた物）、通り抜けとはみなさない
        /// </summary>
        internal static GameObject FindUncollided(Vector2 mousePosition, CableSettings settings, out string placedOn)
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
        internal static GameObject PickTarget(Vector2 mousePosition, CableSettings settings)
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
        internal static Transform FindNearbyTerminal(GameObject picked, Vector3 point, float maxDistance)
        {
            var scopes = new List<List<Transform>>();
            CollectTerminalScopes(picked, scopes);
            return NearestTerminal(scopes, point, maxDistance);
        }

        /// <summary>
        /// picked から親を TERMINAL_SEARCH_PARENTS 段までたどり、段ごとに、その下にある目印（Transform だけで、子も無い空オブジェクト）を集める。
        /// 段が上がるほど範囲が広い（前の段の目印も含む）
        /// </summary>
        internal static void CollectTerminalScopes(GameObject picked, List<List<Transform>> scopes)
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
        internal static Transform FindTerminalOnRay(GameObject picked, Ray ray, Vector3 hitPoint, float maxDistance)
        {
            var scopes = new List<List<Transform>>();
            CollectTerminalScopes(picked, scopes);
            return NearestTerminalOnRay(scopes, ray, hitPoint, maxDistance);
        }

        internal static Transform NearestTerminalOnRay(List<List<Transform>> scopes, Ray ray, Vector3 hitPoint, float maxDistance)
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
        internal static void FindTerminalsAround(GameObject picked, Vector3 point, float maxDistance, List<Transform> into)
        {
            var scopes = new List<List<Transform>>();
            CollectTerminalScopes(picked, scopes);
            into.Clear();
            TerminalsAround(scopes, point, maxDistance, into);
        }

        internal static void TerminalsAround(List<List<Transform>> scopes, Vector3 point, float maxDistance, List<Transform> into)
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
        /// 端を置いているあいだ、マウスを乗せる前から見せる差し込み口：all のうち、見ている側を向いているもの。
        /// 丸は物を透かして描くので、向こうを向いた口（機材の裏側）は出さない。eye はカメラの位置、
        /// 平行投影（orthographic）のときは viewForward（カメラの向き）で見る
        /// </summary>
        internal static void PortsFacing(List<Transform> all, Vector3 eye, Vector3 viewForward, bool orthographic, List<Transform> into)
        {
            into.Clear();
            foreach (Transform t in all)
            {
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                Vector3 toEye = orthographic ? -viewForward : eye - t.position;
                if (Vector3.Dot(t.forward, toEye) <= 0f) continue;
                into.Add(t);
            }
        }

        /// <summary>マウスの下の面を探す。Collider がなければ仮の床（なければ高さ 0 の平面）に置く。</summary>
        internal static bool TryPick(Vector2 mousePosition, CableSettings settings, out Vector3 point, out Vector3 normal)
        {
            bool onCollider;
            return TryPick(mousePosition, settings, out point, out normal, out onCollider);
        }

        /// <param name="onCollider">Collider の面に当たったら true（仮の床や高さ 0 の平面なら false）</param>
        internal static bool TryPick(Vector2 mousePosition, CableSettings settings, out Vector3 point, out Vector3 normal, out bool onCollider)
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

        /// <summary>マウスの下に見えている物。このツールのプレビューのような、隠しオブジェクトは飛ばす</summary>
        internal static GameObject PickVisible(Vector2 mousePosition)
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
        internal static bool TryPickSurface(Vector2 mousePosition, out GameObject target, out Vector3 point, out Vector3 normal)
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
        internal static bool TryPickRod(Ray ray, GameObject picked, CableSettings settings,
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
    }
}
#endif
