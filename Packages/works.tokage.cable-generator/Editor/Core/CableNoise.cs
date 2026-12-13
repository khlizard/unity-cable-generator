#if UNITY_EDITOR
using System;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>シード付きの決定的なノイズ関数。Random の状態に依存しない。</summary>
    public static class CableNoise
    {
        // 整数ハッシュ（Wang hash 系の混合）
        private static uint HashUInt(int index, int seed)
        {
            unchecked
            {
                uint h = (uint)index * 0x9E3779B1u + (uint)seed * 0x85EBCA6Bu + 0x27D4EB2Fu;
                h = (h ^ 61u) ^ (h >> 16);
                h *= 9u;
                h ^= h >> 4;
                h *= 0x27D4EB2Du;
                h ^= h >> 15;
                h *= 0x85EBCA6Bu;
                h ^= h >> 13;
                return h;
            }
        }

        /// <summary>整数ハッシュから 0..1 の一様乱数。</summary>
        public static float Hash01(int index, int seed)
        {
            // 上位 24 bit を使い 0..1 にする
            return (HashUInt(index, seed) >> 8) / 16777215f;
        }

        /// <summary>シード付きの 1 次元グラディエントノイズ（おおよそ -1..1）。</summary>
        public static float Noise1D(float x, int seed)
        {
            float fl = Mathf.Floor(x);
            int i = (int)fl;
            float f = x - fl;

            float g0 = Hash01(i, seed) * 2f - 1f;
            float g1 = Hash01(i + 1, seed) * 2f - 1f;

            float v0 = g0 * f;
            float v1 = g1 * (f - 1f);
            // quintic 補間
            float u = f * f * f * (f * (f * 6f - 15f) + 10f);
            return Mathf.Lerp(v0, v1, u) * 2f;
        }

        /// <summary>Noise1D を重ねた fBm。-1..1 に正規化する。</summary>
        public static float Fbm1D(float x, int seed, int octaves, float lacunarity, float gain)
        {
            if (octaves < 1) octaves = 1;
            float sum = 0f;
            float amp = 1f;
            float ampSum = 0f;
            float freq = 1f;
            for (int o = 0; o < octaves; o++)
            {
                // オクターブごとにシードをずらして相関を避ける
                sum += Noise1D(x * freq, unchecked(seed + o * 7919)) * amp;
                ampSum += amp;
                freq *= lacunarity;
                amp *= gain;
            }
            return ampSum > 0f ? sum / ampSum : 0f;
        }
    }
}
#endif
