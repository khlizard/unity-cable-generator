#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>留め具を 1 つ置く場所（メッシュと同じ座標系）</summary>
    [System.Serializable]
    public struct CableFastenerPlacement
    {
        public CableFastenerType type;
        public Vector3 surfacePoint;    // 留めた面の上の点（ケーブルの真下）
        public Vector3 normal;          // 面の法線
        public Vector3 direction;       // ケーブルが通る向き（面に沿う）
        // 束ねて留めたとき：ゼロでなければ、束の反対の端のケーブルの中心（面の上）へのベクトル。留め具は、そこまでをまとめてまたぐ
        public Vector3 cover;
        public float coverRadius;       // またぐケーブルのうち、いちばん太いものの半径
        public float coverHalfWidth;    // 束の反対の端のケーブルの、横幅の半分
    }

    /// <summary>
    /// 留め具（テープの帯、クリップ）のメッシュを作る。端子と同じサブメッシュに入れ、端子のテクスチャの単色の帯を使う
    /// （マテリアルを増やさない）。面の表だけを作る。
    /// </summary>
    public static class CableFastenerBuilder
    {
        // 面とのすき間 (m)。面と重なってちらつかないように浮かせる
        private const float LIFT = 0.0006f;
        // テープが面に貼りつく、片側の長さ (m) の下限
        private const float TAPE_LAND = 0.02f;
        // クリップの板の厚みぶんの、ケーブルとのすき間 (m)
        private const float CLIP_GAP = 0.0008f;
        private const float CLIP_FOOT = 0.012f;
        private const float CLIP_MIN_WIDTH = 0.008f;
        private const int CLIP_ARC_STEPS = 4;

        // 束をまとめてまたぐ留め具は、下に隠れる 1 本ずつの留め具より少し大きく作る（横、高さ、長さ, m）
        private const float COVER_MARGIN = 0.0015f;
        private const float COVER_LIFT = 0.0008f;
        private const float COVER_LENGTH = 0.004f;
        private const float COVER_LIFT_PER_WIDTH = 0.02f;

        private static readonly List<Vector2> profile = new List<Vector2>();

        /// <summary>
        /// 留め具を足す。halfWidth はケーブルの横幅の半分、height はケーブルの上の端の、面からの高さ。
        /// 三角形は triangles に足す（端子のサブメッシュ）
        /// </summary>
        public static void Append(CableFastenerPlacement[] fasteners, float halfWidth, float height, float tapeWidth, CableFastenerColor tapeColor,
            List<Vector3> vertices, List<Vector3> normals, List<Vector4> tangents, List<Vector2> uvs, List<int> triangles)
        {
            if (fasteners == null) return;
            for (int i = 0; i < fasteners.Length; i++)
            {
                CableFastenerPlacement f = fasteners[i];
                if (f.type == CableFastenerType.None) continue;
                Vector3 n = f.normal.sqrMagnitude > 1e-8f ? f.normal.normalized : Vector3.up;
                Vector3 d = Vector3.ProjectOnPlane(f.direction, n);
                if (d.sqrMagnitude < 1e-8f) continue;
                d.Normalize();
                Vector3 w = Vector3.Cross(n, d);
                // 束ねて留めたときは、このケーブルの外の端から、束の反対の端のケーブルの外の端までをまたぐ
                float across = Vector3.Dot(f.cover, w);
                bool covering = Mathf.Abs(across) > 1e-5f;
                float half = halfWidth, tall = height, lift = 0f, extra = 0f;
                Vector3 origin = f.surfacePoint;
                if (covering)
                {
                    float lo = Mathf.Min(-halfWidth, across - f.coverHalfWidth) - COVER_MARGIN;
                    float hi = Mathf.Max(halfWidth, across + f.coverHalfWidth) + COVER_MARGIN;
                    half = (hi - lo) * 0.5f;
                    origin += w * ((hi + lo) * 0.5f);
                    // 束が広いほど少し高くする（2 本をまたぐ留め具の上に、3 本をまたぐ留め具が重なっても、面が同じ高さにならない）
                    lift = COVER_LIFT + (hi - lo) * COVER_LIFT_PER_WIDTH;
                    tall = Mathf.Max(height, f.coverRadius * 2f) + lift;
                    extra = COVER_LENGTH;
                }
                float length;
                Vector2 band;
                if (f.type == CableFastenerType.Clip)
                {
                    BuildClipProfile(half, tall, lift);
                    length = Mathf.Max(CLIP_MIN_WIDTH, tall * 0.75f) + extra;
                    band = CableConnectorBuilder.FastenerBand(CableFastenerColor.Silver);
                }
                else
                {
                    BuildTapeProfile(half, tall, lift, covering);
                    length = tapeWidth + extra;
                    band = CableConnectorBuilder.FastenerBand(tapeColor);
                }
                Extrude(origin, w, n, d, length, new Vector2(0.5f, (band.x + band.y) * 0.5f), vertices, normals, tangents, uvs, triangles);
            }
        }

        /// <summary>テープの断面（横の位置, 面からの高さ）。両側で面に貼りつき、ケーブルの上をまたぐ</summary>
        private static void BuildTapeProfile(float halfWidth, float height, float lift, bool wide)
        {
            profile.Clear();
            float ground = LIFT + lift;
            float top = height + LIFT;
            float slope = height * 0.8f;
            float land = wide ? TAPE_LAND : Mathf.Max(TAPE_LAND, halfWidth * 2f);
            // 何本かをまたぐときは、端のケーブルの上まで平らにする（斜めの面が、端のケーブルを切らないように）
            float flat = wide ? Mathf.Max(halfWidth - height * 0.25f, halfWidth * 0.5f) : halfWidth * 0.5f;
            profile.Add(new Vector2(-(halfWidth + slope + land), ground));
            profile.Add(new Vector2(-(halfWidth + slope), ground));
            profile.Add(new Vector2(-flat, top));
            profile.Add(new Vector2(flat, top));
            profile.Add(new Vector2(halfWidth + slope, ground));
            profile.Add(new Vector2(halfWidth + slope + land, ground));
        }

        /// <summary>クリップの断面。両側の足と、ケーブルをまたぐ丸い山</summary>
        private static void BuildClipProfile(float halfWidth, float height, float lift)
        {
            profile.Clear();
            float r = height * 0.5f + CLIP_GAP;     // 山の角の丸み
            float center = Mathf.Max(halfWidth - height * 0.5f, 0f);   // 丸みの中心の、横の位置
            float side = center + r;
            float y = height * 0.5f;
            profile.Add(new Vector2(-(side + CLIP_FOOT), LIFT + lift));
            profile.Add(new Vector2(-side, LIFT + lift));
            for (int i = 0; i <= CLIP_ARC_STEPS; i++)
            {
                float a = Mathf.PI * (1f - 0.5f * i / CLIP_ARC_STEPS);
                profile.Add(new Vector2(-center + Mathf.Cos(a) * r, y + Mathf.Sin(a) * r));
            }
            for (int i = center > 1e-5f ? 0 : 1; i <= CLIP_ARC_STEPS; i++)
            {
                float a = Mathf.PI * 0.5f * (1f - (float)i / CLIP_ARC_STEPS);
                profile.Add(new Vector2(center + Mathf.Cos(a) * r, y + Mathf.Sin(a) * r));
            }
            profile.Add(new Vector2(side, LIFT + lift));
            profile.Add(new Vector2(side + CLIP_FOOT, LIFT + lift));
        }

        /// <summary>断面を、ケーブルの向き d に length だけ伸ばした面にする（面ごとに法線を持つ）</summary>
        private static void Extrude(Vector3 origin, Vector3 w, Vector3 n, Vector3 d, float length, Vector2 uv,
            List<Vector3> vertices, List<Vector3> normals, List<Vector4> tangents, List<Vector2> uvs, List<int> triangles)
        {
            Vector3 half = d * (length * 0.5f);
            var tangent = new Vector4(d.x, d.y, d.z, 1f);
            for (int i = 0; i < profile.Count - 1; i++)
            {
                Vector3 p = origin + w * profile[i].x + n * profile[i].y;
                Vector3 q = origin + w * profile[i + 1].x + n * profile[i + 1].y;
                if ((q - p).sqrMagnitude < 1e-12f) continue;
                Vector3 faceNormal = Vector3.Cross(d, q - p).normalized;
                int at = vertices.Count;
                vertices.Add(p - half);
                vertices.Add(p + half);
                vertices.Add(q - half);
                vertices.Add(q + half);
                for (int k = 0; k < 4; k++)
                {
                    normals.Add(faceNormal);
                    tangents.Add(tangent);
                    uvs.Add(uv);
                }
                triangles.Add(at);
                triangles.Add(at + 1);
                triangles.Add(at + 2);
                triangles.Add(at + 1);
                triangles.Add(at + 3);
                triangles.Add(at + 2);
            }
        }
    }
}
#endif
