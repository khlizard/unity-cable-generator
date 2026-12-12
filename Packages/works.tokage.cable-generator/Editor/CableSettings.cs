#if UNITY_EDITOR
using System;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ケーブル生成のパラメータ一式。CableData に埋め込んで保存する。
    /// </summary>
    [Serializable]
    public class CableSettings
    {
        public const int MAX_SEGMENTS = 5000;
        // VRChat のレイヤー: Default(0) / Environment(11) / Walkthrough(17)
        public const int DEFAULT_COLLISION_MASK = (1 << 0) | (1 << 11) | (1 << 17);

        // ---------- 基本 ----------
        [Tooltip("ケーブルの全長 (m)")]
        public float cableLength = 5f;
        [Tooltip("ケーブルの直径 (m)")]
        public float diameter = 0.008f;
        [Tooltip("物理シミュレーションの粒子間隔 (m)。小さいほど細かく曲がるが重くなる")]
        public float segmentLength = 0.02f;

        // ---------- 形状 ----------
        [Tooltip("形を決める乱数の種。同じ値なら同じ形になる")]
        public int seed = 12345;
        [Tooltip("蛇行の強さの上限。小さいと余った長さがループへ回り、大きいとうねりで使う")]
        [Range(0f, 1f)] public float meanderStrength = 0.55f;
        [Tooltip("蛇行の細かさ (m)。うねり 1 つぶんのおおよその長さ")]
        public float meanderWavelength = 0.9f;
        [Tooltip("余った長さのうち、ループにまわす割合の目安（余った長さに合わせて本数は増減する）")]
        [Range(0f, 1f)] public float loopAmount = 0.3f;
        [Tooltip("ループの半径 (m)")]
        public float loopRadius = 0.12f;
        [Tooltip("巻き癖の強さ。大きいほど、初期形状が同じ向きに丸まり続ける")]
        [Range(0f, 1f)] public float curlStrength = 0.25f;
        [Tooltip("ケーブルが広がる範囲の目安 (m)。基準の経路からこの距離までに収まる形を選ぶ")]
        public float spreadWidth = 0.6f;
        [Tooltip("ON にすると、ループを 1 か所に同じ向きで巻いて置く（余った長さを巻いて置いた形）。OFF では、ループを全体にばらして置く")]
        public bool gatherLoops;

        // ---------- 物理 ----------
        [Tooltip("曲げ剛性。大きいほど硬く、ゆるいカーブになる")]
        [Range(0f, 1f)] public float bendStiffness = 0.5f;
        [Tooltip("なじませたあとに、初期形状の曲がり（蛇行・ループ・巻き癖）を残す強さ。0 にすると重力でほどける")]
        [Range(0f, 1f)] public float shapeMemory = 0.6f;
        [Tooltip("重力加速度 (m/s^2)")]
        public float gravity = 9.81f;
        [Tooltip("床・家具・ケーブル同士の摩擦")]
        [Range(0f, 1.5f)] public float friction = 0.6f;
        [Tooltip("減衰。大きいほど早く静まる")]
        [Range(0f, 1f)] public float damping = 0.5f;
        [Tooltip("ケーブル同士が貫通しないようにする")]
        public bool selfCollision = true;
        [Tooltip("シーンの Collider と衝突させる")]
        public bool environmentCollision = true;
        [Tooltip("衝突させるレイヤー")]
        public LayerMask collisionMask = DEFAULT_COLLISION_MASK;
        [Tooltip("Collider とは別に、水平な仮の床を置く")]
        public bool useFloorPlane = false;
        [Tooltip("仮の床の高さ (m)")]
        public float floorHeight = 0f;
        [Tooltip("1 ステップ (1/60 秒) を何回に分けて解くか。多いほど安定する")]
        [Range(1, 32)] public int substeps = 8;
        [Tooltip("シミュレーションを打ち切るステップ数")]
        public int maxSteps = 900;

        // ---------- メッシュ ----------
        [Tooltip("円周方向の分割数")]
        [Range(3, 24)] public int radialSegments = 12;
        [Tooltip("メッシュ用に中心線を取り直す間隔 (m)。「折れの上限」を使うときは、ケーブルの半径より粗くはならない（実際に使う値が横に出る）")]
        public float meshSampleSpacing = 0.01f;
        [Tooltip("頂点を間引くときに許すずれ (m)。0 で間引かない")]
        public float simplifyTolerance = 0.0004f;
        [Tooltip("間引いたあと、1 か所で折れてよい角度（度）。小さいほど曲がりがなめらかになり、ポリゴンが増える。0 で使わない")]
        [Range(0f, 30f)] public float maxBendAngle = 8f;
        [Tooltip("端子のない端の丸みの段数。0 で平ら")]
        [Range(0, 6)] public int capRings = 2;
        [Tooltip("端子のない端の張り出し（半径に対する比）")]
        [Range(0f, 1f)] public float capHeight = 0.5f;
        [Tooltip("ライトマップ用の UV2 を作る（Bake したオブジェクトを Static にする場合）")]
        public bool generateLightmapUv = false;

        // ---------- 端子 ----------
        [Tooltip("始点側の端子")]
        public CableConnectorType startConnector = CableConnectorType.None;
        [Tooltip("終点側の端子")]
        public CableConnectorType endConnector = CableConnectorType.None;
        [Tooltip("RCA・XLR・フォーンの端子に付く、色の帯の色（両端で共通。左右の区別などに使う）")]
        public CableConnectorColor connectorColor = CableConnectorColor.Red;
        [Tooltip("端子の倍率。ケーブルが太くて入口に通らないときは、自動で大きくなる")]
        [Range(0.5f, 3f)] public float connectorScale = 1f;
        [Tooltip("始点側の端子を軸まわりに回す角度（度）。0 のとき、端子の上がワールドの上を向く（端子が真上・真下を向くときは、ワールドの +X が基準）")]
        [Range(-180f, 180f)] public float startConnectorRoll = 0f;
        [Tooltip("終点側の端子を軸まわりに回す角度（度）")]
        [Range(-180f, 180f)] public float endConnectorRoll = 0f;

        [Tooltip("始点側の端子が「登録した端子」のときに使う定義（Project の Create > TokageWorks > Cable Connector で作る）")]
        public CableConnectorDefinition startCustomConnector;
        [Tooltip("終点側の端子が「登録した端子」のときに使う定義")]
        public CableConnectorDefinition endCustomConnector;

        // ---------- 色（既存の項目の後ろに足している。古いアセットは黒のまま） ----------
        [Tooltip("ケーブルと、端子の胴・ブーツの色。金属の部分と色の輪は変わらない。自分のマテリアルを入れた所には効かない")]
        public CableColor color = CableColor.Black;

        // ---------- カール（既存の項目の後ろに足している。古いアセットはまっすぐのまま） ----------
        [Tooltip("ON にすると、ケーブルをらせんに巻いた形（カールコード）にする。見た目だけで、シミュレーションは「直径」の太さで行う")]
        public bool coil = false;
        [Tooltip("カールの線の直径 (m)。「直径」はカールの外径になる")]
        public float coilWireDiameter = 0.003f;
        [Tooltip("らせん 1 巻きで進む長さ（巻きの間隔）。線の直径より大きくする。広げると、伸びたカールになる")]
        public float coilPitch = 0.006f;
        [Tooltip("両端の、巻かずにまっすぐにしておく長さ (m)")]
        public float coilStraightLength = 0.15f;
        [Tooltip("らせん 1 巻きを何点で作るか。少ないほど軽い")]
        [Range(4, 16)] public int coilPointsPerTurn = 6;
        [Tooltip("カールのときの、線の円周方向の分割数")]
        [Range(3, 12)] public int coilRadialSegments = 6;

        // ---------- 3 本並び（既存の項目の後ろに足している。古いアセットは 1 本のまま） ----------
        [Tooltip("3 本の線を平たく並べ、両端で黄・白・赤の端子に分かれる形（AV ケーブル）にする。線はケーブルの色。見た目だけで、シミュレーションは 1 本の「直径」で行う")]
        public bool tripleCord = false;
        [Tooltip("両端から、3 本に分かれる区間の長さ (m)")]
        public float tripleSplitLength = 0.12f;
        [Tooltip("端の 3 つの端子の間隔＝差し込み口の間隔 (m)")]
        public float tripleJackPitch = 0.016f;

        // ---------- 留める点（既存の項目の後ろに足している。留める点が無ければ何も変わらない） ----------
        [Tooltip("留めた点と点の間の余り。0.0003 で 0.03 %。「たるみ」は、留めていない所にだけ効く")]
        public float fastenSlack = 0.0003f;
        [Tooltip("テープの幅 (m)。ケーブルに沿った向きの長さ")]
        public float fastenTapeWidth = 0.05f;
        [Tooltip("テープの色")]
        public CableFastenerColor fastenTapeColor = CableFastenerColor.White;

        /// <summary>3 本並びが効くか。カール、L字・登録した端子とは一緒に使えず、そのときは 1 本のまま</summary>
        public bool TripleCordActive
        {
            get
            {
                if (!tripleCord || coil) return false;
                CableConnectorType start = ResolvedConnector(true);
                CableConnectorType end = ResolvedConnector(false);
                if (start == CableConnectorType.Custom || end == CableConnectorType.Custom) return false;
                return !CableConnectorBuilder.IsLShaped(start) && !CableConnectorBuilder.IsLShaped(end);
            }
        }

        /// <summary>メッシュにする線の半径。カールのときは線の直径の半分、そうでなければケーブルの半径</summary>
        public float WireRadius => coil ? Mathf.Min(coilWireDiameter, diameter) * 0.5f : Radius;

        /// <summary>
        /// 端子のマテリアルを選ぶときの色の輪の色。胴が黒以外で、色の輪のある端子が無いときは、作るマテリアルの数を増やさないよう黒に決め打つ
        /// </summary>
        public CableConnectorColor EffectiveRingColor
        {
            get
            {
                if (color == CableColor.Black) return connectorColor;
                if (CableConnectorBuilder.UsesColorRing(ResolvedConnector(true)) || CableConnectorBuilder.UsesColorRing(ResolvedConnector(false))) return connectorColor;
                return CableConnectorColor.Black;
            }
        }

        public bool HasConnector => ResolvedConnector(true) != CableConnectorType.None || ResolvedConnector(false) != CableConnectorType.None;

        /// <summary>登録した端子の定義（その端の種類が「登録した端子」でなくても、入れてある値を返す）</summary>
        public CableConnectorDefinition CustomConnector(bool isStart)
        {
            return isStart ? startCustomConnector : endCustomConnector;
        }

        /// <summary>実際に付く端子。「登録した端子」で定義が使えない端は、端子なし</summary>
        public CableConnectorType ResolvedConnector(bool isStart)
        {
            return CableConnectorBuilder.Resolve(isStart ? startConnector : endConnector, CustomConnector(isStart));
        }

        /// <summary>端子の根元から、機材の面に当たる面までの長さ</summary>
        public float ConnectorSeatLength(bool isStart)
        {
            return CableConnectorBuilder.GetSeatLength(ResolvedConnector(isStart), CustomConnector(isStart), connectorScale, WireRadius);
        }

        /// <summary>端子の、画面に出す名前</summary>
        public string ConnectorDisplayName(bool isStart)
        {
            return CableConnectorBuilder.DisplayName(isStart ? startConnector : endConnector, CustomConnector(isStart));
        }

        public float Radius => diameter * 0.5f;

        /// <summary>メッシュ用に中心線を取り直す、実際の間隔 (m)</summary>
        public float EffectiveMeshSampleSpacing => CableMeshBuilder.EffectiveSampleSpacing(ToMeshOptions());

        // ---------- 太さと硬さから決まる量 ----------

        // 硬さ 0 と 1 のときの、材料の硬さ（ヤング率 ÷ 密度）の常用対数。実物のケーブルの垂れ方に合わせて決めた
        private const float LOG_STIFFNESS_SOFT = 2.6f;
        private const float LOG_STIFFNESS_HARD = 4.7f;
        private const float STANDARD_GRAVITY = 9.81f;

        /// <summary>
        /// 曲げにくさ（曲げ剛性 ÷ 長さあたりの重さ、m^4/s^2）。
        /// 丸い棒では曲げ剛性が直径の 4 乗、重さが 2 乗に比例するので、同じ硬さでも太いほど直径の 2 乗で曲がりにくくなる。
        /// </summary>
        public float BendResistance
        {
            get
            {
                float material = Mathf.Pow(10f, Mathf.Lerp(LOG_STIFFNESS_SOFT, LOG_STIFFNESS_HARD, bendStiffness));
                return material * diameter * diameter / 16f;
            }
        }

        /// <summary>自分の重さに負けずに保てる長さの目安 (m)。机の縁からこのくらい突き出すと垂れ下がる</summary>
        public float SelfSupportLength => Mathf.Pow(BendResistance / STANDARD_GRAVITY, 1f / 3f);

        /// <summary>これよりきつくは曲げない半径 (m)</summary>
        public float MinBendRadius => Mathf.Max(diameter * Mathf.Lerp(3f, 7f, bendStiffness), SelfSupportLength * 0.35f);

        /// <summary>段差（机の縁など）を越えるときに描く弧の半径 (m)。硬いケーブルほど大きな弧で降りる</summary>
        public float DropRadius => SelfSupportLength * 0.7f;

        /// <summary>実際に使うループの半径。太く硬いケーブルは小さく巻けないので、下限を設ける</summary>
        public float EffectiveLoopRadius => Mathf.Max(loopRadius, SelfSupportLength * 0.9f);

        /// <summary>実際に使う蛇行の細かさ。太く硬いケーブルは細かくうねれないので、下限を設ける</summary>
        public float EffectiveMeanderWavelength => Mathf.Max(meanderWavelength, SelfSupportLength * 6f);

        /// <summary>セグメント数（上限つき）</summary>
        public int SegmentCount
        {
            get
            {
                int n = Mathf.RoundToInt(cableLength / Mathf.Max(segmentLength, 1e-4f));
                return Mathf.Clamp(n, 4, MAX_SEGMENTS);
            }
        }

        /// <summary>実際のセグメント長（全長をセグメント数で割ったもの）</summary>
        public float EffectiveSegmentLength => cableLength / SegmentCount;

        /// <summary>値を安全な範囲に収める</summary>
        public void Validate()
        {
            cableLength = Mathf.Clamp(cableLength, 0.05f, 200f);
            diameter = Mathf.Clamp(diameter, 0.001f, 0.2f);
            segmentLength = Mathf.Clamp(segmentLength, 0.004f, 0.5f);
            meanderWavelength = Mathf.Clamp(meanderWavelength, 0.05f, 20f);
            loopRadius = Mathf.Clamp(loopRadius, diameter * 2f, 5f);
            spreadWidth = Mathf.Clamp(spreadWidth, 0.02f, 50f);
            meanderStrength = Mathf.Clamp01(meanderStrength);
            loopAmount = Mathf.Clamp01(loopAmount);
            curlStrength = Mathf.Clamp01(curlStrength);
            bendStiffness = Mathf.Clamp01(bendStiffness);
            shapeMemory = Mathf.Clamp01(shapeMemory);
            friction = Mathf.Clamp(friction, 0f, 1.5f);
            damping = Mathf.Clamp01(damping);
            gravity = Mathf.Clamp(gravity, 0f, 100f);
            substeps = Mathf.Clamp(substeps, 1, 32);
            maxSteps = Mathf.Clamp(maxSteps, 10, 20000);
            radialSegments = Mathf.Clamp(radialSegments, 3, 24);
            meshSampleSpacing = Mathf.Clamp(meshSampleSpacing, 0.001f, 0.5f);
            simplifyTolerance = Mathf.Clamp(simplifyTolerance, 0f, 0.05f);
            maxBendAngle = Mathf.Clamp(maxBendAngle, 0f, 30f);
            capRings = Mathf.Clamp(capRings, 0, 6);
            capHeight = Mathf.Clamp01(capHeight);
            connectorScale = Mathf.Clamp(connectorScale, 0.5f, 3f);
            fastenSlack = Mathf.Clamp(fastenSlack, 0f, 0.2f);
            fastenTapeWidth = Mathf.Clamp(fastenTapeWidth, 0.01f, 0.3f);
            startConnectorRoll = Mathf.Clamp(startConnectorRoll, -180f, 180f);
            endConnectorRoll = Mathf.Clamp(endConnectorRoll, -180f, 180f);
            coilWireDiameter = Mathf.Clamp(coilWireDiameter, 0.0005f, Mathf.Max(0.0005f, diameter * 0.8f));
            coilPitch = Mathf.Clamp(coilPitch, coilWireDiameter * 1.05f, 0.2f);
            coilStraightLength = Mathf.Clamp(coilStraightLength, 0f, 10f);
            coilPointsPerTurn = Mathf.Clamp(coilPointsPerTurn, 4, 16);
            coilRadialSegments = Mathf.Clamp(coilRadialSegments, 3, 12);
            tripleSplitLength = Mathf.Clamp(tripleSplitLength, 0.02f, 1f);
            tripleJackPitch = Mathf.Clamp(tripleJackPitch, 0.005f, 0.1f);
        }

        public CableSettings Clone()
        {
            return (CableSettings)MemberwiseClone();
        }

        public CableMeshOptions ToMeshOptions()
        {
            return new CableMeshOptions
            {
                radius = WireRadius,
                radialSegments = radialSegments,
                coilRadius = coil ? Mathf.Max(0f, Radius - WireRadius) : 0f,
                coilPitch = coil ? coilPitch : 0f,
                coilStraightLength = coilStraightLength,
                coilPointsPerTurn = coilPointsPerTurn,
                coilRadialSegments = coilRadialSegments,
                tripleCord = TripleCordActive,
                tripleSplitLength = tripleSplitLength,
                tripleJackPitch = tripleJackPitch,
                sampleSpacing = meshSampleSpacing,
                simplifyTolerance = simplifyTolerance,
                maxBendAngle = maxBendAngle,
                capRings = capRings,
                capHeight = capHeight,
                startConnector = startConnector,
                endConnector = endConnector,
                connectorScale = connectorScale,
                startConnectorRoll = startConnectorRoll,
                endConnectorRoll = endConnectorRoll,
                startCustomConnector = startCustomConnector,
                endCustomConnector = endCustomConnector,
                generateUv2 = false, // UV2 は Bake のときだけ作る（プレビューでは重いので作らない）
                fastenTapeWidth = fastenTapeWidth,
                fastenTapeColor = fastenTapeColor,
            };
        }
    }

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
