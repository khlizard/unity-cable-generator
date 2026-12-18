#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 端子のメッシュを作る。断面（円・角丸の四角）を軸に沿って積み重ねた形で、ケーブルのメッシュと同じ頂点リストへ追加する。
    /// UV はテクスチャ（CableConnectorTextures が作る 1 枚）の帯や面の絵を指す。
    /// 寸法は倍率 1 のときの値 (m)。z は軸方向で、ケーブルが入る側が 0。
    /// </summary>
    public static class CableConnectorBuilder
    {
        public const int RADIAL_SEGMENTS = 24;

        // テクスチャの帯（v の範囲）。にじみを避けるため、テクスチャ側の帯より少し内側を使う
        private static readonly Vector2 BAND_KNURL = new Vector2(0.006f, 0.244f);
        private static readonly Vector2 BAND_GROOVE = new Vector2(0.256f, 0.304f);
        private static readonly Vector2 BAND_RING = new Vector2(0.322f, 0.328f);
        private static readonly Vector2 BAND_GOLD = new Vector2(0.352f, 0.358f);
        private static readonly Vector2 BAND_GOLD_SLIT = new Vector2(0.376f, 0.444f);
        private static readonly Vector2 BAND_NICKEL = new Vector2(0.462f, 0.468f);
        private static readonly Vector2 BAND_PLASTIC = new Vector2(0.492f, 0.498f);
        private static readonly Vector2 BAND_RUBBER = new Vector2(0.516f, 0.584f);
        private static readonly Vector2 BAND_BRASS = new Vector2(0.602f, 0.608f);
        private static readonly Vector2 BAND_GRIP = new Vector2(0.632f, 0.648f);
        // 単色の帯（穴の奥の暗い色、白い樹脂）
        private static readonly Vector2 BAND_HOLE = new Vector2(0.666f, 0.674f);
        private static readonly Vector2 BAND_WHITE = new Vector2(0.686f, 0.694f);

        /// <summary>留め具に使う単色の帯（ケーブルの色で変わらない帯だけ）</summary>
        public static Vector2 FastenerBand(CableFastenerColor color)
        {
            switch (color)
            {
                case CableFastenerColor.Black: return BAND_HOLE;
                case CableFastenerColor.Silver: return BAND_NICKEL;
                default: return BAND_WHITE;
            }
        }

        // テクスチャの面の絵（先端の面に平面で貼る）
        // いちばん左のセル（XLR メスの面の絵）は、1.0.0 で保存したケーブルが使っている。今の XLR メスは穴を形で作るので使わない
        private static readonly Rect FACE_IEC_C13 = new Rect(0.26f, 0.71f, 0.23f, 0.23f);
        private static readonly Rect FACE_USB_A = new Rect(0.51f, 0.71f, 0.23f, 0.23f);
        private static readonly Rect FACE_USB_B = new Rect(0.76f, 0.71f, 0.23f, 0.23f);
        // 小さな面の絵（テクスチャのいちばん上の細い帯に、横へ並べてある）
        private static readonly Rect FACE_HDMI = new Rect(0.005f, 0.954f, 0.115f, 0.042f);
        private static readonly Rect FACE_RJ45 = new Rect(0.130f, 0.954f, 0.115f, 0.042f);
        private static readonly Rect FACE_USB_C = new Rect(0.255f, 0.954f, 0.115f, 0.042f);
        private static readonly Rect FACE_VGA = new Rect(0.380f, 0.954f, 0.115f, 0.042f);
        private static readonly Rect FACE_DSUB25 = new Rect(0.505f, 0.954f, 0.115f, 0.042f);
        private static readonly Rect FACE_DVI = new Rect(0.630f, 0.954f, 0.115f, 0.042f);
        private static readonly Rect FACE_CENTRONICS = new Rect(0.755f, 0.954f, 0.115f, 0.042f);

        // ケーブルを端子の中へ差し込んでおく長さ（つなぎ目が曲がっていても隙間が見えない）
        private const float INSERT_DEPTH = 0.003f;
        // ケーブルの入口の余裕
        private const float ENTRY_MARGIN = 0.0006f;

        // L字の端子（倍率 1）。頭は機材へ挿す向きの軸、腕はケーブルが出る向きの軸で、2 つの軸は角で直角に交わる
        // 頭の根元から、機材の面に当たる面までの長さ
        private const float L_HEAD_FACE = 0.013f;
        // 腕の根元（ケーブルの入口）から角までの長さ
        private const float L_ARM = 0.024f;

        // AC アダプターの本体（倍率 1）。頭は箱で、後ろの面から前の面（コンセントに当たる面）までが奥行き。
        // コードは箱の後ろ寄りから出る（床に寝かせたとき、箱が床に沈まないように）
        private const float AC_ADAPTER_DEPTH = 0.026f;
        private const float AC_ADAPTER_HALF_WIDTH = 0.020f;
        private const float AC_ADAPTER_HALF_HEIGHT = 0.026f;
        // 箱の中心を、刃の位置から、コードの出る側へずらす量（刃は箱の上寄りに付く）
        private const float AC_ADAPTER_DROP = 0.008f;
        private const float AC_ADAPTER_CORNER = 0.005f;
        private const float AC_ADAPTER_BUSH = 0.012f;

        /// <summary>L字の、頭の根元から機材の面に当たる面までの長さ（倍率 1）</summary>
        private static float LHeadFace(CableConnectorType type)
        {
            return type == CableConnectorType.AcAdapter ? AC_ADAPTER_DEPTH : L_HEAD_FACE;
        }

        /// <summary>L字の、腕の根元（ケーブルの入口）から角までの長さ（倍率 1）</summary>
        private static float LArm(CableConnectorType type)
        {
            // 箱の下の面までと、その先のブッシュ
            return type == CableConnectorType.AcAdapter ? AC_ADAPTER_HALF_HEIGHT + AC_ADAPTER_DROP + AC_ADAPTER_BUSH : L_ARM;
        }

        private static Section circleSection;

        private static Section Circle
        {
            get
            {
                if (circleSection == null) circleSection = Section.CreateCircle(RADIAL_SEGMENTS);
                return circleSection;
            }
        }

        private static Section smallCircleSection;

        /// <summary>穴などの小さな円に使う、分割の少ない円</summary>
        private static Section SmallCircle
        {
            get
            {
                if (smallCircleSection == null) smallCircleSection = Section.CreateCircle(12);
                return smallCircleSection;
            }
        }

        /// <summary>端子の根元から、機材の面に当たる面までの長さ（倍率 1）</summary>
        private static float BaseSeatLength(CableConnectorType type)
        {
            switch (type)
            {
                case CableConnectorType.Rca: return 0.038f;
                case CableConnectorType.UsbA: return 0.038f;
                case CableConnectorType.UsbB: return 0.040f;
                case CableConnectorType.XlrMale: return 0.047f;
                case CableConnectorType.XlrFemale: return 0.047f;
                case CableConnectorType.Phone: return 0.049f;
                case CableConnectorType.AcPlug2P: return 0.040f;
                case CableConnectorType.AcPlug2PE: return 0.050f;
                case CableConnectorType.IecC13: return 0.040f;
                case CableConnectorType.CType30A: return 0.090f;
                case CableConnectorType.Hdmi: return 0.040f;
                case CableConnectorType.UsbC: return 0.030f;
                case CableConnectorType.Rj45: return 0.0275f;
                case CableConnectorType.MiniPhone: return 0.030f;
                case CableConnectorType.Speakon: return 0.052f;
                case CableConnectorType.Xlr5Male: return 0.047f;
                case CableConnectorType.Xlr5Female: return 0.047f;
                case CableConnectorType.Bnc: return 0.032f;
                case CableConnectorType.IecC14: return 0.040f;
                case CableConnectorType.DcPlug: return 0.026f;
                case CableConnectorType.Vga: return 0.047f;
                case CableConnectorType.Dvi: return 0.0505f;
                case CableConnectorType.DSub25: return 0.052f;
                case CableConnectorType.Centronics36: return 0.056f;
                // L字は、機材の面から、頭の軸と腕の軸が交わる角までの長さ
                case CableConnectorType.DcPlugL: return L_HEAD_FACE - 0.0065f;
                case CableConnectorType.MiniPhoneL: return L_HEAD_FACE - 0.0055f;
                case CableConnectorType.AcAdapter: return AC_ADAPTER_DEPTH - AC_ADAPTER_CORNER;
                default: return 0f;
            }
        }

        /// <summary>倍率 1 の入口に通せるケーブルの最大半径</summary>
        private static float MaxCableRadius(CableConnectorType type)
        {
            switch (type)
            {
                case CableConnectorType.Rca: return 0.0034f;
                case CableConnectorType.UsbA: return 0.0028f;
                case CableConnectorType.UsbB: return 0.0028f;
                case CableConnectorType.XlrMale: return 0.0045f;
                case CableConnectorType.XlrFemale: return 0.0045f;
                case CableConnectorType.Phone: return 0.0040f;
                case CableConnectorType.AcPlug2P: return 0.0045f;
                case CableConnectorType.AcPlug2PE: return 0.0060f;
                case CableConnectorType.IecC13: return 0.0045f;
                case CableConnectorType.CType30A: return 0.0110f;
                case CableConnectorType.Hdmi: return 0.0036f;
                case CableConnectorType.UsbC: return 0.0024f;
                case CableConnectorType.Rj45: return 0.0034f;
                case CableConnectorType.MiniPhone: return 0.0026f;
                case CableConnectorType.Speakon: return 0.0075f;
                case CableConnectorType.Xlr5Male: return 0.0045f;
                case CableConnectorType.Xlr5Female: return 0.0045f;
                case CableConnectorType.Bnc: return 0.0033f;
                case CableConnectorType.IecC14: return 0.0045f;
                case CableConnectorType.DcPlug: return 0.0026f;
                case CableConnectorType.Vga: return 0.0045f;
                case CableConnectorType.Dvi: return 0.0045f;
                case CableConnectorType.DSub25: return 0.0045f;
                case CableConnectorType.Centronics36: return 0.0045f;
                case CableConnectorType.DcPlugL: return 0.0026f;
                case CableConnectorType.MiniPhoneL: return 0.0026f;
                case CableConnectorType.AcAdapter: return 0.0030f;
                default: return 1f;
            }
        }

        /// <summary>実際の倍率。ケーブルが太くて入口に通らないときは、通る大きさまで自動で大きくする。</summary>
        public static float GetEffectiveScale(CableConnectorType type, float scale, float cableRadius)
        {
            scale = Mathf.Max(scale, 0.01f);
            if (type == CableConnectorType.None) return scale;
            return Mathf.Max(scale, cableRadius / MaxCableRadius(type));
        }

        /// <summary>端子の根元（ケーブルが入る面）から、端点に合わせる面までの長さ</summary>
        public static float GetSeatLength(CableConnectorType type, float scale, float cableRadius)
        {
            if (type == CableConnectorType.None) return 0f;
            return BaseSeatLength(type) * GetEffectiveScale(type, scale, cableRadius);
        }

        // ---------------------------------------------------------------
        // 登録した端子（CableConnectorDefinition）
        // ---------------------------------------------------------------

        /// <summary>種類が「登録した端子」なのに定義が使えないときは、端子なしとして扱う</summary>
        public static CableConnectorType Resolve(CableConnectorType type, CableConnectorDefinition definition)
        {
            if (type != CableConnectorType.Custom) return type;
            return definition != null && definition.IsUsable ? CableConnectorType.Custom : CableConnectorType.None;
        }

        /// <summary>実際の倍率（登録した端子も含む）</summary>
        public static float GetEffectiveScale(CableConnectorType type, CableConnectorDefinition definition, float scale, float cableRadius)
        {
            if (type != CableConnectorType.Custom) return GetEffectiveScale(type, scale, cableRadius);
            scale = Mathf.Max(scale, 0.01f);
            if (definition == null) return scale;
            float max = definition.MaxCableRadiusMeters;
            return max > 1e-6f ? Mathf.Max(scale, cableRadius / max) : scale;
        }

        /// <summary>端子の根元から、端点に合わせる面までの長さ（登録した端子も含む）</summary>
        public static float GetSeatLength(CableConnectorType type, CableConnectorDefinition definition, float scale, float cableRadius)
        {
            if (type != CableConnectorType.Custom) return GetSeatLength(type, scale, cableRadius);
            if (definition == null) return 0f;
            return definition.SeatLengthMeters * GetEffectiveScale(type, definition, scale, cableRadius);
        }

        /// <summary>ケーブルのメッシュを端から切り詰める長さ（登録した端子も含む）</summary>
        public static float GetTrimLength(CableConnectorType type, CableConnectorDefinition definition, float scale, float cableRadius)
        {
            if (type != CableConnectorType.Custom) return GetTrimLength(type, scale, cableRadius);
            float s = GetEffectiveScale(type, definition, scale, cableRadius);
            return Mathf.Max(GetSeatLength(type, definition, scale, cableRadius) - INSERT_DEPTH * s, 0f);
        }

        // 登録した端子を選んだのに、定義が入っていないときの名前
        private const string CUSTOM_UNSET = "登録した端子（未設定）";

        /// <summary>端子の、画面に出す名前（登録した端子は、定義の名前）</summary>
        public static string DisplayName(CableConnectorType type, CableConnectorDefinition definition)
        {
            if (type != CableConnectorType.Custom) return DisplayName(type);
            return definition != null ? definition.Label : L.T(CUSTOM_UNSET);
        }

        /// <summary>端子の短い名前。画面に出す名前から、説明の括弧（「（機材の電源入口）」など）を外したもの</summary>
        public static string ShortName(CableConnectorType type, CableConnectorDefinition definition)
        {
            // ツールが持っている名前は、訳す前の名前から括弧を外して、それを訳す（訳した文を切らない）。登録した端子は、付けた名前のまま切る
            if (type == CableConnectorType.None) return DisplayName(type);
            bool bundled = type != CableConnectorType.Custom || definition == null;
            string full = type != CableConnectorType.Custom ? SourceName(type) : definition == null ? CUSTOM_UNSET : definition.Label;
            int paren = full.IndexOf('（');
            string cut = paren > 0 ? full.Substring(0, paren) : full;
            return bundled ? L.T(cut) : cut;
        }

        private static readonly List<Vector3> customVertices = new List<Vector3>();
        private static readonly List<Vector3> customNormals = new List<Vector3>();
        private static readonly List<Vector4> customTangents = new List<Vector4>();
        private static readonly List<Vector2> customUvs = new List<Vector2>();
        private static readonly List<int> customIndices = new List<int>();

        /// <summary>
        /// 登録した端子のメッシュを、向きと位置を合わせて追加する。
        /// origin は端子の根元（ケーブルが入る点）、axis は先端へ向かう向き、roll は軸まわりの回転（度）。
        /// trianglesBySubMesh[i] は、定義のメッシュの i 番目のサブメッシュの三角形を入れる先。
        /// </summary>
        public static void AppendCustom(CableConnectorDefinition definition, List<Vector3> vertices, List<Vector3> normals,
            List<Vector4> tangents, List<Vector2> uvs, IList<List<int>> trianglesBySubMesh, Vector3 origin, Vector3 axis,
            float cableRadius, float scale, float roll = 0f)
        {
            if (definition == null || !definition.IsUsable) return;
            if (axis.sqrMagnitude < 1e-12f) return;
            axis = axis.normalized;
            Mesh mesh = definition.mesh;
            float s = GetEffectiveScale(CableConnectorType.Custom, definition, scale, cableRadius) * Mathf.Max(definition.meshScale, 1e-6f);

            // メッシュの中の基準（右・上・前）と、置く先の基準（右・上・軸）。どちらも 右 = 上 × 前 なので、裏返らない
            Vector3 modelForward = definition.Forward;
            Vector3 modelUp = definition.Up;
            Vector3 modelRight = Vector3.Cross(modelUp, modelForward);
            Vector3 up = Quaternion.AngleAxis(roll, axis) * RollBaseUp(axis);
            Vector3 right = Vector3.Cross(up, axis);

            mesh.GetVertices(customVertices);
            mesh.GetNormals(customNormals);
            mesh.GetTangents(customTangents);
            mesh.GetUVs(0, customUvs);
            int count = customVertices.Count;
            bool hasNormals = customNormals.Count == count;
            bool hasTangents = customTangents.Count == count;
            bool hasUvs = customUvs.Count == count;

            int baseIndex = vertices.Count;
            for (int i = 0; i < count; i++)
            {
                Vector3 local = customVertices[i] - definition.cableEntry;
                vertices.Add(origin + (right * Vector3.Dot(local, modelRight) + up * Vector3.Dot(local, modelUp) +
                    axis * Vector3.Dot(local, modelForward)) * s);
                Vector3 n = hasNormals ? customNormals[i] : modelForward;
                Vector3 normal = right * Vector3.Dot(n, modelRight) + up * Vector3.Dot(n, modelUp) + axis * Vector3.Dot(n, modelForward);
                normals.Add(normal.sqrMagnitude > 1e-12f ? normal.normalized : axis);
                if (hasTangents)
                {
                    Vector4 t4 = customTangents[i];
                    var t = new Vector3(t4.x, t4.y, t4.z);
                    Vector3 tangent = right * Vector3.Dot(t, modelRight) + up * Vector3.Dot(t, modelUp) + axis * Vector3.Dot(t, modelForward);
                    tangents.Add(new Vector4(tangent.x, tangent.y, tangent.z, t4.w));
                }
                else
                {
                    tangents.Add(new Vector4(right.x, right.y, right.z, 1f));
                }
                uvs.Add(hasUvs ? customUvs[i] : Vector2.zero);
            }
            int subMeshCount = Mathf.Min(mesh.subMeshCount, trianglesBySubMesh.Count);
            for (int sub = 0; sub < subMeshCount; sub++)
            {
                if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                mesh.GetTriangles(customIndices, sub);
                List<int> target = trianglesBySubMesh[sub];
                for (int i = 0; i < customIndices.Count; i++) target.Add(baseIndex + customIndices[i]);
            }
        }

        /// <summary>端子の、画面に出す名前（「端子」の欄と同じ）。どちらに挿す側かが名前から分からないものには、それを足す</summary>
        public static string DisplayName(CableConnectorType type)
        {
            if (type == CableConnectorType.None) return L.T("なし");
            string label = L.T(SourceName(type));
            if (type == CableConnectorType.AcPlug2P || type == CableConnectorType.AcPlug2PE) label += L.T("（コンセントに挿す側）");
            return label;
        }

        /// <summary>
        /// 端子の名前の、訳す前の文字（「端子」の欄に出す名前。enum の InspectorName に書いてある日本語）。
        /// 差し込み口の名前の [ ] に書かれた日本語の名前と比べるのに使う
        /// </summary>
        public static string SourceName(CableConnectorType type)
        {
            string label = type.ToString();
            System.Reflection.FieldInfo field = typeof(CableConnectorType).GetField(label);
            if (field != null)
            {
                object[] found = field.GetCustomAttributes(typeof(UnityEngine.InspectorNameAttribute), false);
                if (found.Length > 0) label = ((UnityEngine.InspectorNameAttribute)found[0]).displayName;
            }
            return label;
        }

        /// <summary>色の輪がある端子か（ない端子は、色を変えても見た目が変わらない）</summary>
        public static bool UsesColorRing(CableConnectorType type)
        {
            return type == CableConnectorType.Rca || type == CableConnectorType.XlrMale ||
                   type == CableConnectorType.XlrFemale || type == CableConnectorType.Phone ||
                   type == CableConnectorType.Xlr5Male || type == CableConnectorType.Xlr5Female;
        }

        /// <summary>
        /// 回転 0 度のときの「端子の上」。軸（ケーブル側から先端へ向かう向き）に垂直で、ワールドの上にいちばん近い向き。
        /// 軸がほぼ鉛直のときはワールドの上が使えないので、ワールドの右（+X）を基準にする。
        /// </summary>
        public static Vector3 RollBaseUp(Vector3 axis)
        {
            Vector3 reference = Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right;
            return (reference - axis * Vector3.Dot(reference, axis)).normalized;
        }

        /// <summary>
        /// 3 本並びで、3 つの端子を並べる向き（黄 → 赤の向き）。端子の上（回転 roll を足した RollBaseUp）と軸に直交する。
        /// </summary>
        public static Vector3 TripleRowDirection(Vector3 axis, float roll)
        {
            if (axis.sqrMagnitude < 1e-12f) return Vector3.right;
            axis = axis.normalized;
            Vector3 up = Quaternion.AngleAxis(roll, axis) * RollBaseUp(axis);
            Vector3 row = Vector3.Cross(up, axis);
            return row.sqrMagnitude < 1e-12f ? Vector3.right : row.normalized;
        }

        /// <summary>端子の上を up に向けるための回転（度）。axis は端子の軸（ケーブル側から先端へ向かう向き）。</summary>
        public static float ComputeRoll(Vector3 axis, Vector3 up)
        {
            if (axis.sqrMagnitude < 1e-10f) return 0f;
            axis = axis.normalized;
            Vector3 baseUp = RollBaseUp(axis);
            Vector3 projected = up - axis * Vector3.Dot(up, axis);
            if (projected.sqrMagnitude < 1e-10f || baseUp.sqrMagnitude < 1e-10f) return 0f;
            return Vector3.SignedAngle(baseUp, projected.normalized, axis);
        }

        /// <summary>ケーブルのメッシュを端から切り詰める長さ（端子の中へ少し差し込むぶんを残す）</summary>
        public static float GetTrimLength(CableConnectorType type, float scale, float cableRadius)
        {
            if (type == CableConnectorType.None) return 0f;
            float s = GetEffectiveScale(type, scale, cableRadius);
            // L字は、ケーブルが腕の中へ入る。切り詰める長さも腕の長さで決まる
            if (IsLShaped(type)) return Mathf.Max(LArm(type) - INSERT_DEPTH, 0f) * s;
            return Mathf.Max(GetSeatLength(type, scale, cableRadius) - INSERT_DEPTH * s, 0f);
        }

        // ---------------------------------------------------------------
        // L字の端子
        // ---------------------------------------------------------------

        /// <summary>L字（直角に曲がった）の端子か</summary>
        public static bool IsLShaped(CableConnectorType type)
        {
            return type == CableConnectorType.DcPlugL || type == CableConnectorType.MiniPhoneL || type == CableConnectorType.AcAdapter;
        }

        /// <summary>
        /// L字のうち、ケーブルの出る向きが差し込み口で決まる端子か。
        /// AC アダプターは刃が 2 枚あるので、コンセントの穴の向きに合わせて挿す。コードは、コンセントの下へ出る。
        /// 丸いプラグ（DC・ミニプラグ）は、どの向きにも挿せるので、使う人が決める
        /// </summary>
        public static bool LExitFollowsPort(CableConnectorType type)
        {
            return type == CableConnectorType.AcAdapter;
        }

        /// <summary>
        /// 差し込み口（上の向きが up）に挿したときの、端子の回転（度）。axis は端子の軸（端点へ入っていく向き）。
        /// ふつうの端子は、端子の上を差し込み口の上に合わせる。AC アダプターは、コードが差し込み口の下へ出るよう合わせる
        /// </summary>
        public static float PortRoll(CableConnectorType type, Vector3 axis, Vector3 up)
        {
            return ComputeRoll(axis, LExitFollowsPort(type) ? -up : up);
        }

        /// <summary>つなぐ先が無いときの、はじめの回転（度）。AC アダプターは、コードが下へ出る向き</summary>
        public static float DefaultRoll(CableConnectorType type)
        {
            return LExitFollowsPort(type) ? 180f : 0f;
        }

        /// <summary>L字の端子の、腕（ケーブルの入口から角まで）の実寸の長さ。L字でなければ 0</summary>
        public static float GetLArmLength(CableConnectorType type, float scale, float cableRadius)
        {
            if (!IsLShaped(type)) return 0f;
            return LArm(type) * GetEffectiveScale(type, scale, cableRadius);
        }

        /// <summary>頭の軸（機材へ挿す向き）の位置。頭の根元から角までの長さ（倍率 1）</summary>
        private static float LCornerAlongHead(CableConnectorType type)
        {
            if (type == CableConnectorType.AcAdapter) return AC_ADAPTER_CORNER;
            return type == CableConnectorType.MiniPhoneL ? 0.0055f : 0.0065f;
        }

        /// <summary>
        /// L字の端子から、ケーブルが出る向き。insertAxis は機材へ挿す向き。
        /// 回転 0 度で、ワールドの上にいちばん近い向き（Scene ビューの黄色い線と同じ）
        /// </summary>
        public static Vector3 LExitDirection(Vector3 insertAxis, float roll)
        {
            if (insertAxis.sqrMagnitude < 1e-12f) return Vector3.up;
            Vector3 a = insertAxis.normalized;
            return Quaternion.AngleAxis(roll, a) * RollBaseUp(a);
        }

        /// <summary>
        /// 機材につながない（床に寝かせた）L字の端子の、頭の向き。ケーブルが出る向き exit に直角で、水平。
        /// roll で exit のまわりに回す。exit がほぼ鉛直のときは、ワールドの右（+X）を基準にする
        /// </summary>
        public static Vector3 LLyingAxis(Vector3 exit, float roll)
        {
            if (exit.sqrMagnitude < 1e-12f) return Vector3.forward;
            exit = exit.normalized;
            Vector3 lying = Vector3.Cross(exit, Vector3.up);
            if (lying.sqrMagnitude < 1e-6f) lying = Vector3.Cross(exit, Vector3.right);
            lying.Normalize();
            return Quaternion.AngleAxis(roll, exit) * lying;
        }

        /// <summary>
        /// 床に寝かせた L字の端子の、頭の向き（種類ごと）。AC アダプターは、箱の広い面を下にして、刃を上へ向ける
        /// （回転では変わらない）。ほかは LLyingAxis(exit, roll) と同じ
        /// </summary>
        public static Vector3 LLyingAxis(CableConnectorType type, Vector3 exit, float roll)
        {
            if (type != CableConnectorType.AcAdapter) return LLyingAxis(exit, roll);
            if (exit.sqrMagnitude < 1e-12f) return Vector3.up;
            exit = exit.normalized;
            Vector3 up = Vector3.up - exit * Vector3.Dot(Vector3.up, exit);
            if (up.sqrMagnitude < 1e-6f) up = Vector3.right - exit * Vector3.Dot(Vector3.right, exit);
            return up.normalized;
        }

        /// <summary>
        /// 端子を追加する。origin は端子の根元（ケーブルが入る面の中心）、axis は先端へ向かう向き。
        /// roll は軸まわりの回転（度）。0 のとき、端子の上はワールドの上を向く。
        /// L字の端子だけは、origin は角（頭の軸と腕の軸が交わる点）、axis は機材へ挿す向き、
        /// ケーブルが出る向きは LExitDirection(axis, roll)。
        /// molded は RCA だけに効く。true なら胴を樹脂で作り、胴の色が付く（3 本並びの AV ケーブル）。
        /// </summary>
        public static void Append(CableConnectorType type, List<Vector3> vertices, List<Vector3> normals, List<Vector4> tangents,
            List<Vector2> uvs, List<int> triangles, Vector3 origin, Vector3 axis, float cableRadius, float scale, float roll = 0f,
            bool molded = false)
        {
            if (type == CableConnectorType.None) return;
            if (axis.sqrMagnitude < 1e-12f) return;
            if (IsLShaped(type))
            {
                AppendLShaped(type, vertices, normals, tangents, uvs, triangles, origin, axis.normalized, cableRadius, scale, roll);
                return;
            }
            var loft = new Loft(vertices, normals, tangents, uvs, triangles, origin, axis.normalized, roll,
                GetEffectiveScale(type, scale, cableRadius));
            // 寸法は倍率 1 の値で書くので、実寸のケーブル半径は倍率で割っておく
            float cable = cableRadius / loft.Scale;
            switch (type)
            {
                case CableConnectorType.Rca: AppendRca(loft, cable, molded); break;
                case CableConnectorType.UsbA: AppendUsbA(loft, cable); break;
                case CableConnectorType.UsbB: AppendUsbB(loft, cable); break;
                case CableConnectorType.XlrMale: AppendXlr(loft, cable, true, false); break;
                case CableConnectorType.XlrFemale: AppendXlr(loft, cable, false, false); break;
                case CableConnectorType.Xlr5Male: AppendXlr(loft, cable, true, true); break;
                case CableConnectorType.Xlr5Female: AppendXlr(loft, cable, false, true); break;
                case CableConnectorType.Hdmi: AppendHdmi(loft, cable); break;
                case CableConnectorType.UsbC: AppendUsbC(loft, cable); break;
                case CableConnectorType.Rj45: AppendRj45(loft, cable); break;
                case CableConnectorType.MiniPhone: AppendMiniPhone(loft, cable); break;
                case CableConnectorType.Speakon: AppendSpeakon(loft, cable); break;
                case CableConnectorType.Bnc: AppendBnc(loft, cable); break;
                case CableConnectorType.IecC14: AppendIecC14(loft, cable); break;
                case CableConnectorType.DcPlug: AppendDcPlug(loft, cable); break;
                case CableConnectorType.Vga: AppendVga(loft, cable); break;
                case CableConnectorType.Dvi: AppendDvi(loft, cable); break;
                case CableConnectorType.DSub25: AppendDSub25(loft, cable); break;
                case CableConnectorType.Centronics36: AppendCentronics36(loft, cable); break;
                case CableConnectorType.Phone: AppendPhone(loft, cable); break;
                case CableConnectorType.AcPlug2P: AppendAcPlug2P(loft, cable); break;
                case CableConnectorType.AcPlug2PE: AppendAcPlug2PE(loft, cable); break;
                case CableConnectorType.IecC13: AppendIecC13(loft, cable); break;
                case CableConnectorType.CType30A: AppendCType30A(loft, cable); break;
            }
        }

        /// <summary>L字の端子。頭（機材へ挿す向き）と腕（ケーブルが出る向き）を、別の積み重ねで作る</summary>
        private static void AppendLShaped(CableConnectorType type, List<Vector3> vertices, List<Vector3> normals, List<Vector4> tangents,
            List<Vector2> uvs, List<int> triangles, Vector3 corner, Vector3 insertAxis, float cableRadius, float scale, float roll)
        {
            float s = GetEffectiveScale(type, scale, cableRadius);
            float cable = cableRadius / s;
            Vector3 exit = LExitDirection(insertAxis, roll);
            // 頭：根元は角から軸の後ろ側へ。上はケーブルが出る側
            Vector3 headOrigin = corner - insertAxis * (LCornerAlongHead(type) * s);
            var head = new Loft(vertices, normals, tangents, uvs, triangles, headOrigin, insertAxis, exit, s);
            // 腕：ケーブルの入口から角へ向かう（z が増えるほど角に近い）
            Vector3 armOrigin = corner + exit * (LArm(type) * s);
            var arm = new Loft(vertices, normals, tangents, uvs, triangles, armOrigin, -exit, insertAxis, s);
            switch (type)
            {
                case CableConnectorType.DcPlugL:
                    AppendDcPlugLHead(head);
                    AppendDcPlugLArm(arm, cable);
                    break;
                case CableConnectorType.MiniPhoneL:
                    AppendMiniPhoneLHead(head);
                    AppendMiniPhoneLArm(arm, cable);
                    break;
                case CableConnectorType.AcAdapter:
                    AppendAcAdapterHead(head);
                    AppendAcAdapterArm(arm, cable);
                    break;
            }
        }

        // ---------------------------------------------------------------
        // 共通の部品
        // ---------------------------------------------------------------

        /// <summary>ケーブルの入口（後ろ向きの面）と、先へ広がるブッシュ。ブッシュの先の半径を返す。</summary>
        private static void AppendBoot(Loft loft, float cable, float length, float endRadius, Vector2 band)
        {
            float entry = Mathf.Min(cable + ENTRY_MARGIN, endRadius - 0.0002f);
            loft.Tube(0f, cable * 0.8f, 0f, entry, BAND_PLASTIC);
            loft.Tube(0f, entry, length, endRadius, band);
        }

        /// <summary>断面をそのまま伸ばした柱。両端を面でふさぐかどうかを選べる。</summary>
        private static void AppendPrism(Loft loft, Section section, float z0, float z1, Vector2 band, bool capBack, bool capFront)
        {
            if (capBack) loft.Segment(section, z0, Vector2.zero, z0, Vector2.one, band);
            loft.Segment(section, z0, Vector2.one, z1, Vector2.one, band);
            if (capFront) loft.Segment(section, z1, Vector2.one, z1, Vector2.zero, band);
        }

        /// <summary>丸いピン。先は面取りしてふさぐ。</summary>
        private static void AppendRoundPin(Loft loft, Vector2 offset, float radius, float z0, float z1, Vector2 band)
        {
            loft.Offset = offset;
            float chamfer = Mathf.Min(radius * 0.6f, (z1 - z0) * 0.3f);
            loft.Tube(z0, radius, z1 - chamfer, radius, band);
            loft.Tube(z1 - chamfer, radius, z1, radius * 0.55f, band);
            loft.Tube(z1, radius * 0.55f, z1, 0f, band);
            loft.Offset = Vector2.zero;
        }

        /// <summary>平たい刃。先は少し細くしてふさぐ。</summary>
        private static void AppendBlade(Loft loft, Vector2 offset, float halfWidth, float halfHeight, float z0, float z1, Vector2 band)
        {
            Section section = Section.CreateRoundedRect(halfWidth, halfHeight, 0.0002f, 0.0002f, 1);
            loft.Offset = offset;
            float chamfer = 0.0012f;
            loft.Segment(section, z0, Vector2.one, z1 - chamfer, Vector2.one, band);
            loft.Segment(section, z1 - chamfer, Vector2.one, z1, new Vector2(0.6f, 0.85f), band);
            loft.Segment(section, z1, new Vector2(0.6f, 0.85f), z1, Vector2.zero, band);
            loft.Offset = Vector2.zero;
        }

        // ---------------------------------------------------------------
        // 各端子
        // ---------------------------------------------------------------

        /// <summary>RCA プラグ。断面を根元から先端へ一筆書きでたどる（進む向きの左側が面の表になる）。</summary>
        /// <summary>
        /// RCA。molded が false なら金属のローレットの胴（ふつうの RCA ケーブル）。
        /// true なら胴と根元を樹脂で作り、胴の色（ケーブルの色）が付く（3 本並びの AV ケーブル。黄・白・赤の胴で見分ける）。
        /// 寸法はどちらも同じ。
        /// </summary>
        private static void AppendRca(Loft loft, float cable, bool molded)
        {
            // 色の輪は幅 6 mm（BODY_END〜RING_END）。機材に挿したとき外に見える色はこの輪だけなので、離れても見分けられる幅にしてある
            const float BUSH_END = 0.010f, BODY_END = 0.030f, RING_END = 0.036f, FLANGE_END = 0.038f;
            const float SHELL_END = 0.047f, SHELL_BOTTOM = 0.039f, PIN_END = 0.052f;
            const float BUSH_RADIUS = 0.0042f, BODY_RADIUS = 0.0055f, RING_RADIUS = 0.0052f, FLANGE_RADIUS = 0.0062f;
            const float SHELL_OUTER = 0.0045f, SHELL_INNER = 0.0040f, PIN_RADIUS = 0.0016f, c = 0.0005f;
            Vector2 bush = molded ? BAND_RUBBER : BAND_GROOVE;
            Vector2 bodyEdge = molded ? BAND_PLASTIC : BAND_GOLD;
            Vector2 body = molded ? BAND_PLASTIC : BAND_KNURL;

            AppendBoot(loft, cable, BUSH_END, BUSH_RADIUS, bush);
            // 胴（ローレットか樹脂）。両端は面取り
            loft.Tube(BUSH_END, BUSH_RADIUS, BUSH_END, BODY_RADIUS - c, bodyEdge);
            loft.Tube(BUSH_END, BODY_RADIUS - c, BUSH_END + c, BODY_RADIUS, bodyEdge);
            loft.Tube(BUSH_END + c, BODY_RADIUS, BODY_END - c, BODY_RADIUS, body);
            loft.Tube(BODY_END - c, BODY_RADIUS, BODY_END, RING_RADIUS, bodyEdge);
            // 色の輪
            loft.Tube(BODY_END, RING_RADIUS, RING_END, RING_RADIUS, BAND_RING);
            // つば
            loft.Tube(RING_END, RING_RADIUS, RING_END, FLANGE_RADIUS, BAND_GOLD);
            loft.Tube(RING_END, FLANGE_RADIUS, FLANGE_END, FLANGE_RADIUS, BAND_GOLD);
            loft.Tube(FLANGE_END, FLANGE_RADIUS, FLANGE_END, SHELL_OUTER, BAND_GOLD);
            // 外筒（外側 → 縁 → 内側 → 底）。内側は開いた端から奥へ戻るので、帯の向きを逆にしてスリットの位置を合わせる
            loft.Tube(FLANGE_END, SHELL_OUTER, SHELL_END, SHELL_OUTER, BAND_GOLD_SLIT);
            loft.Tube(SHELL_END, SHELL_OUTER, SHELL_END, SHELL_INNER, BAND_GOLD);
            loft.Tube(SHELL_END, SHELL_INNER, SHELL_BOTTOM, SHELL_INNER, new Vector2(BAND_GOLD_SLIT.y, BAND_GOLD_SLIT.x));
            loft.Tube(SHELL_BOTTOM, SHELL_INNER, SHELL_BOTTOM, PIN_RADIUS, BAND_RING);
            // 中心ピン
            loft.Tube(SHELL_BOTTOM, PIN_RADIUS, PIN_END - 2f * c, PIN_RADIUS, BAND_GOLD);
            loft.Tube(PIN_END - 2f * c, PIN_RADIUS, PIN_END, PIN_RADIUS * 0.55f, BAND_GOLD);
            loft.Tube(PIN_END, PIN_RADIUS * 0.55f, PIN_END, 0f, BAND_GOLD);
        }

        /// <summary>USB Type-A。黒い樹脂の胴と、平たい金属の殻。</summary>
        private static void AppendUsbA(Loft loft, float cable)
        {
            const float BOOT_END = 0.012f, BODY_END = 0.038f, SHELL_END = 0.050f;
            AppendBoot(loft, cable, BOOT_END, 0.0034f, BAND_RUBBER);
            Section body = Section.CreateRoundedRect(0.008f, 0.004f, 0.0015f, 0.0015f, 2);
            loft.Segment(body, BOOT_END, Vector2.zero, BOOT_END, new Vector2(0.8f, 0.8f), BAND_PLASTIC);
            loft.Segment(body, BOOT_END, new Vector2(0.8f, 0.8f), BOOT_END + 0.003f, Vector2.one, BAND_PLASTIC);
            loft.Segment(body, BOOT_END + 0.003f, Vector2.one, BODY_END, Vector2.one, BAND_PLASTIC);
            loft.Segment(body, BODY_END, Vector2.one, BODY_END, Vector2.zero, BAND_PLASTIC);
            Section shell = Section.CreateRoundedRect(0.006f, 0.00225f, 0.0004f, 0.0004f, 1);
            loft.Segment(shell, BODY_END, Vector2.one, SHELL_END, Vector2.one, BAND_NICKEL);
            loft.Face(shell, SHELL_END, FACE_USB_A);
        }

        /// <summary>USB Type-B。黒い樹脂の胴と、上の角を落とした四角い殻。</summary>
        private static void AppendUsbB(Loft loft, float cable)
        {
            const float BOOT_END = 0.012f, BODY_END = 0.040f, SHELL_END = 0.050f;
            AppendBoot(loft, cable, BOOT_END, 0.0034f, BAND_RUBBER);
            Section body = Section.CreateRoundedRect(0.006f, 0.0055f, 0.0015f, 0.0015f, 2);
            loft.Segment(body, BOOT_END, Vector2.zero, BOOT_END, new Vector2(0.8f, 0.8f), BAND_PLASTIC);
            loft.Segment(body, BOOT_END, new Vector2(0.8f, 0.8f), BOOT_END + 0.003f, Vector2.one, BAND_PLASTIC);
            loft.Segment(body, BOOT_END + 0.003f, Vector2.one, BODY_END, Vector2.one, BAND_PLASTIC);
            loft.Segment(body, BODY_END, Vector2.one, BODY_END, Vector2.zero, BAND_PLASTIC);
            Section shell = Section.CreateRoundedRect(0.004f, 0.00365f, 0.0018f, 0.0004f, 1);
            loft.Segment(shell, BODY_END, Vector2.one, SHELL_END, Vector2.one, BAND_NICKEL);
            loft.Face(shell, SHELL_END, FACE_USB_B);
        }

        /// <summary>XLR のピン（メスは穴）の位置。3 ピンは正三角形、5 ピンは上を空けて 60 度おき。</summary>
        private static Vector2 XlrPinOffset(bool fivePin, int index)
        {
            float angle = (fivePin ? 150f + 60f * index : 30f + 120f * index) * Mathf.Deg2Rad;
            float circle = fivePin ? XLR5_PIN_CIRCLE : XLR3_PIN_CIRCLE;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * circle;
        }

        /// <summary>
        /// XLR（ケーブル側）。3 ピンと 5 ピン（DMX）で共通。
        /// オスは筒の中にピンが並び、筒の上にメスのラッチが掛かる窓がある。
        /// メスは先の 15mm が一段細く（オスの筒に入る太さ）、胴の上にラッチの押しボタンが付く。
        /// どちらも、先の 15mm が機材の中へ入る。
        /// </summary>
        private static void AppendXlr(Loft loft, float cable, bool male, bool fivePin)
        {
            const float BOOT_END = 0.020f, RING_END = 0.023f, SEAT = 0.047f, BODY_END = 0.062f;
            const float BOOT_RADIUS = 0.0068f, BODY_RADIUS = 0.0095f, c = 0.0006f;
            int pinCount = fivePin ? 5 : 3;
            float pinRadius = fivePin ? 0.0010f : 0.0012f;
            AppendBoot(loft, cable, BOOT_END, BOOT_RADIUS, BAND_RUBBER);
            // 色の輪をはさんで、金属の筒
            loft.Tube(BOOT_END, BOOT_RADIUS, BOOT_END, BODY_RADIUS - 0.0008f, BAND_NICKEL);
            loft.Tube(BOOT_END, BODY_RADIUS - 0.0008f, RING_END, BODY_RADIUS - 0.0008f, BAND_RING);
            loft.Tube(RING_END, BODY_RADIUS - 0.0008f, RING_END, BODY_RADIUS - c, BAND_NICKEL);
            loft.Tube(RING_END, BODY_RADIUS - c, RING_END + c, BODY_RADIUS, BAND_NICKEL);
            if (male)
            {
                const float INNER_RADIUS = 0.0083f, BOTTOM = 0.048f, PIN_END = 0.0605f;
                loft.Tube(RING_END + c, BODY_RADIUS, BODY_END - c, BODY_RADIUS, BAND_NICKEL);
                loft.Tube(BODY_END - c, BODY_RADIUS, BODY_END, BODY_RADIUS - c * 0.5f, BAND_NICKEL);
                loft.Tube(BODY_END, BODY_RADIUS - c * 0.5f, BODY_END, INNER_RADIUS, BAND_NICKEL);
                loft.Tube(BODY_END, INNER_RADIUS, BOTTOM, INNER_RADIUS, BAND_NICKEL);
                loft.Tube(BOTTOM, INNER_RADIUS, BOTTOM, 0f, BAND_PLASTIC);
                for (int i = 0; i < pinCount; i++)
                {
                    AppendRoundPin(loft, XlrPinOffset(fivePin, i), pinRadius, BOTTOM, PIN_END, BAND_NICKEL);
                }
                // メスのラッチが掛かる窓（上側）。筒の面のすぐ外に、暗い色の面を貼る
                Section window = Section.CreateArc(0f, 13f, 4);
                float windowRadius = BODY_RADIUS + DECAL_LIFT;
                loft.Segment(window, 0.0515f, new Vector2(windowRadius, windowRadius), 0.0560f, new Vector2(windowRadius, windowRadius), BAND_HOLE);
            }
            else
            {
                const float NOSE_RADIUS = 0.0079f, FACE_RADIUS = 0.0070f, FACE = BODY_END - 0.0006f;
                // 太い胴は機材の面まで。そこから先は、オスの筒に入る細い筒
                loft.Tube(RING_END + c, BODY_RADIUS, SEAT - c, BODY_RADIUS, BAND_NICKEL);
                loft.Tube(SEAT - c, BODY_RADIUS, SEAT, BODY_RADIUS - c, BAND_NICKEL);
                loft.Tube(SEAT, BODY_RADIUS - c, SEAT, NOSE_RADIUS, BAND_NICKEL);
                loft.Tube(SEAT, NOSE_RADIUS, BODY_END - c, NOSE_RADIUS, BAND_NICKEL);
                loft.Tube(BODY_END - c, NOSE_RADIUS, BODY_END, NOSE_RADIUS - c * 0.5f, BAND_NICKEL);
                // 先の面：金属の縁の内側に、少し引っ込んだ黒い樹脂。穴は樹脂の面のすぐ手前に、金属の縁と暗い色の円を貼る
                loft.Tube(BODY_END, NOSE_RADIUS - c * 0.5f, BODY_END, FACE_RADIUS, BAND_NICKEL);
                loft.Tube(BODY_END, FACE_RADIUS, FACE, FACE_RADIUS, BAND_NICKEL);
                loft.Tube(FACE, FACE_RADIUS, FACE, 0f, BAND_PLASTIC);
                float holeRadius = pinRadius + 0.0004f;
                for (int i = 0; i < pinCount; i++)
                {
                    // 向かい合わせに挿すので、左右はオスと逆になる
                    Vector2 offset = XlrPinOffset(fivePin, i);
                    loft.Offset = new Vector2(-offset.x, offset.y);
                    // 穴の縁には、中の金属の受けが見える
                    float rim = holeRadius + 0.00035f;
                    loft.Segment(SmallCircle, FACE + DECAL_LIFT, new Vector2(rim, rim), FACE + DECAL_LIFT, new Vector2(holeRadius, holeRadius), BAND_NICKEL);
                    loft.Segment(SmallCircle, FACE + DECAL_LIFT, new Vector2(holeRadius, holeRadius), FACE + DECAL_LIFT, Vector2.zero, BAND_HOLE);
                }
                loft.Offset = Vector2.zero;
                // ラッチの押しボタン（胴の上）と、オスの窓に掛かるツメ（細い筒の上）
                Section button = Section.CreateRoundedRect(0.0032f, 0.0013f, 0.0005f, 0.0005f, 1);
                loft.Offset = new Vector2(0f, BODY_RADIUS + 0.0002f);
                AppendPrism(loft, button, 0.0345f, 0.0445f, BAND_NICKEL, true, true);
                Section hook = Section.CreateRoundedRect(0.0014f, 0.0008f, 0.0003f, 0.0003f, 1);
                loft.Offset = new Vector2(0f, NOSE_RADIUS - 0.0002f);
                AppendPrism(loft, hook, 0.0535f, 0.0575f, BAND_NICKEL, true, true);
                loft.Offset = Vector2.zero;
            }
        }

        /// <summary>フォーン 6.3mm（TRS）。太い胴の先に、絶縁の輪 2 本とくびれた先端を持つ軸。</summary>
        private static void AppendPhone(Loft loft, float cable)
        {
            const float BOOT_END = 0.015f, BODY_END = 0.045f, RING_END = 0.047f, COLLAR_END = 0.049f;
            const float BOOT_RADIUS = 0.0052f, BODY_RADIUS = 0.0075f, SHAFT = 0.003175f, c = 0.0006f;
            AppendBoot(loft, cable, BOOT_END, BOOT_RADIUS, BAND_RUBBER);
            loft.Tube(BOOT_END, BOOT_RADIUS, BOOT_END, BODY_RADIUS - c, BAND_NICKEL);
            loft.Tube(BOOT_END, BODY_RADIUS - c, BOOT_END + c, BODY_RADIUS, BAND_NICKEL);
            loft.Tube(BOOT_END + c, BODY_RADIUS, BODY_END - c, BODY_RADIUS, BAND_NICKEL);
            loft.Tube(BODY_END - c, BODY_RADIUS, BODY_END, BODY_RADIUS - c, BAND_NICKEL);
            loft.Tube(BODY_END, BODY_RADIUS - c, RING_END, BODY_RADIUS - c, BAND_RING);
            loft.Tube(RING_END, BODY_RADIUS - c, RING_END, 0.0055f, BAND_NICKEL);
            loft.Tube(RING_END, 0.0055f, COLLAR_END, 0.0055f, BAND_NICKEL);
            loft.Tube(COLLAR_END, 0.0055f, COLLAR_END, SHAFT, BAND_NICKEL);
            // 軸：スリーブ → 絶縁 → リング → 絶縁 → チップ
            loft.Tube(0.0490f, SHAFT, 0.0665f, SHAFT, BAND_NICKEL);
            loft.Tube(0.0665f, SHAFT, 0.0675f, SHAFT, BAND_PLASTIC);
            loft.Tube(0.0675f, SHAFT, 0.0715f, SHAFT, BAND_NICKEL);
            loft.Tube(0.0715f, SHAFT, 0.0725f, SHAFT, BAND_PLASTIC);
            loft.Tube(0.0725f, SHAFT, 0.0742f, SHAFT, BAND_NICKEL);
            loft.Tube(0.0742f, SHAFT, 0.0757f, 0.0022f, BAND_NICKEL);
            loft.Tube(0.0757f, 0.0022f, 0.0775f, 0.0030f, BAND_NICKEL);
            loft.Tube(0.0775f, 0.0030f, 0.0795f, 0.0012f, BAND_NICKEL);
            loft.Tube(0.0795f, 0.0012f, 0.0795f, 0f, BAND_NICKEL);
        }

        /// <summary>電源プラグ（平行 2P）。黒い胴と、縦向きの真鍮の刃 2 枚。</summary>
        private static void AppendAcPlug2P(Loft loft, float cable)
        {
            const float BOOT_END = 0.014f, BODY_END = 0.040f, BLADE_END = 0.057f;
            AppendBoot(loft, cable, BOOT_END, 0.0058f, BAND_RUBBER);
            Section body = Section.CreateRoundedRect(0.012f, 0.008f, 0.004f, 0.004f, 3);
            loft.Segment(body, BOOT_END, Vector2.zero, BOOT_END, new Vector2(0.55f, 0.8f), BAND_PLASTIC);
            loft.Segment(body, BOOT_END, new Vector2(0.55f, 0.8f), BOOT_END + 0.010f, Vector2.one, BAND_PLASTIC);
            loft.Segment(body, BOOT_END + 0.010f, Vector2.one, BODY_END - 0.001f, Vector2.one, BAND_PLASTIC);
            loft.Segment(body, BODY_END - 0.001f, Vector2.one, BODY_END, new Vector2(0.94f, 0.92f), BAND_PLASTIC);
            loft.Segment(body, BODY_END, new Vector2(0.94f, 0.92f), BODY_END, Vector2.zero, BAND_PLASTIC);
            AppendBlade(loft, new Vector2(-0.00635f, 0f), 0.00075f, 0.00315f, BODY_END, BLADE_END, BAND_BRASS);
            AppendBlade(loft, new Vector2(0.00635f, 0f), 0.00075f, 0.00315f, BODY_END, BLADE_END, BAND_BRASS);
        }

        /// <summary>電源プラグ（接地 2P）。丸いゴムの胴、刃 2 枚、下に丸い接地ピン。</summary>
        private static void AppendAcPlug2PE(Loft loft, float cable)
        {
            const float BOOT_END = 0.016f, BODY_END = 0.050f, BLADE_END = 0.067f, GROUND_END = 0.0705f;
            const float BODY_RADIUS = 0.017f;
            AppendBoot(loft, cable, BOOT_END, 0.0078f, BAND_RUBBER);
            loft.Tube(BOOT_END, 0.0078f, BOOT_END, 0.0095f, BAND_PLASTIC);
            loft.Tube(BOOT_END, 0.0095f, BOOT_END + 0.012f, BODY_RADIUS, BAND_PLASTIC);
            loft.Tube(BOOT_END + 0.012f, BODY_RADIUS, BODY_END - 0.004f, BODY_RADIUS, BAND_GRIP);
            loft.Tube(BODY_END - 0.004f, BODY_RADIUS, BODY_END - 0.004f, BODY_RADIUS + 0.001f, BAND_PLASTIC);
            loft.Tube(BODY_END - 0.004f, BODY_RADIUS + 0.001f, BODY_END, BODY_RADIUS + 0.001f, BAND_PLASTIC);
            loft.Tube(BODY_END, BODY_RADIUS + 0.001f, BODY_END, 0f, BAND_PLASTIC);
            AppendBlade(loft, new Vector2(-0.00635f, 0.003f), 0.00075f, 0.00315f, BODY_END, BLADE_END, BAND_BRASS);
            AppendBlade(loft, new Vector2(0.00635f, 0.003f), 0.00075f, 0.00315f, BODY_END, BLADE_END, BAND_BRASS);
            AppendRoundPin(loft, new Vector2(0f, -0.0085f), 0.0024f, BODY_END, GROUND_END, BAND_BRASS);
        }

        /// <summary>IEC C13。黒い箱形で、先の一段細い部分（上の角を落とした形）が機材の中へ入る。</summary>
        private static void AppendIecC13(Loft loft, float cable)
        {
            const float BOOT_END = 0.016f, BODY_END = 0.040f, INSERT_END = 0.057f;
            AppendBoot(loft, cable, BOOT_END, 0.0058f, BAND_RUBBER);
            Section body = Section.CreateRoundedRect(0.014f, 0.010f, 0.002f, 0.002f, 2);
            loft.Segment(body, BOOT_END, Vector2.zero, BOOT_END, new Vector2(0.55f, 0.7f), BAND_PLASTIC);
            loft.Segment(body, BOOT_END, new Vector2(0.55f, 0.7f), BOOT_END + 0.010f, Vector2.one, BAND_PLASTIC);
            loft.Segment(body, BOOT_END + 0.010f, Vector2.one, BODY_END, Vector2.one, BAND_PLASTIC);
            loft.Segment(body, BODY_END, Vector2.one, BODY_END, Vector2.zero, BAND_PLASTIC);
            Section insert = Section.CreateRoundedRect(0.012f, 0.008f, 0.0035f, 0.0006f, 1);
            loft.Segment(insert, BODY_END, Vector2.one, INSERT_END, Vector2.one, BAND_PLASTIC);
            loft.Face(insert, INSERT_END, FACE_IEC_C13);
        }

        /// <summary>C 型 30A プラグ。太いゴムの筒に、刃 2 枚と接地ピン。</summary>
        private static void AppendCType30A(Loft loft, float cable)
        {
            const float BOOT_END = 0.030f, BODY_END = 0.090f, BLADE_END = 0.114f, GROUND_END = 0.118f;
            const float BODY_RADIUS = 0.0235f;
            AppendBoot(loft, cable, BOOT_END, 0.0150f, BAND_RUBBER);
            loft.Tube(BOOT_END, 0.0150f, BOOT_END, 0.0175f, BAND_PLASTIC);
            loft.Tube(BOOT_END, 0.0175f, BOOT_END + 0.015f, BODY_RADIUS, BAND_PLASTIC);
            loft.Tube(BOOT_END + 0.015f, BODY_RADIUS, BODY_END - 0.006f, BODY_RADIUS, BAND_GRIP);
            loft.Tube(BODY_END - 0.006f, BODY_RADIUS, BODY_END - 0.006f, BODY_RADIUS + 0.0025f, BAND_PLASTIC);
            loft.Tube(BODY_END - 0.006f, BODY_RADIUS + 0.0025f, BODY_END, BODY_RADIUS + 0.0025f, BAND_PLASTIC);
            loft.Tube(BODY_END, BODY_RADIUS + 0.0025f, BODY_END, 0f, BAND_PLASTIC);
            AppendBlade(loft, new Vector2(-0.011f, 0.004f), 0.0011f, 0.0050f, BODY_END, BLADE_END, BAND_BRASS);
            AppendBlade(loft, new Vector2(0.011f, 0.004f), 0.0011f, 0.0050f, BODY_END, BLADE_END, BAND_BRASS);
            AppendRoundPin(loft, new Vector2(0f, -0.011f), 0.0035f, BODY_END, GROUND_END, BAND_BRASS);
        }

        // XLR の、ピンが並ぶ円の半径
        private const float XLR3_PIN_CIRCLE = 0.0045f;
        private const float XLR5_PIN_CIRCLE = 0.0046f;
        // 面のすぐ手前に貼る、色だけの面（穴や窓）を浮かせる量
        private const float DECAL_LIFT = 0.0001f;

        /// <summary>黒い樹脂の箱形の胴（USB や HDMI の持つ所）。後ろは少しすぼめ、前は平らにふさぐ。</summary>
        private static void AppendBoxBody(Loft loft, Section body, float z0, float z1, Vector2 band)
        {
            loft.Segment(body, z0, Vector2.zero, z0, new Vector2(0.8f, 0.8f), band);
            loft.Segment(body, z0, new Vector2(0.8f, 0.8f), z0 + 0.003f, Vector2.one, band);
            loft.Segment(body, z0 + 0.003f, Vector2.one, z1, Vector2.one, band);
            loft.Segment(body, z1, Vector2.one, z1, Vector2.zero, band);
        }

        /// <summary>HDMI（Type A）。黒い樹脂の胴と、下の角を斜めに落とした金属の殻。</summary>
        private static void AppendHdmi(Loft loft, float cable)
        {
            const float BOOT_END = 0.012f, BODY_END = 0.040f, SHELL_END = 0.051f;
            AppendBoot(loft, cable, BOOT_END, 0.0042f, BAND_RUBBER);
            AppendBoxBody(loft, Section.CreateRoundedRect(0.0105f, 0.0055f, 0.0018f, 0.0018f, 2), BOOT_END, BODY_END, BAND_PLASTIC);
            Section shell = Section.CreateRoundedRect(0.00695f, 0.00225f, 0.0003f, 0.0013f, 1);
            loft.Segment(shell, BODY_END, Vector2.one, SHELL_END, Vector2.one, BAND_NICKEL);
            loft.Face(shell, SHELL_END, FACE_HDMI);
        }

        /// <summary>つまみねじ（D-sub 系）。つまみの円柱と、先へ伸びる軸。x は中心からのずれ（左右に 1 本ずつ）。</summary>
        private static void AppendThumbScrew(Loft loft, float x, float knobRadius, float knobZ0, float knobZ1,
            Vector2 knobBand, float shaftRadius, float shaftZ0, float shaftZ1)
        {
            loft.Offset = new Vector2(x, 0f);
            loft.Tube(knobZ0, 0f, knobZ0, knobRadius, knobBand);
            loft.Tube(knobZ0, knobRadius, knobZ1, knobRadius, knobBand);
            loft.Tube(knobZ1, knobRadius, knobZ1, 0f, knobBand);
            loft.Offset = Vector2.zero;
            AppendRoundPin(loft, new Vector2(x, 0f), shaftRadius, shaftZ0, shaftZ1, BAND_NICKEL);
        }

        /// <summary>
        /// D-sub 系の共通部分。ブーツ → 成形フード → 薄い金属の板（フランジ）。フランジの先の z を返す。
        /// </summary>
        private static void AppendDSubHood(Loft loft, float cable, float bootRadius, float hoodHalfWidth, float hoodHalfHeight,
            float hoodEnd, float flangeHalfWidth, float flangeHalfHeight, float flangeEnd)
        {
            const float BOOT_END = 0.012f;
            AppendBoot(loft, cable, BOOT_END, bootRadius, BAND_RUBBER);
            AppendBoxBody(loft, Section.CreateRoundedRect(hoodHalfWidth, hoodHalfHeight, 0.0025f, 0.0025f, 2), BOOT_END, hoodEnd, BAND_PLASTIC);
            Section flange = Section.CreateRoundedRect(flangeHalfWidth, flangeHalfHeight, 0.0010f, 0.0010f, 2);
            AppendPrism(loft, flange, hoodEnd, flangeEnd, BAND_NICKEL, true, true);
        }

        /// <summary>VGA（D-sub 15 ピン）。成形フードと金属の板、台形の殻、左右のつまみねじ。</summary>
        private static void AppendVga(Loft loft, float cable)
        {
            const float HOOD_END = 0.040f, FLANGE_END = 0.041f, SHELL_END = 0.047f, SCREW_X = 0.0125f;
            AppendDSubHood(loft, cable, 0.0055f, 0.0110f, 0.0075f, HOOD_END, 0.0155f, 0.0062f, FLANGE_END);
            Section shell = Section.CreateTrapezoid(0.0081f, 0.0068f, 0.0039f, 0.0008f, 2);
            AppendPrism(loft, shell, FLANGE_END, SHELL_END, BAND_NICKEL, false, false);
            loft.Face(shell, SHELL_END, FACE_VGA);
            AppendThumbScrew(loft, -SCREW_X, 0.0035f, 0.030f, HOOD_END, BAND_GRIP, 0.0013f, FLANGE_END, 0.046f);
            AppendThumbScrew(loft, SCREW_X, 0.0035f, 0.030f, HOOD_END, BAND_GRIP, 0.0013f, FLANGE_END, 0.046f);
        }

        /// <summary>D-sub 25 ピン（パラレルポート）。VGA と同じ作りで横に長い。</summary>
        private static void AppendDSub25(Loft loft, float cable)
        {
            const float HOOD_END = 0.045f, FLANGE_END = 0.046f, SHELL_END = 0.052f, SCREW_X = 0.0235f;
            AppendDSubHood(loft, cable, 0.0055f, 0.0205f, 0.0080f, HOOD_END, 0.0265f, 0.0062f, FLANGE_END);
            Section shell = Section.CreateTrapezoid(0.0192f, 0.0178f, 0.0039f, 0.0008f, 2);
            AppendPrism(loft, shell, FLANGE_END, SHELL_END, BAND_NICKEL, false, false);
            loft.Face(shell, SHELL_END, FACE_DSUB25);
            AppendThumbScrew(loft, -SCREW_X, 0.0035f, 0.034f, HOOD_END, BAND_KNURL, 0.0013f, FLANGE_END, 0.051f);
            AppendThumbScrew(loft, SCREW_X, 0.0035f, 0.034f, HOOD_END, BAND_KNURL, 0.0013f, FLANGE_END, 0.051f);
        }

        /// <summary>DVI-D。殻は四角で、下の左右の角を斜めに落とす。</summary>
        private static void AppendDvi(Loft loft, float cable)
        {
            const float HOOD_END = 0.042f, FLANGE_END = 0.043f, SHELL_END = 0.0505f, SCREW_X = 0.0160f;
            AppendDSubHood(loft, cable, 0.0058f, 0.0150f, 0.0080f, HOOD_END, 0.0198f, 0.0066f, FLANGE_END);
            Section shell = Section.CreateRoundedRect(0.0130f, 0.0042f, 0.0005f, 0.0020f, 1);
            AppendPrism(loft, shell, FLANGE_END, SHELL_END, BAND_NICKEL, false, false);
            loft.Face(shell, SHELL_END, FACE_DVI);
            AppendThumbScrew(loft, -SCREW_X, 0.0035f, 0.031f, HOOD_END, BAND_GRIP, 0.0013f, FLANGE_END, 0.0495f);
            AppendThumbScrew(loft, SCREW_X, 0.0035f, 0.031f, HOOD_END, BAND_GRIP, 0.0013f, FLANGE_END, 0.0495f);
        }

        /// <summary>セントロニクス 36 ピン（プリンター側）。幅の広い台形の殻で、ねじは無い。</summary>
        private static void AppendCentronics36(Loft loft, float cable)
        {
            const float HOOD_END = 0.045f, FLANGE_END = 0.047f, SHELL_END = 0.056f;
            AppendDSubHood(loft, cable, 0.0055f, 0.0300f, 0.0090f, HOOD_END, 0.0340f, 0.0085f, FLANGE_END);
            Section shell = Section.CreateTrapezoid(0.0262f, 0.0245f, 0.0052f, 0.0008f, 2);
            AppendPrism(loft, shell, FLANGE_END, SHELL_END, BAND_NICKEL, false, false);
            loft.Face(shell, SHELL_END, FACE_CENTRONICS);
        }

        /// <summary>USB Type-C。小さな樹脂の胴と、両端が丸い平たい殻。</summary>
        private static void AppendUsbC(Loft loft, float cable)
        {
            const float BOOT_END = 0.010f, BODY_END = 0.030f, SHELL_END = 0.0367f;
            AppendBoot(loft, cable, BOOT_END, 0.0030f, BAND_RUBBER);
            AppendBoxBody(loft, Section.CreateRoundedRect(0.0062f, 0.0032f, 0.0014f, 0.0014f, 2), BOOT_END, BODY_END, BAND_PLASTIC);
            Section shell = Section.CreateRoundedRect(0.00417f, 0.00128f, 0.00122f, 0.00122f, 3);
            loft.Segment(shell, BODY_END, Vector2.one, SHELL_END, Vector2.one, BAND_NICKEL);
            loft.Face(shell, SHELL_END, FACE_USB_C);
        }

        /// <summary>LAN（RJ45）。ゴムのブーツと、白っぽい樹脂のプラグ。上に爪、先の面の下寄りに金の接点が並ぶ。</summary>
        private static void AppendRj45(Loft loft, float cable)
        {
            // プラグ本体の後ろはフードに覆われるので、見えている白い部分は 10mm（プラグの幅より少し短い）。フードはプラグより一回り大きい
            const float BOOT_END = 0.012f, HOOD_END = 0.027f, PLUG_END = 0.037f;
            const float PLUG_HALF_HEIGHT = 0.0040f;
            AppendBoot(loft, cable, BOOT_END, 0.0040f, BAND_RUBBER);
            AppendBoxBody(loft, Section.CreateRoundedRect(0.0068f, 0.0054f, 0.0013f, 0.0013f, 2), BOOT_END, HOOD_END, BAND_PLASTIC);
            Section plug = Section.CreateRoundedRect(0.00585f, PLUG_HALF_HEIGHT, 0.0004f, 0.0004f, 1);
            loft.Segment(plug, HOOD_END, Vector2.one, PLUG_END, Vector2.one, BAND_WHITE);
            loft.Face(plug, PLUG_END, FACE_RJ45);
            // 爪（上側）。付け根は先端寄りでプラグに埋まり、後ろへ向かって斜めに起き上がる
            Section latch = Section.CreateRoundedRect(0.0021f, 0.00045f, 0.0002f, 0.0002f, 1);
            const float LATCH_BACK = 0.0273f, LATCH_FRONT = 0.0345f, LATCH_RISE = 0.0015f;
            float rootY = PLUG_HALF_HEIGHT + 0.0001f;
            loft.Offset = new Vector2(0f, rootY + LATCH_RISE);
            loft.OffsetDelta = Vector2.zero;
            loft.Segment(latch, LATCH_BACK, Vector2.zero, LATCH_BACK, Vector2.one, BAND_WHITE);
            loft.OffsetDelta = new Vector2(0f, -LATCH_RISE);
            loft.Segment(latch, LATCH_BACK, Vector2.one, LATCH_FRONT, Vector2.one, BAND_WHITE);
            loft.Offset = new Vector2(0f, rootY);
            loft.OffsetDelta = Vector2.zero;
            loft.Segment(latch, LATCH_FRONT, Vector2.one, LATCH_FRONT, Vector2.zero, BAND_WHITE);
            loft.Offset = Vector2.zero;
        }

        /// <summary>ミニプラグ 3.5mm（TRS）。細い樹脂の胴の先に、絶縁の輪 2 本とくびれた先端を持つ軸。</summary>
        private static void AppendMiniPhone(Loft loft, float cable)
        {
            const float BOOT_END = 0.010f, BODY_END = 0.028f;
            const float BOOT_RADIUS = 0.0032f, BODY_RADIUS = 0.0043f, c = 0.0004f;
            AppendBoot(loft, cable, BOOT_END, BOOT_RADIUS, BAND_RUBBER);
            loft.Tube(BOOT_END, BOOT_RADIUS, BOOT_END, BODY_RADIUS - c, BAND_PLASTIC);
            loft.Tube(BOOT_END, BODY_RADIUS - c, BOOT_END + c, BODY_RADIUS, BAND_PLASTIC);
            loft.Tube(BOOT_END + c, BODY_RADIUS, BODY_END - c, BODY_RADIUS, BAND_GRIP);
            loft.Tube(BODY_END - c, BODY_RADIUS, BODY_END, BODY_RADIUS - c, BAND_PLASTIC);
            AppendMiniPhoneShaft(loft, 0f);
        }

        /// <summary>ミニプラグの、胴の先の段・つば・軸。dz は、まっすぐなプラグの位置からずらす量（L字の頭で使う）</summary>
        private static void AppendMiniPhoneShaft(Loft loft, float dz)
        {
            const float BODY_END = 0.028f, COLLAR_END = 0.030f;
            const float BODY_RADIUS = 0.0043f, COLLAR = 0.0030f, SHAFT = 0.00175f, c = 0.0004f;
            loft.Tube(BODY_END + dz, BODY_RADIUS - c, BODY_END + dz, COLLAR, BAND_PLASTIC);
            loft.Tube(BODY_END + dz, COLLAR, COLLAR_END + dz, COLLAR, BAND_NICKEL);
            loft.Tube(COLLAR_END + dz, COLLAR, COLLAR_END + dz, SHAFT, BAND_NICKEL);
            // 軸：スリーブ → 絶縁 → リング → 絶縁 → チップ
            loft.Tube(0.0300f + dz, SHAFT, 0.0372f + dz, SHAFT, BAND_NICKEL);
            loft.Tube(0.0372f + dz, SHAFT, 0.0380f + dz, SHAFT, BAND_PLASTIC);
            loft.Tube(0.0380f + dz, SHAFT, 0.0405f + dz, SHAFT, BAND_NICKEL);
            loft.Tube(0.0405f + dz, SHAFT, 0.0413f + dz, SHAFT, BAND_PLASTIC);
            loft.Tube(0.0413f + dz, SHAFT, 0.0422f + dz, SHAFT, BAND_NICKEL);
            loft.Tube(0.0422f + dz, SHAFT, 0.0429f + dz, 0.0012f, BAND_NICKEL);
            loft.Tube(0.0429f + dz, 0.0012f, 0.0438f + dz, 0.0017f, BAND_NICKEL);
            loft.Tube(0.0438f + dz, 0.0017f, 0.0450f + dz, 0.0007f, BAND_NICKEL);
            loft.Tube(0.0450f + dz, 0.0007f, 0.0450f + dz, 0f, BAND_NICKEL);
        }

        /// <summary>ミニプラグ（L字）の頭。後ろを面取りしてふさいだ胴の先に、つばと軸が付く</summary>
        private static void AppendMiniPhoneLHead(Loft loft)
        {
            const float BODY_END = 0.011f, BODY_RADIUS = 0.0043f, c = 0.0004f;
            AppendLBack(loft, BODY_RADIUS);
            loft.Tube(L_BACK_CHAMFER, BODY_RADIUS, BODY_END - c, BODY_RADIUS, BAND_GRIP);
            loft.Tube(BODY_END - c, BODY_RADIUS, BODY_END, BODY_RADIUS - c, BAND_PLASTIC);
            // 胴の先が 0.011、つばの先が 0.013（まっすぐなプラグより 0.017 手前）
            AppendMiniPhoneShaft(loft, BODY_END - 0.028f);
        }

        /// <summary>ミニプラグ（L字）の腕。ブッシュから、胴と同じ色の太さへ広がる</summary>
        private static void AppendMiniPhoneLArm(Loft loft, float cable)
        {
            const float BOOT_END = 0.010f, BOOT_RADIUS = 0.0032f, ARM_RADIUS = 0.0040f, c = 0.0004f;
            AppendBoot(loft, cable, BOOT_END, BOOT_RADIUS, BAND_RUBBER);
            loft.Tube(BOOT_END, BOOT_RADIUS, BOOT_END, ARM_RADIUS - c, BAND_PLASTIC);
            loft.Tube(BOOT_END, ARM_RADIUS - c, BOOT_END + c, ARM_RADIUS, BAND_PLASTIC);
            // 先は頭の中に入るので、ふさがない
            loft.Tube(BOOT_END + c, ARM_RADIUS, L_ARM, ARM_RADIUS, BAND_GRIP);
        }

        // 頭の後ろの面取りの長さ
        private const float L_BACK_CHAMFER = 0.0015f;

        /// <summary>L字の頭の後ろ。半径 radius の胴へつながる面取りをして、ふさぐ</summary>
        private static void AppendLBack(Loft loft, float radius)
        {
            loft.Tube(0f, 0f, 0f, radius * 0.85f, BAND_PLASTIC);
            loft.Tube(0f, radius * 0.85f, L_BACK_CHAMFER, radius, BAND_PLASTIC);
        }

        /// <summary>スピコン（スピーカー用）。太い樹脂の筒で、先は二重の筒。上にロックのつまみが付く。</summary>
        private static void AppendSpeakon(Loft loft, float cable)
        {
            const float BOOT_END = 0.022f, BODY_END = 0.052f, FRONT_END = 0.071f, BOTTOM = 0.058f;
            const float BOOT_RADIUS = 0.0090f, BODY_RADIUS = 0.0125f, FRONT_OUTER = 0.0108f, FRONT_INNER = 0.0092f;
            const float CORE_RADIUS = 0.0062f, CORE_HOLE = 0.0030f, c = 0.0008f;
            AppendBoot(loft, cable, BOOT_END, BOOT_RADIUS, BAND_GRIP);
            loft.Tube(BOOT_END, BOOT_RADIUS, BOOT_END, BODY_RADIUS - c, BAND_PLASTIC);
            loft.Tube(BOOT_END, BODY_RADIUS - c, BOOT_END + c, BODY_RADIUS, BAND_PLASTIC);
            loft.Tube(BOOT_END + c, BODY_RADIUS, BODY_END - c, BODY_RADIUS, BAND_PLASTIC);
            loft.Tube(BODY_END - c, BODY_RADIUS, BODY_END, BODY_RADIUS - c, BAND_PLASTIC);
            loft.Tube(BODY_END, BODY_RADIUS - c, BODY_END, FRONT_OUTER, BAND_PLASTIC);
            // 外の筒（外側 → 縁 → 内側 → 底）
            loft.Tube(BODY_END, FRONT_OUTER, FRONT_END, FRONT_OUTER, BAND_PLASTIC);
            loft.Tube(FRONT_END, FRONT_OUTER, FRONT_END, FRONT_INNER, BAND_PLASTIC);
            loft.Tube(FRONT_END, FRONT_INNER, BOTTOM, FRONT_INNER, BAND_HOLE);
            loft.Tube(BOTTOM, FRONT_INNER, BOTTOM, CORE_RADIUS, BAND_HOLE);
            // 中の筒（外側 → 縁 → 穴）
            loft.Tube(BOTTOM, CORE_RADIUS, FRONT_END, CORE_RADIUS, BAND_PLASTIC);
            loft.Tube(FRONT_END, CORE_RADIUS, FRONT_END, CORE_HOLE, BAND_PLASTIC);
            loft.Tube(FRONT_END, CORE_HOLE, FRONT_END - 0.006f, CORE_HOLE, BAND_HOLE);
            loft.Tube(FRONT_END - 0.006f, CORE_HOLE, FRONT_END - 0.006f, 0f, BAND_HOLE);
            // ロックのつまみ（上側）
            Section latch = Section.CreateRoundedRect(0.0035f, 0.0012f, 0.0005f, 0.0005f, 1);
            loft.Offset = new Vector2(0f, BODY_RADIUS + 0.0006f);
            AppendPrism(loft, latch, 0.036f, 0.049f, BAND_NICKEL, true, true);
            loft.Offset = Vector2.zero;
        }

        /// <summary>
        /// BNC。回る輪は、後ろ半分がローレット、前半分がなめらかで、左右にバヨネットの溝がある。中に筒と中心のピン。
        /// 輪は機材から突き出た受け口にかぶさるので、輪の先が機材の面の少し手前で止まる。
        /// </summary>
        private static void AppendBnc(Loft loft, float cable)
        {
            const float BOOT_END = 0.010f, SLEEVE_END = 0.017f, KNURL_END = 0.0235f, RING_END = 0.030f, RING_BOTTOM = 0.021f;
            const float BOOT_RADIUS = 0.0037f, SLEEVE_RADIUS = 0.0042f, RING_RADIUS = 0.0072f, RING_INNER = 0.0063f;
            const float FRONT_RADIUS = 0.0069f;
            const float BARREL_OUTER = 0.0041f, BARREL_INNER = 0.0033f, BARREL_END = 0.0295f, BARREL_BOTTOM = 0.023f;
            const float c = 0.0005f;
            AppendBoot(loft, cable, BOOT_END, BOOT_RADIUS, BAND_RUBBER);
            loft.Tube(BOOT_END, BOOT_RADIUS, BOOT_END, SLEEVE_RADIUS, BAND_NICKEL);
            loft.Tube(BOOT_END, SLEEVE_RADIUS, SLEEVE_END, SLEEVE_RADIUS, BAND_NICKEL);
            loft.Tube(SLEEVE_END, SLEEVE_RADIUS, SLEEVE_END, RING_RADIUS - c, BAND_NICKEL);
            loft.Tube(SLEEVE_END, RING_RADIUS - c, SLEEVE_END + c, RING_RADIUS, BAND_NICKEL);
            loft.Tube(SLEEVE_END + c, RING_RADIUS, KNURL_END, RING_RADIUS, BAND_KNURL);
            loft.Tube(KNURL_END, RING_RADIUS, KNURL_END + 0.0004f, FRONT_RADIUS, BAND_NICKEL);
            loft.Tube(KNURL_END + 0.0004f, FRONT_RADIUS, RING_END - c, FRONT_RADIUS, BAND_NICKEL);
            loft.Tube(RING_END - c, FRONT_RADIUS, RING_END, FRONT_RADIUS - c * 0.6f, BAND_NICKEL);
            // 輪の内側 → 底
            loft.Tube(RING_END, FRONT_RADIUS - c * 0.6f, RING_END, RING_INNER, BAND_NICKEL);
            loft.Tube(RING_END, RING_INNER, RING_BOTTOM, RING_INNER, BAND_NICKEL);
            loft.Tube(RING_BOTTOM, RING_INNER, RING_BOTTOM, BARREL_OUTER, BAND_NICKEL);
            // 中の筒（外側 → 縁 → 内側 → 白い絶縁の底）
            loft.Tube(RING_BOTTOM, BARREL_OUTER, BARREL_END, BARREL_OUTER, BAND_NICKEL);
            loft.Tube(BARREL_END, BARREL_OUTER, BARREL_END, BARREL_INNER, BAND_NICKEL);
            loft.Tube(BARREL_END, BARREL_INNER, BARREL_BOTTOM, BARREL_INNER, BAND_NICKEL);
            loft.Tube(BARREL_BOTTOM, BARREL_INNER, BARREL_BOTTOM, 0f, BAND_WHITE);
            AppendRoundPin(loft, Vector2.zero, 0.0007f, BARREL_BOTTOM, 0.0288f, BAND_GOLD);
            // バヨネットの溝（左右）。輪の面のすぐ外に、暗い色の面を貼る
            float slotRadius = FRONT_RADIUS + DECAL_LIFT;
            var slotScale = new Vector2(slotRadius, slotRadius);
            for (int i = 0; i < 2; i++)
            {
                float center = 90f + 180f * i;
                // 先端から奥へ入り、横へ折れる形
                loft.Segment(Section.CreateArc(center, 7f, 2), 0.0268f, slotScale, RING_END - c, slotScale, BAND_HOLE);
                loft.Segment(Section.CreateArc(center + 9f, 16f, 3), 0.0254f, slotScale, 0.0270f, slotScale, BAND_HOLE);
            }
        }

        /// <summary>IEC C14（機材から出る側、延長の先）。黒い箱形で、先の囲いの中に平たいピンが 3 本。</summary>
        private static void AppendIecC14(Loft loft, float cable)
        {
            const float BOOT_END = 0.016f, BODY_END = 0.040f, SHROUD_END = 0.057f, BOTTOM = 0.043f;
            AppendBoot(loft, cable, BOOT_END, 0.0058f, BAND_RUBBER);
            Section body = Section.CreateRoundedRect(0.014f, 0.010f, 0.002f, 0.002f, 2);
            loft.Segment(body, BOOT_END, Vector2.zero, BOOT_END, new Vector2(0.55f, 0.7f), BAND_PLASTIC);
            loft.Segment(body, BOOT_END, new Vector2(0.55f, 0.7f), BOOT_END + 0.010f, Vector2.one, BAND_PLASTIC);
            loft.Segment(body, BOOT_END + 0.010f, Vector2.one, BODY_END, Vector2.one, BAND_PLASTIC);
            loft.Segment(body, BODY_END, Vector2.one, BODY_END, Vector2.zero, BAND_PLASTIC);
            // 囲い（外側 → 縁 → 内側 → 底）
            Section shroud = Section.CreateRoundedRect(0.012f, 0.008f, 0.0035f, 0.0006f, 1);
            var inner = new Vector2(0.86f, 0.80f);
            loft.Segment(shroud, BODY_END, Vector2.one, SHROUD_END, Vector2.one, BAND_PLASTIC);
            loft.Segment(shroud, SHROUD_END, Vector2.one, SHROUD_END, inner, BAND_PLASTIC);
            loft.Segment(shroud, SHROUD_END, inner, BOTTOM, inner, BAND_HOLE);
            loft.Segment(shroud, BOTTOM, inner, BOTTOM, Vector2.zero, BAND_HOLE);
            AppendBlade(loft, new Vector2(-0.006f, -0.0016f), 0.0010f, 0.0020f, BOTTOM, 0.0555f, BAND_NICKEL);
            AppendBlade(loft, new Vector2(0.006f, -0.0016f), 0.0010f, 0.0020f, BOTTOM, 0.0555f, BAND_NICKEL);
            // 接地のピン（上）は、ほかの 2 本より少し長い
            AppendBlade(loft, new Vector2(0f, 0.0028f), 0.0010f, 0.0020f, BOTTOM, 0.0565f, BAND_NICKEL);
        }

        /// <summary>DC プラグ（外径 5.5mm）。樹脂の胴の先に、穴の開いた金属の筒。</summary>
        private static void AppendDcPlug(Loft loft, float cable)
        {
            const float BOOT_END = 0.010f, BODY_END = 0.026f;
            const float BOOT_RADIUS = 0.0032f, BODY_RADIUS = 0.0046f, BARREL = 0.00275f, c = 0.0004f;
            AppendBoot(loft, cable, BOOT_END, BOOT_RADIUS, BAND_RUBBER);
            loft.Tube(BOOT_END, BOOT_RADIUS, BOOT_END, BODY_RADIUS - c, BAND_PLASTIC);
            loft.Tube(BOOT_END, BODY_RADIUS - c, BOOT_END + c, BODY_RADIUS, BAND_PLASTIC);
            loft.Tube(BOOT_END + c, BODY_RADIUS, BODY_END - c, BODY_RADIUS, BAND_GRIP);
            loft.Tube(BODY_END - c, BODY_RADIUS, BODY_END, BODY_RADIUS - c, BAND_PLASTIC);
            loft.Tube(BODY_END, BODY_RADIUS - c, BODY_END, BARREL, BAND_PLASTIC);
            AppendDcBarrel(loft, 0f);
        }

        /// <summary>DC プラグの、胴の先の金属の筒。dz は、まっすぐなプラグの位置からずらす量（L字の頭で使う）</summary>
        private static void AppendDcBarrel(Loft loft, float dz)
        {
            const float BODY_END = 0.026f, BARREL_END = 0.0355f, HOLE_BOTTOM = 0.029f;
            const float BARREL = 0.00275f, HOLE = 0.00105f, c = 0.0004f;
            loft.Tube(BODY_END + dz, BARREL, BARREL_END - c + dz, BARREL, BAND_NICKEL);
            loft.Tube(BARREL_END - c + dz, BARREL, BARREL_END + dz, BARREL - c * 0.5f, BAND_NICKEL);
            loft.Tube(BARREL_END + dz, BARREL - c * 0.5f, BARREL_END + dz, HOLE, BAND_NICKEL);
            loft.Tube(BARREL_END + dz, HOLE, HOLE_BOTTOM + dz, HOLE, BAND_HOLE);
            loft.Tube(HOLE_BOTTOM + dz, HOLE, HOLE_BOTTOM + dz, 0f, BAND_HOLE);
        }

        /// <summary>DC プラグ（L字）の頭。後ろを面取りしてふさいだ胴の先に、金属の筒が付く</summary>
        private static void AppendDcPlugLHead(Loft loft)
        {
            const float BODY_END = 0.013f, BODY_RADIUS = 0.0045f, BARREL = 0.00275f, c = 0.0004f;
            AppendLBack(loft, BODY_RADIUS);
            loft.Tube(L_BACK_CHAMFER, BODY_RADIUS, BODY_END - c, BODY_RADIUS, BAND_GRIP);
            loft.Tube(BODY_END - c, BODY_RADIUS, BODY_END, BODY_RADIUS - c, BAND_PLASTIC);
            loft.Tube(BODY_END, BODY_RADIUS - c, BODY_END, BARREL, BAND_PLASTIC);
            // 胴の先が 0.013（まっすぐなプラグより 0.013 手前）
            AppendDcBarrel(loft, BODY_END - 0.026f);
        }

        /// <summary>DC プラグ（L字）の腕。まっすぐなプラグと同じブッシュから、胴へ広がる</summary>
        private static void AppendDcPlugLArm(Loft loft, float cable)
        {
            const float BOOT_END = 0.010f, BOOT_RADIUS = 0.0032f, ARM_RADIUS = 0.0042f, c = 0.0004f;
            AppendBoot(loft, cable, BOOT_END, BOOT_RADIUS, BAND_RUBBER);
            loft.Tube(BOOT_END, BOOT_RADIUS, BOOT_END, ARM_RADIUS - c, BAND_PLASTIC);
            loft.Tube(BOOT_END, ARM_RADIUS - c, BOOT_END + c, ARM_RADIUS, BAND_PLASTIC);
            // 先は頭の中に入るので、ふさがない
            loft.Tube(BOOT_END + c, ARM_RADIUS, L_ARM, ARM_RADIUS, BAND_GRIP);
        }

        /// <summary>
        /// AC アダプターの本体（頭）。樹脂の四角い箱の前の面に、平行 2P の刃が 2 枚。
        /// 箱は、刃の位置からコードの出る側（頭の上）へずれている
        /// </summary>
        private static void AppendAcAdapterHead(Loft loft)
        {
            const float BLADE_END = AC_ADAPTER_DEPTH + 0.017f, c = 0.0012f;
            Section body = Section.CreateRoundedRect(AC_ADAPTER_HALF_WIDTH, AC_ADAPTER_HALF_HEIGHT, 0.004f, 0.004f, 3);
            var inset = new Vector2(0.94f, 0.955f);
            loft.Offset = new Vector2(0f, AC_ADAPTER_DROP);
            loft.Segment(body, 0f, Vector2.zero, 0f, inset, BAND_PLASTIC);
            loft.Segment(body, 0f, inset, c, Vector2.one, BAND_PLASTIC);
            loft.Segment(body, c, Vector2.one, AC_ADAPTER_DEPTH - c, Vector2.one, BAND_PLASTIC);
            loft.Segment(body, AC_ADAPTER_DEPTH - c, Vector2.one, AC_ADAPTER_DEPTH, inset, BAND_PLASTIC);
            loft.Segment(body, AC_ADAPTER_DEPTH, inset, AC_ADAPTER_DEPTH, Vector2.zero, BAND_PLASTIC);
            loft.Offset = Vector2.zero;
            AppendBlade(loft, new Vector2(-0.00635f, 0f), 0.00075f, 0.00315f, AC_ADAPTER_DEPTH, BLADE_END, BAND_BRASS);
            AppendBlade(loft, new Vector2(0.00635f, 0f), 0.00075f, 0.00315f, AC_ADAPTER_DEPTH, BLADE_END, BAND_BRASS);
        }

        /// <summary>AC アダプターの腕。箱の下の面から出るブッシュ（箱へ向かって太くなる）</summary>
        private static void AppendAcAdapterArm(Loft loft, float cable)
        {
            const float BUSH_RADIUS = 0.0038f;
            AppendBoot(loft, cable, AC_ADAPTER_BUSH, BUSH_RADIUS, BAND_RUBBER);
            // 先は箱の中に入るので、ふさがない
            loft.Tube(AC_ADAPTER_BUSH, BUSH_RADIUS, AC_ADAPTER_BUSH + 0.002f, BUSH_RADIUS, BAND_RUBBER);
        }

        // ---------------------------------------------------------------
        // 断面と積み重ね
        // ---------------------------------------------------------------

        /// <summary>
        /// 断面の形。点は正面（先端側）から見て反時計回りで、最初と最後が同じ位置（閉じている）。
        /// x は端子の右、y は端子の上。
        /// </summary>
        private class Section
        {
            public Vector2[] points;
            public Vector2[] normals;
            public float[] u;

            /// <summary>半径 1 の円（倍率で半径を決める）</summary>
            public static Section CreateCircle(int segments)
            {
                var section = new Section
                {
                    points = new Vector2[segments + 1],
                    normals = new Vector2[segments + 1],
                    u = new float[segments + 1],
                };
                for (int k = 0; k <= segments; k++)
                {
                    float angle = 2f * Mathf.PI * k / segments;
                    var p = new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle));
                    section.points[k] = p;
                    section.normals[k] = p;
                    section.u[k] = (float)k / segments;
                }
                return section;
            }

            /// <summary>
            /// 半径 1 の円の一部（閉じていない）。centerDegrees は真上を 0 として反時計回り、halfDegrees は片側の広がり。
            /// 筒の面に貼る、色だけの面（窓や溝）に使う。
            /// </summary>
            public static Section CreateArc(float centerDegrees, float halfDegrees, int segments)
            {
                var section = new Section
                {
                    points = new Vector2[segments + 1],
                    normals = new Vector2[segments + 1],
                    u = new float[segments + 1],
                };
                for (int k = 0; k <= segments; k++)
                {
                    float angle = (centerDegrees - halfDegrees + 2f * halfDegrees * k / segments) * Mathf.Deg2Rad;
                    var p = new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle));
                    section.points[k] = p;
                    section.normals[k] = p;
                    section.u[k] = (float)k / segments;
                }
                return section;
            }

            /// <summary>
            /// 角を丸めた四角（実寸）。上の 2 つの角と下の 2 つの角で丸みを変えられる。
            /// cornerSegments が 1 なら、丸みではなく斜めに落とした角になる。
            /// </summary>
            public static Section CreateRoundedRect(float halfWidth, float halfHeight, float topRadius, float bottomRadius, int cornerSegments)
            {
                float limit = Mathf.Min(halfWidth, halfHeight) * 0.98f;
                topRadius = Mathf.Clamp(topRadius, 1e-5f, limit);
                bottomRadius = Mathf.Clamp(bottomRadius, 1e-5f, limit);
                cornerSegments = Mathf.Max(cornerSegments, 1);

                var points = new List<Vector2>();
                var normals = new List<Vector2>();
                points.Add(new Vector2(0f, halfHeight));
                normals.Add(Vector2.up);
                // 上の左 → 下の左 → 下の右 → 上の右（反時計回り）
                AddCorner(points, normals, new Vector2(-halfWidth + topRadius, halfHeight - topRadius), topRadius, 90f, cornerSegments);
                AddCorner(points, normals, new Vector2(-halfWidth + bottomRadius, -halfHeight + bottomRadius), bottomRadius, 180f, cornerSegments);
                AddCorner(points, normals, new Vector2(halfWidth - bottomRadius, -halfHeight + bottomRadius), bottomRadius, 270f, cornerSegments);
                AddCorner(points, normals, new Vector2(halfWidth - topRadius, halfHeight - topRadius), topRadius, 0f, cornerSegments);
                points.Add(new Vector2(0f, halfHeight));
                normals.Add(Vector2.up);

                var section = new Section { points = points.ToArray(), normals = normals.ToArray(), u = new float[points.Count] };
                float total = 0f;
                for (int k = 1; k < points.Count; k++) total += Vector2.Distance(points[k - 1], points[k]);
                float walked = 0f;
                for (int k = 1; k < points.Count; k++)
                {
                    walked += Vector2.Distance(points[k - 1], points[k]);
                    section.u[k] = walked / total;
                }
                return section;
            }

            /// <summary>
            /// 台形（実寸）。上が広く、4 つの角を丸める。点は上の中央から始まり、上の中央で閉じる。
            /// 角の丸みの弧は、その角で隣り合う 2 辺の外向きの法線の間を回す。
            /// </summary>
            public static Section CreateTrapezoid(float halfTop, float halfBottom, float halfHeight, float radius, int cornerSegments)
            {
                cornerSegments = Mathf.Max(cornerSegments, 1);
                float limit = Mathf.Min(halfBottom, halfHeight) * 0.98f;
                radius = Mathf.Clamp(radius, 1e-5f, limit);

                // 辺の外向きの法線（左右の辺は下へ向かって内へ傾く）
                float lean = halfTop - halfBottom;
                Vector2 left = new Vector2(-2f * halfHeight, -lean).normalized;
                Vector2 right = new Vector2(2f * halfHeight, -lean).normalized;

                var points = new List<Vector2>();
                var normals = new List<Vector2>();
                points.Add(new Vector2(0f, halfHeight));
                normals.Add(Vector2.up);
                // 上の左 → 下の左 → 下の右 → 上の右（反時計回り）
                AddTrapezoidCorner(points, normals, new Vector2(-halfTop, halfHeight), Vector2.up, left, radius, cornerSegments);
                AddTrapezoidCorner(points, normals, new Vector2(-halfBottom, -halfHeight), left, Vector2.down, radius, cornerSegments);
                AddTrapezoidCorner(points, normals, new Vector2(halfBottom, -halfHeight), Vector2.down, right, radius, cornerSegments);
                AddTrapezoidCorner(points, normals, new Vector2(halfTop, halfHeight), right, Vector2.up, radius, cornerSegments);
                points.Add(new Vector2(0f, halfHeight));
                normals.Add(Vector2.up);

                var section = new Section { points = points.ToArray(), normals = normals.ToArray(), u = new float[points.Count] };
                float total = 0f;
                for (int k = 1; k < points.Count; k++) total += Vector2.Distance(points[k - 1], points[k]);
                float walked = 0f;
                for (int k = 1; k < points.Count; k++)
                {
                    walked += Vector2.Distance(points[k - 1], points[k]);
                    section.u[k] = walked / total;
                }
                return section;
            }

            /// <summary>頂点 corner を、法線 from の辺から法線 to の辺へ丸める（反時計回り）</summary>
            private static void AddTrapezoidCorner(List<Vector2> points, List<Vector2> normals, Vector2 corner,
                Vector2 from, Vector2 to, float radius, int segments)
            {
                // 両方の辺から radius だけ内側にある点が弧の中心
                Vector2 center = corner - radius * (from + to) / (1f + Vector2.Dot(from, to));
                float start = Mathf.Atan2(from.y, from.x);
                float delta = Mathf.Atan2(to.y, to.x) - start;
                while (delta < 0f) delta += 2f * Mathf.PI;
                while (delta > 2f * Mathf.PI) delta -= 2f * Mathf.PI;
                for (int i = 0; i <= segments; i++)
                {
                    float angle = start + delta * i / segments;
                    var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    points.Add(center + direction * radius);
                    normals.Add(direction);
                }
            }

            private static void AddCorner(List<Vector2> points, List<Vector2> normals, Vector2 center, float radius, float startDegrees, int segments)
            {
                for (int i = 0; i <= segments; i++)
                {
                    float angle = (startDegrees + 90f * i / segments) * Mathf.Deg2Rad;
                    var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    points.Add(center + direction * radius);
                    normals.Add(direction);
                }
            }
        }

        /// <summary>断面を軸に沿って積み重ねて面を作る</summary>
        private class Loft
        {
            public readonly float Scale;
            /// <summary>断面の中心を軸からずらす量（倍率 1 の寸法。刃やピン用）</summary>
            public Vector2 Offset;
            /// <summary>帯の終わり側だけ、さらにずらす量（斜めに起き上がる爪など。使ったら 0 に戻す）</summary>
            public Vector2 OffsetDelta;

            private readonly List<Vector3> vertices;
            private readonly List<Vector3> normals;
            private readonly List<Vector4> tangents;
            private readonly List<Vector2> uvs;
            private readonly List<int> triangles;
            private readonly Vector3 origin;
            private readonly Vector3 axis;
            private readonly Vector3 up;
            private readonly Vector3 right;

            public Loft(List<Vector3> vertices, List<Vector3> normals, List<Vector4> tangents, List<Vector2> uvs,
                List<int> triangles, Vector3 origin, Vector3 axis, float roll, float scale)
            {
                this.vertices = vertices;
                this.normals = normals;
                this.tangents = tangents;
                this.uvs = uvs;
                this.triangles = triangles;
                this.origin = origin;
                this.axis = axis;
                Scale = scale;
                up = Quaternion.AngleAxis(roll, axis) * RollBaseUp(axis);
                right = Vector3.Cross(up, axis);
            }

            /// <summary>上を直接指定する版（L字の頭と腕で使う）。up は軸に直交するよう直す</summary>
            public Loft(List<Vector3> vertices, List<Vector3> normals, List<Vector4> tangents, List<Vector2> uvs,
                List<int> triangles, Vector3 origin, Vector3 axis, Vector3 upVector, float scale)
            {
                this.vertices = vertices;
                this.normals = normals;
                this.tangents = tangents;
                this.uvs = uvs;
                this.triangles = triangles;
                this.origin = origin;
                this.axis = axis;
                Scale = scale;
                Vector3 projected = upVector - axis * Vector3.Dot(upVector, axis);
                up = projected.sqrMagnitude > 1e-12f ? projected.normalized : RollBaseUp(axis);
                right = Vector3.Cross(up, axis);
            }

            /// <summary>円の断面の帯</summary>
            public void Tube(float z0, float r0, float z1, float r1, Vector2 band)
            {
                Segment(Circle, z0, new Vector2(r0, r0), z1, new Vector2(r1, r1), band);
            }

            /// <summary>
            /// 断面を (z0, 倍率 s0) から (z1, 倍率 s1) へつないだ帯を追加する。進む向きの左側（先端へ進む筒なら外側）が表。
            /// 帯ごとに頂点を分けるので、帯のつなぎ目は硬いエッジになる。倍率 0 は 1 点に閉じる（面をふさぐ）。
            /// </summary>
            public void Segment(Section section, float z0, Vector2 s0, float z1, Vector2 s1, Vector2 band)
            {
                float dz = z1 - z0;
                // 楕円や伸ばした断面の法線は、倍率の逆数を掛けて直す
                Vector2 normalScale = (s0 + s1) * 0.5f;
                normalScale.x = Mathf.Max(normalScale.x, 1e-6f);
                normalScale.y = Mathf.Max(normalScale.y, 1e-6f);
                // v が進む向きに増えるなら従法線は進む向き、減るなら逆
                float handedness = band.y >= band.x ? 1f : -1f;

                int count = section.points.Length;
                int baseIndex = vertices.Count;
                for (int ring = 0; ring < 2; ring++)
                {
                    float z = ring == 0 ? z0 : z1;
                    Vector2 s = ring == 0 ? s0 : s1;
                    float v = ring == 0 ? band.x : band.y;
                    for (int k = 0; k < count; k++)
                    {
                        Vector2 point = section.points[k];
                        Vector2 normal2 = new Vector2(section.normals[k].x / normalScale.x, section.normals[k].y / normalScale.y).normalized;
                        // 断面上で外へ動く量（広がる帯なら正）
                        Vector2 move = Vector2.Scale(point, s1 - s0);
                        float outward = Vector2.Dot(move, normal2);
                        Vector3 normal3 = (right * normal2.x + up * normal2.y) * dz - axis * outward;
                        float magnitude = normal3.magnitude;
                        normal3 = magnitude > 1e-9f ? normal3 / magnitude : axis;
                        Vector3 around = right * -normal2.y + up * normal2.x;

                        Vector2 local = Vector2.Scale(point, s) + Offset;
                        if (ring == 1) local += OffsetDelta;
                        vertices.Add(origin + (axis * z + right * local.x + up * local.y) * Scale);
                        normals.Add(normal3);
                        tangents.Add(new Vector4(around.x, around.y, around.z, handedness));
                        uvs.Add(new Vector2(section.u[k], v));
                    }
                }
                bool closedStart = s0.sqrMagnitude < 1e-12f;
                bool closedEnd = s1.sqrMagnitude < 1e-12f;
                for (int k = 0; k < count - 1; k++)
                {
                    int a = baseIndex + k;
                    int b = a + 1;
                    int c = a + count;
                    int d = c + 1;
                    // 1 点に閉じた側は、つぶれた三角形を作らない
                    if (!closedStart)
                    {
                        triangles.Add(a);
                        triangles.Add(b);
                        triangles.Add(c);
                    }
                    if (!closedEnd)
                    {
                        triangles.Add(b);
                        triangles.Add(d);
                        triangles.Add(c);
                    }
                }
            }

            /// <summary>先端の面。断面をふさぎ、テクスチャの絵 (uvRect) を平面で貼る。</summary>
            public void Face(Section section, float z, Rect uvRect)
            {
                Face(section, z, uvRect, Vector2.one);
            }

            public void Face(Section section, float z, Rect uvRect, Vector2 s)
            {
                int count = section.points.Length;
                float extentX = 1e-6f;
                float extentY = 1e-6f;
                for (int k = 0; k < count; k++)
                {
                    extentX = Mathf.Max(extentX, Mathf.Abs(section.points[k].x * s.x));
                    extentY = Mathf.Max(extentY, Mathf.Abs(section.points[k].y * s.y));
                }
                // 正面から見ると端子の右は画面の左になるので、u は左右を逆にして絵が裏返らないようにする
                Vector4 tangent = new Vector4(-right.x, -right.y, -right.z, -1f);
                int baseIndex = vertices.Count;
                for (int k = 0; k <= count; k++)
                {
                    // 最後の 1 点は中心
                    Vector2 point = k < count ? Vector2.Scale(section.points[k], s) : Vector2.zero;
                    Vector2 local = point + Offset;
                    vertices.Add(origin + (axis * z + right * local.x + up * local.y) * Scale);
                    normals.Add(axis);
                    tangents.Add(tangent);
                    uvs.Add(new Vector2(
                        uvRect.center.x - 0.5f * uvRect.width * point.x / extentX,
                        uvRect.center.y + 0.5f * uvRect.height * point.y / extentY));
                }
                int center = baseIndex + count;
                for (int k = 0; k < count - 1; k++)
                {
                    triangles.Add(baseIndex + k);
                    triangles.Add(baseIndex + k + 1);
                    triangles.Add(center);
                }
            }
        }
    }
}
#endif
