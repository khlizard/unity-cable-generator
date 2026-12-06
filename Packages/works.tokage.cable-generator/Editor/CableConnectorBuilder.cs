#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>ケーブルの端に付ける端子の種類（保存されるので、番号は変えない）</summary>
    public enum CableConnectorType
    {
        None = 0,
        [InspectorName("RCA")] Rca = 1,
        [InspectorName("USB Type-A")] UsbA = 2,
        [InspectorName("USB Type-B")] UsbB = 3,
        [InspectorName("XLR オス")] XlrMale = 4,
        [InspectorName("XLR メス")] XlrFemale = 5,
        [InspectorName("フォーン 6.3mm")] Phone = 6,
        [InspectorName("電源プラグ 平行 2P")] AcPlug2P = 7,
        [InspectorName("電源プラグ 接地 2P")] AcPlug2PE = 8,
        [InspectorName("IEC C13（機材の電源入口）")] IecC13 = 9,
        [InspectorName("C 型 30A（分電盤）")] CType30A = 10,
    }

    /// <summary>端子の色の輪の色</summary>
    public enum CableConnectorColor
    {
        [InspectorName("赤")] Red,
        [InspectorName("白")] White,
        [InspectorName("黄")] Yellow,
        [InspectorName("黒")] Black,
    }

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

        // テクスチャの面の絵（先端の面に平面で貼る）
        private static readonly Rect FACE_XLR_FEMALE = new Rect(0.01f, 0.71f, 0.23f, 0.23f);
        private static readonly Rect FACE_IEC_C13 = new Rect(0.26f, 0.71f, 0.23f, 0.23f);
        private static readonly Rect FACE_USB_A = new Rect(0.51f, 0.71f, 0.23f, 0.23f);
        private static readonly Rect FACE_USB_B = new Rect(0.76f, 0.71f, 0.23f, 0.23f);

        // ケーブルを端子の中へ差し込んでおく長さ（つなぎ目が曲がっていても隙間が見えない）
        private const float INSERT_DEPTH = 0.003f;
        // ケーブルの入口の余裕
        private const float ENTRY_MARGIN = 0.0006f;

        private static Section circleSection;

        private static Section Circle
        {
            get
            {
                if (circleSection == null) circleSection = Section.CreateCircle(RADIAL_SEGMENTS);
                return circleSection;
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

        /// <summary>端子の、画面に出す名前（「端子」の欄と同じ）。どちらに挿す側かが名前から分からないものには、それを足す</summary>
        public static string DisplayName(CableConnectorType type)
        {
            if (type == CableConnectorType.None) return "なし";
            string label = type.ToString();
            System.Reflection.FieldInfo field = typeof(CableConnectorType).GetField(label);
            if (field != null)
            {
                object[] found = field.GetCustomAttributes(typeof(UnityEngine.InspectorNameAttribute), false);
                if (found.Length > 0) label = ((UnityEngine.InspectorNameAttribute)found[0]).displayName;
            }
            if (type == CableConnectorType.AcPlug2P || type == CableConnectorType.AcPlug2PE) label += "（コンセントに挿す側）";
            return label;
        }

        /// <summary>色の輪がある端子か（ない端子は、色を変えても見た目が変わらない）</summary>
        public static bool UsesColorRing(CableConnectorType type)
        {
            return type == CableConnectorType.Rca || type == CableConnectorType.XlrMale ||
                   type == CableConnectorType.XlrFemale || type == CableConnectorType.Phone;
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
            return Mathf.Max(GetSeatLength(type, scale, cableRadius) - INSERT_DEPTH * s, 0f);
        }

        /// <summary>
        /// 端子を追加する。origin は端子の根元（ケーブルが入る面の中心）、axis は先端へ向かう向き。
        /// roll は軸まわりの回転（度）。0 のとき、端子の上はワールドの上を向く。
        /// </summary>
        public static void Append(CableConnectorType type, List<Vector3> vertices, List<Vector3> normals, List<Vector4> tangents,
            List<Vector2> uvs, List<int> triangles, Vector3 origin, Vector3 axis, float cableRadius, float scale, float roll = 0f)
        {
            if (type == CableConnectorType.None) return;
            if (axis.sqrMagnitude < 1e-12f) return;
            var loft = new Loft(vertices, normals, tangents, uvs, triangles, origin, axis.normalized, roll,
                GetEffectiveScale(type, scale, cableRadius));
            // 寸法は倍率 1 の値で書くので、実寸のケーブル半径は倍率で割っておく
            float cable = cableRadius / loft.Scale;
            switch (type)
            {
                case CableConnectorType.Rca: AppendRca(loft, cable); break;
                case CableConnectorType.UsbA: AppendUsbA(loft, cable); break;
                case CableConnectorType.UsbB: AppendUsbB(loft, cable); break;
                case CableConnectorType.XlrMale: AppendXlr(loft, cable, true); break;
                case CableConnectorType.XlrFemale: AppendXlr(loft, cable, false); break;
                case CableConnectorType.Phone: AppendPhone(loft, cable); break;
                case CableConnectorType.AcPlug2P: AppendAcPlug2P(loft, cable); break;
                case CableConnectorType.AcPlug2PE: AppendAcPlug2PE(loft, cable); break;
                case CableConnectorType.IecC13: AppendIecC13(loft, cable); break;
                case CableConnectorType.CType30A: AppendCType30A(loft, cable); break;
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
        private static void AppendRca(Loft loft, float cable)
        {
            const float BUSH_END = 0.010f, BODY_END = 0.034f, RING_END = 0.036f, FLANGE_END = 0.038f;
            const float SHELL_END = 0.047f, SHELL_BOTTOM = 0.039f, PIN_END = 0.052f;
            const float BUSH_RADIUS = 0.0042f, BODY_RADIUS = 0.0055f, RING_RADIUS = 0.0052f, FLANGE_RADIUS = 0.0062f;
            const float SHELL_OUTER = 0.0045f, SHELL_INNER = 0.0040f, PIN_RADIUS = 0.0016f, c = 0.0005f;

            AppendBoot(loft, cable, BUSH_END, BUSH_RADIUS, BAND_GROOVE);
            // 胴（ローレット）。両端は面取り
            loft.Tube(BUSH_END, BUSH_RADIUS, BUSH_END, BODY_RADIUS - c, BAND_GOLD);
            loft.Tube(BUSH_END, BODY_RADIUS - c, BUSH_END + c, BODY_RADIUS, BAND_GOLD);
            loft.Tube(BUSH_END + c, BODY_RADIUS, BODY_END - c, BODY_RADIUS, BAND_KNURL);
            loft.Tube(BODY_END - c, BODY_RADIUS, BODY_END, RING_RADIUS, BAND_GOLD);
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

        /// <summary>
        /// XLR（ケーブル側）。オスは筒の中にピン 3 本、メスは穴 3 つの面とラッチのつまみ。
        /// 先の 15mm が機材の中へ入る。
        /// </summary>
        private static void AppendXlr(Loft loft, float cable, bool male)
        {
            const float BOOT_END = 0.020f, RING_END = 0.023f, BODY_END = 0.062f;
            const float BOOT_RADIUS = 0.0068f, BODY_RADIUS = 0.0095f, c = 0.0006f;
            AppendBoot(loft, cable, BOOT_END, BOOT_RADIUS, BAND_RUBBER);
            // 色の輪をはさんで、金属の筒
            loft.Tube(BOOT_END, BOOT_RADIUS, BOOT_END, BODY_RADIUS - 0.0008f, BAND_NICKEL);
            loft.Tube(BOOT_END, BODY_RADIUS - 0.0008f, RING_END, BODY_RADIUS - 0.0008f, BAND_RING);
            loft.Tube(RING_END, BODY_RADIUS - 0.0008f, RING_END, BODY_RADIUS - c, BAND_NICKEL);
            loft.Tube(RING_END, BODY_RADIUS - c, RING_END + c, BODY_RADIUS, BAND_NICKEL);
            loft.Tube(RING_END + c, BODY_RADIUS, BODY_END - c, BODY_RADIUS, BAND_NICKEL);
            if (male)
            {
                const float INNER_RADIUS = 0.0083f, BOTTOM = 0.048f, PIN_END = 0.0605f;
                loft.Tube(BODY_END - c, BODY_RADIUS, BODY_END, BODY_RADIUS - c * 0.5f, BAND_NICKEL);
                loft.Tube(BODY_END, BODY_RADIUS - c * 0.5f, BODY_END, INNER_RADIUS, BAND_NICKEL);
                loft.Tube(BODY_END, INNER_RADIUS, BOTTOM, INNER_RADIUS, BAND_NICKEL);
                loft.Tube(BOTTOM, INNER_RADIUS, BOTTOM, 0f, BAND_PLASTIC);
                AppendRoundPin(loft, new Vector2(-0.0039f, 0.0022f), 0.0012f, BOTTOM, PIN_END, BAND_NICKEL);
                AppendRoundPin(loft, new Vector2(0.0039f, 0.0022f), 0.0012f, BOTTOM, PIN_END, BAND_NICKEL);
                AppendRoundPin(loft, new Vector2(0f, -0.0045f), 0.0012f, BOTTOM, PIN_END, BAND_NICKEL);
            }
            else
            {
                loft.Tube(BODY_END - c, BODY_RADIUS, BODY_END, BODY_RADIUS - c * 0.5f, BAND_NICKEL);
                loft.Face(Circle, BODY_END, FACE_XLR_FEMALE, new Vector2(BODY_RADIUS - c * 0.5f, BODY_RADIUS - c * 0.5f));
                // ラッチのつまみ（上側）
                Section latch = Section.CreateRoundedRect(0.003f, 0.0011f, 0.0004f, 0.0004f, 1);
                loft.Offset = new Vector2(0f, BODY_RADIUS + 0.0004f);
                AppendPrism(loft, latch, 0.032f, 0.043f, BAND_PLASTIC, true, true);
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
