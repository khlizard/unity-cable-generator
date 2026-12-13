#if UNITY_EDITOR
using UnityEngine;

namespace TokageWorks
{
    /// <summary>メッシュのどの軸を使うか</summary>
    public enum CableConnectorAxis
    {
        [InspectorName("+X")] PlusX = 0,
        [InspectorName("-X")] MinusX = 1,
        [InspectorName("+Y")] PlusY = 2,
        [InspectorName("-Y")] MinusY = 3,
        [InspectorName("+Z")] PlusZ = 4,
        [InspectorName("-Z")] MinusZ = 5,
    }

    /// <summary>
    /// 自分で用意したメッシュを、ケーブルの端子として登録するための定義。
    /// 端子の欄で「登録した端子」を選び、この定義を入れると、保存のときにケーブルのメッシュへ合成される。
    /// ScriptableObject はファイル名とクラス名を一致させる必要があるため別ファイルにしている。
    /// </summary>
    [CreateAssetMenu(fileName = "CableConnector", menuName = "TokageWorks/Cable Connector", order = 320)]
    public class CableConnectorDefinition : ScriptableObject
    {
        [Tooltip("一覧や案内に出す名前。空ならアセットの名前")]
        public string displayName;
        [Tooltip("端子のメッシュ")]
        public Mesh mesh;
        [Tooltip("メッシュのサブメッシュごとのマテリアル。空の所は、同梱の端子のマテリアルになる")]
        public Material[] materials = new Material[0];
        [Tooltip("メッシュの大きさの倍率。モデルの単位が合わないときに直す（cm で作ったモデルなら 0.01）")]
        public float meshScale = 1f;
        [Tooltip("メッシュの中で、機材へ向かう向き（ケーブルが入る側から、挿す先へ）")]
        public CableConnectorAxis forwardAxis = CableConnectorAxis.PlusZ;
        [Tooltip("メッシュの中で、端子の上になる向き。「機材へ向かう向き」と別の軸にする")]
        public CableConnectorAxis upAxis = CableConnectorAxis.PlusY;
        [Tooltip("ケーブルの中心が端子に入る点（メッシュの座標。倍率を掛ける前）")]
        public Vector3 cableEntry = Vector3.zero;
        [Tooltip("ケーブルが入る点から、機材の面に当たる面までの長さ (mm)。これより先は機材の中へ入る")]
        public float seatLength = 30f;
        [Tooltip("入口に通せるケーブルの太さ (mm)。これより太いケーブルでは、端子を自動で大きくする。0 なら大きくしない")]
        public float maxCableDiameter = 8f;

        /// <summary>画面に出す名前</summary>
        public string Label => string.IsNullOrEmpty(displayName) ? name : displayName;

        /// <summary>端子として使えるか（メッシュがあり、読める）</summary>
        public bool IsUsable => mesh != null && mesh.vertexCount > 0;

        /// <summary>差し込みの長さ (m)</summary>
        public float SeatLengthMeters => Mathf.Max(seatLength, 0f) * 0.001f;

        /// <summary>入口に通せるケーブルの半径 (m)。0 以下なら決まりなし</summary>
        public float MaxCableRadiusMeters => maxCableDiameter * 0.0005f;

        /// <summary>機材へ向かう向き（メッシュの座標）</summary>
        public Vector3 Forward => ToVector(forwardAxis);

        /// <summary>端子の上（メッシュの座標）。機材へ向かう向きと同じ軸を選んでいたら、別の軸に置き換える</summary>
        public Vector3 Up
        {
            get
            {
                Vector3 forward = Forward;
                Vector3 up = ToVector(upAxis);
                if (Mathf.Abs(Vector3.Dot(forward, up)) > 0.5f)
                {
                    up = Mathf.Abs(forward.y) < 0.5f ? Vector3.up : Vector3.forward;
                }
                return up;
            }
        }

        /// <summary>2 つの向きに同じ軸を選んでいるか</summary>
        public bool AxesConflict => Mathf.Abs(Vector3.Dot(Forward, ToVector(upAxis))) > 0.5f;

        /// <summary>サブメッシュのマテリアル。指定が無ければ null</summary>
        public Material MaterialAt(int subMesh)
        {
            if (materials == null || subMesh < 0 || subMesh >= materials.Length) return null;
            return materials[subMesh];
        }

        public static Vector3 ToVector(CableConnectorAxis axis)
        {
            switch (axis)
            {
                case CableConnectorAxis.PlusX: return Vector3.right;
                case CableConnectorAxis.MinusX: return Vector3.left;
                case CableConnectorAxis.PlusY: return Vector3.up;
                case CableConnectorAxis.MinusY: return Vector3.down;
                case CableConnectorAxis.MinusZ: return Vector3.back;
                default: return Vector3.forward;
            }
        }

        /// <summary>アセットの GUID かパスから定義を読む。見つからなければ null</summary>
        public static CableConnectorDefinition Load(string guidOrPath)
        {
            if (string.IsNullOrEmpty(guidOrPath)) return null;
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guidOrPath);
            if (string.IsNullOrEmpty(path)) path = guidOrPath;
            return UnityEditor.AssetDatabase.LoadAssetAtPath<CableConnectorDefinition>(path);
        }

        private void OnValidate()
        {
            if (meshScale <= 0f) meshScale = 1f;
            seatLength = Mathf.Max(seatLength, 0f);
            maxCableDiameter = Mathf.Max(maxCableDiameter, 0f);
        }
    }
}
#endif
