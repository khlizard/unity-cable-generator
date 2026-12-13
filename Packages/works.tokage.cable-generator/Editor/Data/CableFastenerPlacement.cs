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
}
#endif
