#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ケーブルの中心線が、机や機材などの Collider を突き抜けていないかを調べる。
    /// なじませる計算は、物の中に入った点を近い側へ押し出すので、薄い天板を突き抜けた形はそのまま落ち着くことがある。
    /// 形は直さず、突き抜けている所を知らせるだけ（直すのは使う人：固定の中間点を足すか、端を置き直す）。
    /// </summary>
    public static class CablePenetrationCheck
    {
        /// <summary>突き抜けている 1 か所</summary>
        public struct Hit
        {
            public Vector3 position;   // 突き抜けている区間の真ん中
            public string objectName;  // 突き抜けている物の名前
        }

        /// <summary>知らせに出す名前。機材の部品（子）なら「Mixer の Top」のように、親の名前も付ける（「Top」だけではどの機材か分からない）</summary>
        internal static string DisplayName(Transform transform)
        {
            if (transform == null) return "";
            return transform.parent != null ? L.F("{0} の {1}", transform.parent.name, transform.name) : transform.name;
        }

        // 調べる点の数の上限（長いケーブルでも重くならないように）
        private const int MAX_SAMPLES = 4000;
        // 中心線が、半径のこの割合より深く物の中に入っていたら突き抜けとみなす。
        // 机の縁をまたいで垂れた形では、粒子のあいだを結んだ線が角を数 mm かすめる（半径の半分ほど）。それは数えない
        private const float DEPTH_RATIO = 0.75f;
        private const float MIN_DEPTH = 0.001f;
        // 深さを測るための小さな球の半径
        private const float PROBE_RADIUS = 0.0005f;

        private static readonly Collider[] overlapBuffer = new Collider[8];
        private static readonly RaycastHit[] rayBuffer = new RaycastHit[16];
        private static readonly Vector3[] RAY_DIRECTIONS =
        {
            Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back,
        };

        /// <summary>
        /// 中心線を半径ごとに調べ、物の中に深く入っている区間を返す（続いている区間は 1 か所にまとめる）。
        /// 両端の excludeStart・excludeEnd (m) は調べない（端子は機材の面に挿さっているのが正しい）
        /// </summary>
        public static List<Hit> Find(Vector3[] positions, CableSettings settings, float excludeStart, float excludeEnd)
        {
            var hits = new List<Hit>();
            if (positions == null || positions.Length < 2 || settings == null || settings.collisionMask == 0) return hits;
            float radius = settings.Radius;
            float total = 0f;
            for (int i = 1; i < positions.Length; i++) total += Vector3.Distance(positions[i - 1], positions[i]);
            if (total <= excludeStart + excludeEnd) return hits;
            float step = Mathf.Max(radius, total / MAX_SAMPLES, 0.001f);
            float minDepth = Mathf.Max(radius * DEPTH_RATIO, MIN_DEPTH);

            Physics.SyncTransforms();
            List<MeshCollider> meshes = CollectConcaveMeshes(settings.collisionMask);
            // 深さを測る球（ComputePenetration に渡すだけで、置き場所は使わない）
            var probeObject = new GameObject("CablePenetrationProbe") { hideFlags = HideFlags.HideAndDontSave };
            probeObject.transform.position = new Vector3(0f, -100000f, 0f);
            var probe = probeObject.AddComponent<SphereCollider>();
            probe.radius = PROBE_RADIUS;
            try
            {
                bool inside = false;
                float runStart = 0f;
                string runName = null;
                float travelled = 0f;
                for (int i = 1; i < positions.Length; i++)
                {
                    Vector3 a = positions[i - 1];
                    Vector3 b = positions[i];
                    float length = Vector3.Distance(a, b);
                    int count = Mathf.Max(1, Mathf.CeilToInt(length / step));
                    for (int k = (i == 1 ? 0 : 1); k <= count; k++)
                    {
                        float t = (float)k / count;
                        float s = travelled + length * t;
                        string name = null;
                        if (s >= excludeStart && s <= total - excludeEnd)
                        {
                            name = DeepInside(Vector3.Lerp(a, b, t), minDepth, settings.collisionMask, probe, meshes);
                        }
                        if (name != null && !inside)
                        {
                            inside = true;
                            runStart = s;
                            runName = name;
                        }
                        else if (name == null && inside)
                        {
                            inside = false;
                            hits.Add(new Hit { position = PointAt(positions, (runStart + s) * 0.5f), objectName = runName });
                        }
                    }
                    travelled += length;
                }
                if (inside) hits.Add(new Hit { position = PointAt(positions, (runStart + total) * 0.5f), objectName = runName });
            }
            finally
            {
                Object.DestroyImmediate(probeObject);
            }
            return hits;
        }

        /// <summary>点が、どれかの物の中に minDepth より深く入っていれば、その物の名前。入っていなければ null</summary>
        private static string DeepInside(Vector3 point, float minDepth, LayerMask mask, SphereCollider probe, List<MeshCollider> meshes)
        {
            // 箱・球・カプセル・凸のメッシュ：外へ押し出す距離が、そのまま深さになる
            int found = Physics.OverlapSphereNonAlloc(point, PROBE_RADIUS, overlapBuffer, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < found; i++)
            {
                Collider other = overlapBuffer[i];
                if (other == probe) continue;
                var mesh = other as MeshCollider;
                if (mesh != null && !mesh.convex) continue;
                Vector3 direction;
                float distance;
                if (Physics.ComputePenetration(probe, point, Quaternion.identity,
                        other, other.transform.position, other.transform.rotation, out direction, out distance) &&
                    distance - PROBE_RADIUS >= minDepth)
                {
                    return DisplayName(other.transform);
                }
            }
            // 凸でないメッシュは面の集まりで、中に入った点は上の調べ方では見つからない。光線で中か外かと深さを測る
            foreach (MeshCollider mesh in meshes)
            {
                if (mesh == null || !mesh.bounds.Contains(point)) continue;
                if (InsideMesh(mesh, point, minDepth)) return DisplayName(mesh.transform);
            }
            return null;
        }

        /// <summary>
        /// 閉じたメッシュの中に、minDepth より深く入っているか。
        /// 中にいれば、どの向きの光線も最初に面の裏側に当たる。どれかの向きで minDepth より近くに面があれば、浅いとみなす
        /// </summary>
        private static bool InsideMesh(MeshCollider mesh, Vector3 point, float minDepth)
        {
            bool previous = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            try
            {
                float reach = mesh.bounds.size.magnitude + 0.01f;
                int mask = 1 << mesh.gameObject.layer;
                bool backFace = false;
                foreach (Vector3 direction in RAY_DIRECTIONS)
                {
                    int count = Physics.RaycastNonAlloc(new Ray(point, direction), rayBuffer, reach, mask, QueryTriggerInteraction.Ignore);
                    float nearest = float.MaxValue;
                    Vector3 normal = Vector3.zero;
                    for (int i = 0; i < count; i++)
                    {
                        if (rayBuffer[i].collider != mesh || rayBuffer[i].distance >= nearest) continue;
                        nearest = rayBuffer[i].distance;
                        normal = rayBuffer[i].normal;
                    }
                    if (nearest == float.MaxValue) return false;          // 抜けた向きがある：外にいる（または開いたメッシュ）
                    if (nearest < minDepth) return false;                 // 面が近い：浅い
                    if (Vector3.Dot(normal, direction) <= 0f) return false; // 最初に表の面に当たった：外にいる
                    backFace = true;
                }
                return backFace;
            }
            finally
            {
                Physics.queriesHitBackfaces = previous;
            }
        }

        /// <summary>調べる対象の、凸でないメッシュの Collider（有効で、衝突レイヤーに入っているもの）</summary>
        private static List<MeshCollider> CollectConcaveMeshes(LayerMask mask)
        {
            var list = new List<MeshCollider>();
            foreach (MeshCollider mesh in Object.FindObjectsOfType<MeshCollider>())
            {
                if (!mesh.enabled || mesh.convex || mesh.isTrigger || mesh.sharedMesh == null) continue;
                if ((mask.value & (1 << mesh.gameObject.layer)) == 0) continue;
                list.Add(mesh);
            }
            return list;
        }

        /// <summary>中心線の、始点から s (m) の位置</summary>
        private static Vector3 PointAt(Vector3[] positions, float s)
        {
            for (int i = 1; i < positions.Length; i++)
            {
                float length = Vector3.Distance(positions[i - 1], positions[i]);
                if (s <= length) return Vector3.Lerp(positions[i - 1], positions[i], length > 0f ? s / length : 0f);
                s -= length;
            }
            return positions[positions.Length - 1];
        }

        /// <summary>
        /// 知らせる文。突き抜けが無ければ null。
        /// settled が false（置いた直後の形）なら、まずなじませるよう勧める（なじませると抜けることが多い）
        /// </summary>
        public static string Describe(List<Hit> hits, bool settled)
        {
            if (hits == null || hits.Count == 0) return null;
            var names = new List<string>();
            foreach (Hit hit in hits)
            {
                if (!names.Contains(hit.objectName)) names.Add(hit.objectName);
            }
            string what = names.Count == 1 ? L.F("「{0}」", names[0]) : L.F("「{0}」など", names[0]);
            string head = L.F("ケーブルが{0}を突き抜けています（{1} か所。Scene ビューの赤い印の所で、物の名前も出ています）。", what, hits.Count);
            if (!settled) return L.F("{0}まず「重力でなじませる」を押してください。抜けないときは、赤い印の外側に中間点を足します。", head);
            // 1 文にする。手順が長いと読まれない。固定は要らないことが多いので書かない（要るときはマニュアル）。ボタンはウィンドウが下に出す
            return L.F("{0}赤い印の外側（突き抜けている物の外。手前や上）に中間点を足すと、よけて通ります。", head);
        }
    }
}
#endif
