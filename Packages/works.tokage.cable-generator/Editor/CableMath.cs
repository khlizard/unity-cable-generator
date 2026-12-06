#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>ケーブル生成用の数学ユーティリティ。</summary>
    public static class CableMath
    {
        private const float EPSILON = 1e-10f;

        /// <summary>
        /// 線分 p1-q1 と p2-q2 の最近点を求める（Ericson 5.1.9）。
        /// 戻り値は最近点間の距離の二乗。長さ 0 の線分にも対応する。
        /// </summary>
        public static float ClosestPointsSegmentSegment(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2,
            out float s, out float t, out Vector3 c1, out Vector3 c2)
        {
            Vector3 d1 = q1 - p1;
            Vector3 d2 = q2 - p2;
            Vector3 r = p1 - p2;
            float a = Vector3.Dot(d1, d1);
            float e = Vector3.Dot(d2, d2);
            float f = Vector3.Dot(d2, r);

            if (a <= EPSILON && e <= EPSILON)
            {
                // 両方とも点
                s = 0f;
                t = 0f;
            }
            else if (a <= EPSILON)
            {
                s = 0f;
                t = Mathf.Clamp01(f / e);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= EPSILON)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    // ほぼ平行なら s を 0 に固定して t から求め直す
                    if (denom > 1e-8f * a * e)
                    {
                        s = Mathf.Clamp01((b * f - c * e) / denom);
                    }
                    else
                    {
                        s = 0f;
                    }
                    t = (b * s + f) / e;
                    if (t < 0f)
                    {
                        t = 0f;
                        s = Mathf.Clamp01(-c / a);
                    }
                    else if (t > 1f)
                    {
                        t = 1f;
                        s = Mathf.Clamp01((b - c) / a);
                    }
                }
            }

            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
            Vector3 diff = c1 - c2;
            return Vector3.Dot(diff, diff);
        }

        /// <summary>点 p と線分 a-b の最近点。t は線分上の位置 (0..1)。</summary>
        public static Vector3 ClosestPointOnSegment(Vector3 p, Vector3 a, Vector3 b, out float t)
        {
            Vector3 ab = b - a;
            float len2 = Vector3.Dot(ab, ab);
            if (len2 <= EPSILON)
            {
                t = 0f;
                return a;
            }
            t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2);
            return a + ab * t;
        }

        /// <summary>点列の先頭 count 点を結ぶ折れ線の長さ。</summary>
        public static float PolylineLength(Vector3[] points, int count)
        {
            if (points == null) return 0f;
            int n = Mathf.Min(count, points.Length);
            float len = 0f;
            for (int i = 1; i < n; i++)
            {
                len += Vector3.Distance(points[i - 1], points[i]);
            }
            return len;
        }

        public static float PolylineLength(List<Vector3> points)
        {
            if (points == null) return 0f;
            float len = 0f;
            for (int i = 1; i < points.Count; i++)
            {
                len += Vector3.Distance(points[i - 1], points[i]);
            }
            return len;
        }

        /// <summary>折れ線を弧長で等間隔に取り直し、ちょうど outCount 点にする。</summary>
        public static Vector3[] ResampleUniform(List<Vector3> points, int outCount)
        {
            if (outCount < 2) outCount = 2;
            Vector3[] result = new Vector3[outCount];

            if (points == null || points.Count <= 1)
            {
                Vector3 single = (points != null && points.Count == 1) ? points[0] : Vector3.zero;
                for (int i = 0; i < outCount; i++) result[i] = single;
                return result;
            }

            int n = points.Count;
            float[] cum = new float[n];
            for (int i = 1; i < n; i++)
            {
                cum[i] = cum[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            }
            float total = cum[n - 1];

            if (total <= EPSILON)
            {
                for (int i = 0; i < outCount; i++) result[i] = points[0];
                result[outCount - 1] = points[n - 1];
                return result;
            }

            int seg = 0;
            for (int k = 0; k < outCount; k++)
            {
                float target = total * k / (outCount - 1);
                while (seg < n - 2 && cum[seg + 1] < target) seg++;
                float segLen = cum[seg + 1] - cum[seg];
                float u = segLen > EPSILON ? Mathf.Clamp01((target - cum[seg]) / segLen) : 0f;
                result[k] = Vector3.Lerp(points[seg], points[seg + 1], u);
            }
            // 端点は入力と完全に一致させる
            result[0] = points[0];
            result[outCount - 1] = points[n - 1];
            return result;
        }

        /// <summary>XZ 平面に投影した 2 線分が交差するか。平行・端点接触は false。</summary>
        public static bool SegmentsIntersectXZ(Vector3 a1, Vector3 a2, Vector3 b1, Vector3 b2, out float ta, out float tb)
        {
            ta = 0f;
            tb = 0f;
            float d1x = a2.x - a1.x;
            float d1z = a2.z - a1.z;
            float d2x = b2.x - b1.x;
            float d2z = b2.z - b1.z;
            float denom = d1x * d2z - d1z * d2x;
            if (Mathf.Abs(denom) < 1e-12f) return false;

            float wx = b1.x - a1.x;
            float wz = b1.z - a1.z;
            float u = (wx * d2z - wz * d2x) / denom;
            float v = (wx * d1z - wz * d1x) / denom;
            // 端点がちょうど触れるだけの場合は交差とみなさない
            if (u <= 0f || u >= 1f || v <= 0f || v >= 1f) return false;

            ta = u;
            tb = v;
            return true;
        }

        /// <summary>0..1 の smoothstep（3x^2 - 2x^3）。範囲外はクランプ。</summary>
        public static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }
    }
}
#endif
