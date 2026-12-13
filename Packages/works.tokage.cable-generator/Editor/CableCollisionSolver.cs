#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ケーブルとシーンの Collider（と仮の床）との衝突を解く。
    /// 粒子を球とみなし、Physics.ComputePenetration で押し出す。摩擦も位置の補正として入れる。
    /// </summary>
    public class CableCollisionSolver : IDisposable
    {
        private const float KINETIC_RATIO = 0.8f;
        private const int MAX_COLLIDERS_PER_PARTICLE = 8;

        private readonly bool useColliders;
        private readonly bool useFloor;
        private readonly float floorY;
        private readonly int mask;

        // ComputePenetration に渡すための球（シーンには保存されない）
        private GameObject probeObject;
        private SphereCollider probe;

        private readonly Collider[] overlapBuffer = new Collider[32];
        // 粒子ごとの近くの Collider（ステップごとに作り直す）
        private Collider[] cache = new Collider[0];
        private int[] cacheCount = new int[0];

        public CableCollisionSolver(CableSettings settings)
        {
            useColliders = settings.environmentCollision;
            useFloor = settings.useFloorPlane;
            floorY = settings.floorHeight;
            mask = settings.collisionMask;
            if (useColliders)
            {
                probeObject = EditorUtility.CreateGameObjectWithHideFlags("__CableProbe", HideFlags.HideAndDontSave, typeof(SphereCollider));
                probeObject.transform.position = new Vector3(0f, -5000f, 0f);
                probe = probeObject.GetComponent<SphereCollider>();
                Physics.SyncTransforms();
            }
        }

        public bool Active => useColliders || useFloor;

        public void Dispose()
        {
            if (probeObject != null) UnityEngine.Object.DestroyImmediate(probeObject);
            probeObject = null;
            probe = null;
        }

        /// <summary>初期形状用: 真下の面の高さを返す（Collider と仮の床の高いほう）</summary>
        public static CableShapeInitializer.GroundSampler CreateGroundSampler(CableSettings settings)
        {
            bool colliders = settings.environmentCollision;
            bool floor = settings.useFloorPlane;
            float floorHeight = settings.floorHeight;
            int layerMask = settings.collisionMask;
            if (!colliders && !floor) return null;
            if (colliders) Physics.SyncTransforms();
            return (Vector3 position, float fromY, out float groundY) =>
            {
                bool found = false;
                groundY = 0f;
                if (colliders)
                {
                    RaycastHit hit;
                    var origin = new Vector3(position.x, fromY, position.z);
                    if (Physics.Raycast(origin, Vector3.down, out hit, 1000f, layerMask, QueryTriggerInteraction.Ignore))
                    {
                        groundY = hit.point.y;
                        found = true;
                    }
                }
                if (floor && floorHeight <= fromY && (!found || floorHeight > groundY))
                {
                    groundY = floorHeight;
                    found = true;
                }
                return found;
            };
        }

        // 物の中かどうかを調べる球の半径。面に載っているだけの点（中心は面から半径ぶん離れている）は当たらない
        private const float INSIDE_PROBE_RADIUS = 0.0005f;

        /// <summary>初期形状用: 点が Collider の中にあるかを返す（Collider との衝突が OFF なら null）</summary>
        public static CableShapeInitializer.ObstacleTest CreateObstacleTest(CableSettings settings)
        {
            if (!settings.environmentCollision) return null;
            int layerMask = settings.collisionMask;
            Physics.SyncTransforms();
            return position => Physics.CheckSphere(position, INSIDE_PROBE_RADIUS, layerMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>各粒子の近くにある Collider を集める（1 ステップに 1 回）</summary>
        public void RefreshCache(Vector3[] pos, int count, float queryRadius)
        {
            if (!useColliders) return;
            if (cacheCount.Length < count)
            {
                cacheCount = new int[count];
                cache = new Collider[count * MAX_COLLIDERS_PER_PARTICLE];
            }
            for (int i = 0; i < count; i++)
            {
                int found = Physics.OverlapSphereNonAlloc(pos[i], queryRadius, overlapBuffer, mask, QueryTriggerInteraction.Ignore);
                int stored = 0;
                for (int k = 0; k < found && stored < MAX_COLLIDERS_PER_PARTICLE; k++)
                {
                    Collider c = overlapBuffer[k];
                    if (c == probe) continue;
                    cache[i * MAX_COLLIDERS_PER_PARTICLE + stored] = c;
                    stored++;
                }
                cacheCount[i] = stored;
            }
        }

        /// <summary>
        /// 粒子とセグメントの中点を面の外へ押し出す。戻り値は接触した数。
        /// contactBuffer を渡すと、粒子ごとの「面の向き × めり込み量」を入れて返す。
        /// </summary>
        public int Solve(Vector3[] pos, Vector3[] prev, float[] invMass, int count, float radius, float friction,
            Vector3[] contactBuffer = null)
        {
            if (contactBuffer != null) System.Array.Clear(contactBuffer, 0, count);
            if (!Active) return 0;
            if (useColliders && probe != null) probe.radius = radius;
            int contacts = 0;

            // 粒子
            for (int i = 0; i < count; i++)
            {
                if (invMass[i] <= 0f) continue;
                Vector3 p = pos[i];
                Vector3 normal;
                float depth;
                if (!Resolve(ref p, i, -1, radius, out normal, out depth)) continue;
                contacts++;
                if (contactBuffer != null) contactBuffer[i] = normal * depth;
                pos[i] = ApplyFriction(p, prev[i], normal, depth, friction);
            }

            // セグメントの中点（机の縁のような角が粒子の間をすり抜けるのを防ぐ）
            for (int i = 0; i < count - 1; i++)
            {
                float w0 = invMass[i];
                float w1 = invMass[i + 1];
                float wSum = (w0 + w1) * 0.25f;
                if (wSum <= 0f) continue;
                Vector3 mid = (pos[i] + pos[i + 1]) * 0.5f;
                Vector3 p = mid;
                Vector3 normal;
                float depth;
                if (!Resolve(ref p, i, i + 1, radius, out normal, out depth)) continue;
                Vector3 corr = p - mid;
                pos[i] += corr * (0.5f * w0 / wSum);
                pos[i + 1] += corr * (0.5f * w1 / wSum);
            }
            return contacts;
        }

        /// <summary>摩擦: 面に沿った移動（prev から p まで）を、めり込み量に比例して打ち消す</summary>
        public static Vector3 ApplyFriction(Vector3 p, Vector3 prev, Vector3 normal, float depth, float friction)
        {
            if (friction <= 0f) return p;
            Vector3 move = p - prev;
            Vector3 tangent = move - normal * Vector3.Dot(move, normal);
            float tl = tangent.magnitude;
            if (tl <= 1e-9f) return p;
            if (tl <= friction * depth) return p - tangent;
            return p - tangent * Mathf.Min(1f, friction * KINETIC_RATIO * depth / tl);
        }

        /// <summary>球 1 つを押し出す。cacheA / cacheB は近くの Collider を引く粒子番号（B は -1 で省略）。</summary>
        private bool Resolve(ref Vector3 p, int cacheA, int cacheB, float radius, out Vector3 normal, out float depth)
        {
            Vector3 total = Vector3.zero;
            bool hit = false;
            if (useColliders && probe != null)
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    int index = pass == 0 ? cacheA : cacheB;
                    if (index < 0 || index >= cacheCount.Length) continue;
                    int n = cacheCount[index];
                    for (int k = 0; k < n; k++)
                    {
                        Collider c = cache[index * MAX_COLLIDERS_PER_PARTICLE + k];
                        if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) continue;
                        Vector3 dir;
                        float dist;
                        Transform t = c.transform;
                        if (Physics.ComputePenetration(probe, p, Quaternion.identity, c, t.position, t.rotation, out dir, out dist) && dist > 0f)
                        {
                            Vector3 corr = dir * dist;
                            p += corr;
                            total += corr;
                            hit = true;
                        }
                    }
                }
            }
            if (useFloor)
            {
                float d = floorY + radius - p.y;
                if (d > 0f)
                {
                    p.y += d;
                    total.y += d;
                    hit = true;
                }
            }
            depth = total.magnitude;
            if (!hit || depth < 1e-10f)
            {
                normal = Vector3.up;
                depth = 0f;
                return false;
            }
            normal = total / depth;
            return true;
        }
    }
}
#endif
