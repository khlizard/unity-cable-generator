#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ケーブル 1 本ぶんの生成パラメータと形状。
    /// Bake するとアセットとして保存し、メッシュをサブアセットに持つ。
    /// 作業中はワールド座標、保存したアセットでは Bake したオブジェクトのローカル座標で位置を持つ。
    /// ScriptableObject はファイル名とクラス名を一致させる必要があるため別ファイルにしている。
    /// </summary>
    public class CableData : ScriptableObject
    {
        public CableSettings settings = new CableSettings();
        public List<CableControlPoint> controlPoints = new List<CableControlPoint>();
        public Material material;
        // 端子のマテリアル。null なら端子の種類と色に応じた既定のものを使う
        public Material connectorMaterial;

        // 初期形状（Reset で戻す先。曲げの静止形状にも使う）
        public Vector3[] initialPositions;
        // 今の形状（粒子の位置）
        public Vector3[] positions;
        // 制御点によって固定されている粒子
        public bool[] anchorPinned;
        // 手動で固定した粒子
        public bool[] userPinned;
        // 保存したメッシュ（サブアセット）
        public Mesh bakedMesh;

        // ---------- つなぐ先の記録（既存の項目の後ろに足している） ----------
        // 始点・終点の位置と向きを決める端子 Transform の階層パス。空なら、その端は制御点の値のまま
        public string fromPath;
        public string toPath;
        // スクリプト（CableAutoRouter.Connect）で作ったケーブルなら true。作り直しは routeJson から行う
        public bool autoRouted;
        // スクリプトで作ったときの接続指定（CableConnection を JsonUtility で書いたもの）。ウィンドウから Bake すると消える
        public string routeJson;

        // ---------- 長さの自動（既存の項目の後ろに足している） ----------
        // true なら、全長を経路の長さと余りから決める（古いアセットは false のまま）
        public bool autoLength;
        // 余り。0.2 で経路の長さの 20 %
        public float lengthSlack = DEFAULT_LENGTH_SLACK;

        // ---------- 手で直した形の印（既存の項目の後ろに足している） ----------
        // つまんで形を直したら true。形を作り直すと false に戻る。作り直しの前に「手で直した形が消える」と知らせるために使う
        public bool shapeEdited;

        public const float DEFAULT_LENGTH_SLACK = 0.2f;

        /// <summary>つなぐ先を指定しているか（どちらかの端）</summary>
        public bool HasTerminalLink => !string.IsNullOrEmpty(fromPath) || !string.IsNullOrEmpty(toPath);

        /// <summary>長さの自動が ON なら、今の制御点から全長を決め直す。変わったら true。</summary>
        public bool ApplyAutoLength()
        {
            if (!autoLength || controlPoints.Count < 2) return false;
            float length = CableShapeInitializer.AutoLength(settings, controlPoints, lengthSlack);
            // 置くたびに細かく変わらないよう、1 cm 単位に切り上げる
            length = Mathf.Ceil(length * 100f - 1e-3f) / 100f;
            if (Mathf.Approximately(length, settings.cableLength)) return false;
            settings.cableLength = length;
            settings.Validate();
            return true;
        }

        public bool HasShape => positions != null && positions.Length >= 2;

        /// <summary>始点と終点がなければ作る</summary>
        public void EnsureEndpoints(Vector3 start, Vector3 end)
        {
            if (controlPoints.Count == 0) controlPoints.Add(new CableControlPoint { position = start, pinned = true });
            if (controlPoints.Count == 1) controlPoints.Add(new CableControlPoint { position = end, pinned = true });
            controlPoints[0].pinned = true;
            controlPoints[controlPoints.Count - 1].pinned = true;
        }

        /// <summary>
        /// 始点と終点を入れ替える。経路（中間点・巻きつけ・沿わせた経路）は向きを逆にして残し、つなぐ先の記録も入れ替える。
        /// 端子の設定は始点・終点のまま残るので、端子の付く端が反対になる。形は捨てる（端子の長さが端ごとに違うため、作り直す）
        /// </summary>
        public void ReverseEnds()
        {
            controlPoints.Reverse();
            for (int i = 1; i < controlPoints.Count - 1; i++)
            {
                CableWrap.Reverse(controlPoints[i]);
                CableFollow.Reverse(controlPoints[i]);
                // 留めた向きは進む向きで持つので、逆にする
                controlPoints[i].fastenDirection = -controlPoints[i].fastenDirection;
            }
            string keep = fromPath;
            fromPath = toPath;
            toPath = keep;
            ClearShape();
        }

        /// <summary>形状を捨てる（パラメータを変えて作り直すとき）</summary>
        public void ClearShape()
        {
            initialPositions = null;
            positions = null;
            anchorPinned = null;
            userPinned = null;
            shapeEdited = false;
        }

        /// <summary>粒子が固定されているか（制御点・手動のどちらか）</summary>
        public bool IsPinned(int index)
        {
            if (anchorPinned != null && index < anchorPinned.Length && anchorPinned[index]) return true;
            if (userPinned != null && index < userPinned.Length && userPinned[index]) return true;
            return false;
        }

        /// <summary>全データを別インスタンスへ写す（メッシュ参照は写さない）</summary>
        public void CopyTo(CableData dst)
        {
            dst.settings = settings.Clone();
            dst.controlPoints = new List<CableControlPoint>(controlPoints.Count);
            foreach (var cp in controlPoints) dst.controlPoints.Add(cp.Clone());
            dst.material = material;
            dst.connectorMaterial = connectorMaterial;
            dst.initialPositions = initialPositions != null ? (Vector3[])initialPositions.Clone() : null;
            dst.positions = positions != null ? (Vector3[])positions.Clone() : null;
            dst.anchorPinned = anchorPinned != null ? (bool[])anchorPinned.Clone() : null;
            dst.userPinned = userPinned != null ? (bool[])userPinned.Clone() : null;
            dst.fromPath = fromPath;
            dst.toPath = toPath;
            dst.autoRouted = autoRouted;
            dst.routeJson = routeJson;
            dst.autoLength = autoLength;
            dst.lengthSlack = lengthSlack;
            dst.shapeEdited = shapeEdited;
        }

        /// <summary>位置と向きをまとめて変換する（ワールド ⇔ ローカル）</summary>
        public void TransformAll(Matrix4x4 m)
        {
            foreach (var cp in controlPoints)
            {
                if (CableWrap.IsValid(cp))
                {
                    // 巻き始めの向きは、軸が変わる前に求めておく。拡大・縮小があれば棒の半径も合わせる
                    Vector3 startDirection = m.MultiplyVector(CableWrap.StartDirection(cp));
                    cp.wrapRadius *= startDirection.magnitude;
                    cp.wrapStartDirection = startDirection.normalized;
                }
                cp.wrapEnd = m.MultiplyPoint3x4(cp.wrapEnd);
                cp.position = m.MultiplyPoint3x4(cp.position);
                if (cp.followPath != null) TransformArray(cp.followPath, m);
                Vector3 d = m.MultiplyVector(cp.direction);
                cp.direction = d.sqrMagnitude > 1e-12f ? d.normalized : Vector3.forward;
                if (cp.fastenDirection.sqrMagnitude > 1e-12f) cp.fastenDirection = m.MultiplyVector(cp.fastenDirection).normalized;
                if (cp.fastenCover.sqrMagnitude > 1e-12f)
                {
                    float before = cp.fastenCover.magnitude;
                    cp.fastenCover = m.MultiplyVector(cp.fastenCover);
                    float ratio = cp.fastenCover.magnitude / before;
                    cp.fastenCoverRadius *= ratio;
                    cp.fastenCoverHalfWidth *= ratio;
                }
                if (cp.HasSurfaceNormal)
                {
                    cp.surfaceNormal = m.MultiplyVector(cp.surfaceNormal).normalized;
                    cp.surfacePoint = m.MultiplyPoint3x4(cp.surfacePoint);
                }
            }
            TransformArray(initialPositions, m);
            TransformArray(positions, m);
        }

        private static void TransformArray(Vector3[] a, Matrix4x4 m)
        {
            if (a == null) return;
            for (int i = 0; i < a.Length; i++) a[i] = m.MultiplyPoint3x4(a[i]);
        }
    }
}
#endif
