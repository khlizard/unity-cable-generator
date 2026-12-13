#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ケーブル用の Collider。Collider の無い机や機材に、ケーブルを置く・乗せるためだけの Collider を付ける。
    /// VRChat のワールドでは、乗り上げてしまうので細かい機材に Collider を付けないことが多い。
    /// 相手の物そのものは変えず、子に「Cable Collider」というオブジェクトを作って、同じメッシュの MeshCollider を付ける。
    /// タグは EditorOnly（ビルドに入らないので、アップロードしたワールドには残らない）、
    /// レイヤーは Walkthrough（プレイヤーが通り抜ける。エディターの Play でも乗り上げない）。
    /// </summary>
    public static class CableProxyCollider
    {
        public const string NAME = "Cable Collider";
        public const string TAG = "EditorOnly";
        // VRChat の Walkthrough（プレイヤーと衝突しない）。CableSettings の既定の衝突レイヤーに入っている
        public const int PREFERRED_LAYER = 17;

        /// <summary>このツールが付けた、ケーブル用の Collider か</summary>
        public static bool IsProxy(GameObject go)
        {
            return go != null && go.name == NAME && go.CompareTag(TAG) && go.GetComponent<MeshCollider>() != null;
        }

        /// <summary>付けるレイヤー。衝突レイヤーに Walkthrough が入っていればそれ、無ければ衝突レイヤーのうち番号がいちばん小さいもの</summary>
        public static int PickLayer(LayerMask mask)
        {
            if ((mask.value & (1 << PREFERRED_LAYER)) != 0) return PREFERRED_LAYER;
            for (int layer = 0; layer < 32; layer++)
            {
                if ((mask.value & (1 << layer)) != 0) return layer;
            }
            return 0;
        }

        /// <summary>
        /// この物に、ケーブルが当たる Collider が無い理由（知らせに出す言い方）。当たる Collider があれば null。
        /// 子に付いたケーブル用の Collider も、当たる Collider に数える
        /// </summary>
        public static string WhyNotSolid(GameObject go, LayerMask mask)
        {
            if (go == null) return null;
            Collider[] colliders = go.GetComponentsInChildren<Collider>();
            bool any = false, trigger = false, layer = false;
            foreach (Collider collider in colliders)
            {
                if (!collider.enabled) continue;
                any = true;
                if (collider.isTrigger) { trigger = true; continue; }
                if ((mask.value & (1 << collider.gameObject.layer)) == 0) { layer = true; continue; }
                return null;
            }
            if (!any) return L.T("Collider がありません");
            if (layer) return L.F("Collider のレイヤー（{0}）が、衝突レイヤーに入っていません", LayerMask.LayerToName(go.layer));
            return trigger ? L.T("Collider が Trigger です") : L.T("Collider がありません");
        }

        /// <summary>
        /// target と、その子のメッシュに、ケーブル用の Collider を付ける（Undo できる）。付けた数を返す。
        /// すでに当たる Collider を持つメッシュ、ケーブル、すでに付いているメッシュは飛ばす
        /// </summary>
        /// <summary>留める点が乗っている物の名前（「Desk の Top」など）。面が見つからなければ null</summary>
        public static string SurfaceName(CableControlPoint cp, CableSettings settings)
        {
            if (cp == null || settings == null || cp.surfaceNormal.sqrMagnitude < 1e-6f) return null;
            Vector3 normal = cp.surfaceNormal.normalized;
            RaycastHit hit;
            if (!Physics.Raycast(cp.position + normal * 0.01f, -normal, out hit, settings.Radius + 0.06f, settings.collisionMask, QueryTriggerInteraction.Ignore)) return null;
            Transform owner = hit.collider.transform;
            if (IsProxy(owner.gameObject) && owner.parent != null) owner = owner.parent;
            return CablePenetrationCheck.DisplayName(owner);
        }

        public static int Add(GameObject target, LayerMask mask)
        {
            if (target == null) return 0;
            int layer = PickLayer(mask);
            int added = 0;
            foreach (MeshFilter filter in target.GetComponentsInChildren<MeshFilter>())
            {
                GameObject go = filter.gameObject;
                if (filter.sharedMesh == null || IsProxy(go) || FindProxy(go) != null) continue;
                if ((go.hideFlags & (HideFlags.HideInHierarchy | HideFlags.DontSaveInEditor)) != 0) continue;
                CableData cable;
                if (CableAssetBaker.TryFindAsset(go, out cable)) continue;
                if (HasOwnSolid(go, mask)) continue;
                var proxy = new GameObject(NAME);
                Undo.RegisterCreatedObjectUndo(proxy, "Add Cable Collider");
                proxy.transform.SetParent(go.transform, false);
                proxy.tag = TAG;
                proxy.layer = layer;
                proxy.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                added++;
            }
            if (added > 0) Physics.SyncTransforms();
            return added;
        }

        /// <summary>target と、その子に付いているケーブル用の Collider を外す（Undo できる）。外した数を返す</summary>
        public static int Remove(GameObject target)
        {
            if (target == null) return 0;
            var proxies = new List<GameObject>();
            foreach (MeshCollider collider in target.GetComponentsInChildren<MeshCollider>(true))
            {
                if (IsProxy(collider.gameObject)) proxies.Add(collider.gameObject);
            }
            foreach (GameObject proxy in proxies) Undo.DestroyObjectImmediate(proxy);
            if (proxies.Count > 0) Physics.SyncTransforms();
            return proxies.Count;
        }

        /// <summary>開いているシーンにある、ケーブル用の Collider すべて</summary>
        public static List<GameObject> FindAll()
        {
            var list = new List<GameObject>();
            foreach (MeshCollider collider in Object.FindObjectsOfType<MeshCollider>(true))
            {
                if (IsProxy(collider.gameObject)) list.Add(collider.gameObject);
            }
            return list;
        }

        // すり抜けを調べるとき、中心線をこの長さごとに区切る (m)
        private const float PASS_STEP = 0.03f;
        // すり抜けた所のこの近くに Collider があれば、数えない（見た目のメッシュと別に、当たり用の Collider を置いた物）(m)
        private const float PASS_NEAR_COLLIDER = 0.02f;

        /// <summary>
        /// ケーブルの中心線が通り抜けている、Collider の無い見えている物（机や機材）。なじませたあとに調べる。
        /// 突き抜けの判定は Collider しか見ないので、Collider の無い机をすり抜けて床へ落ちても気づけない。
        /// 両端の excludeStart・excludeEnd (m) は調べない（端子は機材に挿さっているのが正しい）
        /// </summary>
        public static List<GameObject> PassedThrough(Vector3[] positions, CableSettings settings, float excludeStart, float excludeEnd)
        {
            var passed = new List<GameObject>();
            if (positions == null || positions.Length < 2 || settings == null || !settings.environmentCollision) return passed;
            int mask = settings.collisionMask;
            var candidates = new List<MeshFilter>();
            foreach (MeshRenderer renderer in Object.FindObjectsOfType<MeshRenderer>())
            {
                GameObject go = renderer.gameObject;
                if (!renderer.enabled || (go.hideFlags & (HideFlags.HideInHierarchy | HideFlags.DontSaveInEditor)) != 0) continue;
                var filter = go.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                CableData cable;
                if (CableAssetBaker.TryFindAsset(go, out cable)) continue;
                if (HasOwnSolid(go, mask) || FindProxy(go) != null) continue;
                candidates.Add(filter);
            }
            if (candidates.Count == 0) return passed;
            float total = 0f;
            for (int i = 1; i < positions.Length; i++) total += Vector3.Distance(positions[i - 1], positions[i]);
            float travelled = 0f;
            Vector3 from = positions[0];
            float fromAt = 0f;
            for (int i = 1; i < positions.Length; i++)
            {
                travelled += Vector3.Distance(positions[i - 1], positions[i]);
                if (travelled - fromAt < PASS_STEP && i < positions.Length - 1) continue;
                Vector3 to = positions[i];
                bool inRange = fromAt >= excludeStart && travelled <= total - excludeEnd;
                float length = Vector3.Distance(from, to);
                if (inRange && length > 1e-5f)
                {
                    var ray = new Ray(from, (to - from) / length);
                    foreach (MeshFilter filter in candidates)
                    {
                        if (passed.Contains(filter.gameObject)) continue;
                        Bounds bounds = filter.GetComponent<MeshRenderer>().bounds;
                        float enter;
                        if (!bounds.Contains(from) && !(bounds.IntersectRay(ray, out enter) && enter <= length)) continue;
                        Vector3 point, normal;
                        if (!CableSceneQueries.RaycastMesh(ray, filter.sharedMesh, filter.transform.localToWorldMatrix, length, out point, out normal)) continue;
                        if (Physics.CheckSphere(point, PASS_NEAR_COLLIDER, mask, QueryTriggerInteraction.Ignore)) continue;
                        passed.Add(filter.gameObject);
                    }
                }
                from = to;
                fromAt = travelled;
            }
            return passed;
        }

        /// <summary>go のすぐ下に付いている、ケーブル用の Collider（無ければ null）</summary>
        public static GameObject FindProxy(GameObject go)
        {
            foreach (Transform child in go.transform)
            {
                if (IsProxy(child.gameObject)) return child.gameObject;
            }
            return null;
        }

        /// <summary>go 自身に、ケーブルが当たる Collider が付いているか</summary>
        private static bool HasOwnSolid(GameObject go, LayerMask mask)
        {
            if ((mask.value & (1 << go.layer)) == 0) return false;
            foreach (Collider collider in go.GetComponents<Collider>())
            {
                if (collider.enabled && !collider.isTrigger) return true;
            }
            return false;
        }
    }
}
#endif
