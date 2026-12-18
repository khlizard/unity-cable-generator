#if UNITY_EDITOR
using System;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>留め具の種類。保存されるので、番号を変えない</summary>
    public enum CableFastenerType
    {
        [InspectorName("なし")] None = 0,
        [InspectorName("テープ")] Tape = 1,
        [InspectorName("クリップ")] Clip = 2,
    }

    /// <summary>テープの色。保存されるので、番号を変えない</summary>
    public enum CableFastenerColor
    {
        [InspectorName("白")] White = 0,
        [InspectorName("黒")] Black = 1,
        [InspectorName("銀")] Silver = 2,
    }

    /// <summary>
    /// ケーブルの経路を決める制御点。先頭が始点、末尾が終点。
    /// </summary>
    [Serializable]
    public class CableControlPoint
    {
        public Vector3 position;
        [Tooltip("ON: ケーブルが必ずここを通る（固定）。OFF: 経路を寄せるだけ（ガイド）")]
        public bool pinned = true;
        [Tooltip("端点だけ有効。ケーブルが出ていく向きを決める（プラグの根元がまっすぐになる）")]
        public bool useDirection = false;
        [Tooltip("端点からケーブルが伸びていく向き")]
        public Vector3 direction = Vector3.forward;
        // Scene ビューでクリックして置いた面の法線。分からなければゼロ（既存の項目の後ろに足している）
        public Vector3 surfaceNormal;
        // クリックした面の上の点（surfaceNormal があるときだけ意味を持つ）
        public Vector3 surfacePoint;

        // ---- 棒への巻きつけ（中間点だけ有効。既存の項目の後ろに足している） ----
        [Tooltip("ON: ここで棒に巻きつける。position が巻き始め側、wrapEnd が巻き終わり側の、棒の軸の上の点")]
        public bool wrap = false;
        public Vector3 wrapEnd;
        [Tooltip("棒の半径 (m)")]
        public float wrapRadius = 0.02f;
        [Tooltip("巻き数。負なら逆回り")]
        public float wrapTurns = 3f;
        // 軸から巻き始めの点へ向かう向き。ゼロなら CableWrap.ReferenceDirection を使う
        public Vector3 wrapStartDirection;
        [Tooltip("巻きの間隔と、棒からの浮きのばらつき（0〜1）")]
        public float wrapJitter = 0f;

        // ---- ほかのケーブルに沿わせる（中間点だけ有効。既存の項目の後ろに足している） ----
        // 2 点以上あれば、ここからこの経路をそのままたどる（沿わせたケーブルの横に並べた線、ワールド座標）。position は経路の始め
        public Vector3[] followPath;
        // 沿わせたケーブルの名前（表示用。経路を作ったときの名前のまま）
        public string followName;
        // 沿わせたケーブルから見て、どちら側へずらしたか。+1 なら、経路の向きに対して Cross(上, 向き) の側（元のケーブルはその反対側）
        public float followSide = 1f;

        // ---- 留める点（中間点だけ有効。既存の項目の後ろに足している） ----
        [Tooltip("なし以外なら、ここでケーブルを面に留める。留めた所は、なじませても動かない")]
        public CableFastenerType fastener = CableFastenerType.None;
        // 留めた所でケーブルが通る向き。ゼロなら、前後の点から決める（CableFasten.Direction）
        public Vector3 fastenDirection;

        // ---- 束ねて留める（留める点だけ有効。既存の項目の後ろに足している） ----
        // ゼロでなければ、この点の留め具が、束のほかのケーブルもまとめてまたぐ。
        // この点（面の上）から、束の反対の端にあるケーブルの中心（面の上）へのベクトル
        public Vector3 fastenCover;
        // まとめてまたぐケーブルのうち、いちばん太いものの半径と、横幅の半分（3 本並びなら 3 本ぶん）
        public float fastenCoverRadius;
        public float fastenCoverHalfWidth;

        // ---- 引き寄せる（固定でない、ふつうの中間点だけ有効。既存の項目の後ろに足している） ----
        [Tooltip("0: 経路を寄せるだけ（ガイド） / 0 より大きい: なじませるあいだも、この点へ引き寄せる（1 がいちばん強い）。「固定」が ON なら使わない")]
        public float pull;

        /// <summary>「引き寄せる」の、はじめの強さ</summary>
        public const float DEFAULT_PULL = 0.5f;

        /// <summary>なじませるあいだも引き寄せる中間点か（固定・巻きつけ・沿わせる・留める点は、もともと動かないので当たらない）</summary>
        public bool IsPulled => !pinned && pull > 0f && !wrap && fastener == CableFastenerType.None && (followPath == null || followPath.Length == 0);

        // 面の法線の Y がこれより大きければ「上向きの面」（床や机の上）とみなす
        public const float FACING_UP_NORMAL_Y = 0.7f;

        public bool HasSurfaceNormal => surfaceNormal.sqrMagnitude > 1e-8f;
        public bool SurfaceFacesUp => HasSurfaceNormal && surfaceNormal.y > FACING_UP_NORMAL_Y;

        /// <summary>置いた面から、まっすぐ出る向きにする。端子の付いた端は、端子が面に挿さるよう面の上に置く</summary>
        public void StandOnSurface(float radius, bool hasConnector)
        {
            if (!HasSurfaceNormal) return;
            useDirection = true;
            direction = surfaceNormal;
            position = hasConnector ? surfacePoint : surfacePoint + surfaceNormal * radius;
        }

        /// <summary>置いた面に寝かせる（向きは指定せず、面からケーブルの半径ぶん浮かせる）</summary>
        public void LayOnSurface(float radius)
        {
            if (!HasSurfaceNormal) return;
            useDirection = false;
            position = surfacePoint + surfaceNormal * radius;
        }

        public CableControlPoint Clone()
        {
            var copy = (CableControlPoint)MemberwiseClone();
            if (followPath != null) copy.followPath = (Vector3[])followPath.Clone();
            return copy;
        }
    }
}
#endif
