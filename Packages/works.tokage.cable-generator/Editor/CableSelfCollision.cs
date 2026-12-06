#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>ケーブルのセグメント同士をカプセルとして押し離す自己衝突ソルバー。</summary>
    public class CableSelfCollision
    {
        // 使い回す配列（セグメント数が増えたときだけ確保し直す）
        private Vector3[] mids = new Vector3[0];
        private int[] segHash = new int[0];
        private int[] cellEntries = new int[0];
        private int[] cellStart = new int[1];
        private int tableSize;
        private readonly int[] visitedHashes = new int[27];

        private int CellHash(int x, int y, int z)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791);
                return (int)(h % (uint)tableSize);
            }
        }

        public int Solve(Vector3[] pos, Vector3[] prev, float[] invMass, int count, float radius, int neighborSkip, float friction)
        {
            if (count < 4 || pos == null || invMass == null || radius <= 0f) return 0;
            if (neighborSkip < 1) neighborSkip = 1;

            int segCount = count - 1;
            float diameter = 2f * radius;

            // 容量確保
            if (mids.Length < segCount)
            {
                mids = new Vector3[segCount];
                segHash = new int[segCount];
                cellEntries = new int[segCount];
            }
            int wantedTable = Mathf.Max(segCount * 2 + 1, 17);
            if (cellStart.Length < wantedTable + 1)
            {
                cellStart = new int[wantedTable + 1];
            }
            tableSize = wantedTable;

            // 中点と最大セグメント長
            float maxLen = 0f;
            for (int i = 0; i < segCount; i++)
            {
                Vector3 a = pos[i];
                Vector3 b = pos[i + 1];
                mids[i] = (a + b) * 0.5f;
                float len = Vector3.Distance(a, b);
                if (len > maxLen) maxLen = len;
            }
            float cellSize = Mathf.Max(maxLen, diameter) + diameter;
            float invCell = 1f / cellSize;

            // 計数ソートで密なハッシュテーブルを作る
            Array.Clear(cellStart, 0, tableSize + 1);
            for (int i = 0; i < segCount; i++)
            {
                Vector3 m = mids[i];
                int h = CellHash(Mathf.FloorToInt(m.x * invCell), Mathf.FloorToInt(m.y * invCell), Mathf.FloorToInt(m.z * invCell));
                segHash[i] = h;
                cellStart[h + 1]++;
            }
            for (int h = 0; h < tableSize; h++)
            {
                cellStart[h + 1] += cellStart[h];
            }
            // 書き込み位置は cellStart[h] を進めて使い、後で戻す
            for (int i = 0; i < segCount; i++)
            {
                cellEntries[cellStart[segHash[i]]++] = i;
            }
            for (int h = tableSize; h > 0; h--)
            {
                cellStart[h] = cellStart[h - 1];
            }
            cellStart[0] = 0;

            int pushed = 0;
            for (int i = 0; i < segCount; i++)
            {
                Vector3 m = mids[i];
                int cx = Mathf.FloorToInt(m.x * invCell);
                int cy = Mathf.FloorToInt(m.y * invCell);
                int cz = Mathf.FloorToInt(m.z * invCell);
                int visitedCount = 0;

                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            int h = CellHash(cx + dx, cy + dy, cz + dz);
                            // ハッシュ衝突で同じバケツを複数回見ないようにする
                            bool seen = false;
                            for (int v = 0; v < visitedCount; v++)
                            {
                                if (visitedHashes[v] == h) { seen = true; break; }
                            }
                            if (seen) continue;
                            visitedHashes[visitedCount++] = h;

                            int end = cellStart[h + 1];
                            for (int e = cellStart[h]; e < end; e++)
                            {
                                int j = cellEntries[e];
                                if (j <= i || j - i <= neighborSkip) continue;
                                if (SolvePair(pos, prev, invMass, i, j, radius, friction)) pushed++;
                            }
                        }
                    }
                }
            }
            return pushed;
        }

        // セグメント i, j の 1 組を処理する。押し離したら true
        private bool SolvePair(Vector3[] pos, Vector3[] prev, float[] invMass, int i, int j, float radius, float friction)
        {
            Vector3 pi0 = pos[i];
            Vector3 pi1 = pos[i + 1];
            Vector3 pj0 = pos[j];
            Vector3 pj1 = pos[j + 1];

            float s, t;
            Vector3 c1, c2;
            float d2 = CableMath.ClosestPointsSegmentSegment(pi0, pi1, pj0, pj1, out s, out t, out c1, out c2);
            float diameter = 2f * radius;
            if (d2 >= diameter * diameter) return false;

            float d = Mathf.Sqrt(d2);
            Vector3 n;
            if (d >= 1e-7f)
            {
                n = (c1 - c2) / d;
            }
            else
            {
                n = Vector3.Cross(pi1 - pi0, pj1 - pj0);
                float mag = n.magnitude;
                if (mag > 1e-6f) n /= mag;
                else n = new Vector3(0f, 1f, 0f);
                // n は c2 から c1 へ向く。番号の大きい j を上に押すので n.y <= 0 にする
                if (n.y > 0f) n = -n;
            }

            float pen = diameter - d;
            float b0 = 1f - s;
            float b1 = s;
            float b2 = 1f - t;
            float b3 = t;
            float w0 = invMass[i];
            float w1 = invMass[i + 1];
            float w2 = invMass[j];
            float w3 = invMass[j + 1];
            float wSum = w0 * b0 * b0 + w1 * b1 * b1 + w2 * b2 * b2 + w3 * b3 * b3;
            if (wSum < 1e-9f) return false;

            float k = pen / wSum;
            pos[i] += n * (k * b0 * w0);
            pos[i + 1] += n * (k * b1 * w1);
            pos[j] -= n * (k * b2 * w2);
            pos[j + 1] -= n * (k * b3 * w3);

            // 摩擦: 接触点の接線方向の相対移動を減らす
            if (friction > 0f && prev != null)
            {
                Vector3 vi = (1f - s) * (pos[i] - prev[i]) + s * (pos[i + 1] - prev[i + 1]);
                Vector3 vj = (1f - t) * (pos[j] - prev[j]) + t * (pos[j + 1] - prev[j + 1]);
                Vector3 rel = vi - vj;
                Vector3 relT = rel - n * Vector3.Dot(rel, n);
                float relMag = relT.magnitude;
                if (relMag > 1e-9f)
                {
                    Vector3 cancel = relT * Mathf.Min(1f, friction * pen / relMag);
                    float kc = 1f / wSum;
                    pos[i] -= cancel * (kc * b0 * w0);
                    pos[i + 1] -= cancel * (kc * b1 * w1);
                    pos[j] += cancel * (kc * b2 * w2);
                    pos[j + 1] += cancel * (kc * b3 * w3);
                }
            }
            return true;
        }

        /// <summary>検証用: セグメント番号の差が neighborSkip を超える全組の最短距離の最小値（総当たり）。</summary>
        public static float MinSegmentDistance(Vector3[] pos, int count, int neighborSkip)
        {
            float minSq = float.PositiveInfinity;
            int segCount = count - 1;
            for (int i = 0; i < segCount; i++)
            {
                for (int j = i + neighborSkip + 1; j < segCount; j++)
                {
                    float s, t;
                    Vector3 c1, c2;
                    float d2 = CableMath.ClosestPointsSegmentSegment(pos[i], pos[i + 1], pos[j], pos[j + 1], out s, out t, out c1, out c2);
                    if (d2 < minSq) minSq = d2;
                }
            }
            return float.IsPositiveInfinity(minSq) ? float.PositiveInfinity : Mathf.Sqrt(minSq);
        }
    }
}
#endif
