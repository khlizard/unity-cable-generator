#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;

namespace TokageWorks
{
    /// <summary>ケーブルメッシュ生成のオプション。</summary>
    [Serializable]
    public struct CableMeshOptions
    {
        public float radius;            // ケーブル半径 (m)
        public int radialSegments;      // 円周の分割数（3 以上にクランプ）
        public float sampleSpacing;     // 中心線を再サンプルする間隔 (m)。0 以下なら再サンプルしない
        public float simplifyTolerance; // 間引きの許容ずれ (m)。0 以下なら間引かない
        public float maxBendAngle;      // 間引いたあと、1 か所で折れてよい角度（度）。0 以下なら角度では見ない
        public int capRings;            // 端のキャップ。0 = 平らな円盤、1 以上 = ドーム（リング数）
        public float capHeight;         // ドームの高さ（半径に対する比）
        public bool generateUv2;        // true なら UV2 を生成する
        public CableConnectorType startConnector;   // 始点側の端子
        public CableConnectorType endConnector;     // 終点側の端子
        public float connectorScale;                // 端子の倍率（0 以下は 1 とみなす）
        public float startConnectorRoll;            // 始点側の端子の、軸まわりの回転（度）
        public float endConnectorRoll;              // 終点側の端子の、軸まわりの回転（度）
        public Vector3 startInsertAxis;             // 始点側のL字の端子を、機材へ挿す向き。ゼロなら向き指定を使わない（L字以外では使わない）
        public Vector3 endInsertAxis;               // 終点側のL字の端子を、機材へ挿す向き。ゼロなら向き指定を使わない（L字以外では使わない）
        public CableConnectorDefinition startCustomConnector;   // 始点側が「登録した端子」のときの定義
        public CableConnectorDefinition endCustomConnector;     // 終点側が「登録した端子」のときの定義
        // カール（らせん）。coilRadius が 0 ならカールしない。radius は線の半径として使う
        public float coilRadius;             // 中心線から、らせんの線の中心までの距離 (m)
        public float coilPitch;              // 1 巻きで中心線に沿って進む長さ (m)
        public float coilStraightLength;     // 両端の、カールしない長さ (m)
        public int coilPointsPerTurn;        // 1 巻きの点の数
        public int coilRadialSegments;       // カールの線の、円周の分割数
        // 3 本並び。radius は 1 本の線の半径として使う。L字・登録した端子とカールでは使えない（そのときは 1 本のまま）
        public bool tripleCord;              // true なら、中心線のまわりに 3 本の線を平たく並べて描く（端子は黄・白・赤の順）
        public float tripleSplitLength;      // 両端から、3 本に分かれる区間の長さ (m)
        public float tripleJackPitch;        // 端の 3 つの端子の間隔 (m)
        // 留め具（テープ、クリップ）。無ければ null。端子と同じサブメッシュに入れる
        public CableFastenerPlacement[] fasteners;
        public float fastenTapeWidth;        // テープの幅 (m)
        public CableFastenerColor fastenTapeColor;

        public bool HasFastener => fasteners != null && fasteners.Length > 0;
    }

    /// <summary>生成したメッシュの統計情報。</summary>
    public struct CableMeshStats
    {
        public int vertexCount;
        public int triangleCount;
        public float length;    // メッシュにした中心線の長さ (m)。端子に隠れるぶんは含まない
        public int connectorCount;  // 付けた端子の数
    }
}
#endif
