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
        [InspectorName("HDMI")] Hdmi = 11,
        [InspectorName("USB Type-C")] UsbC = 12,
        [InspectorName("LAN (RJ45)")] Rj45 = 13,
        [InspectorName("ミニプラグ 3.5mm")] MiniPhone = 14,
        [InspectorName("スピコン")] Speakon = 15,
        [InspectorName("DMX (XLR 5 ピン) オス")] Xlr5Male = 16,
        [InspectorName("DMX (XLR 5 ピン) メス")] Xlr5Female = 17,
        [InspectorName("BNC")] Bnc = 18,
        [InspectorName("IEC C14（機材から出る側）")] IecC14 = 19,
        [InspectorName("DC プラグ（AC アダプター）")] DcPlug = 20,
        [InspectorName("VGA（D-sub 15 ピン）")] Vga = 21,
        [InspectorName("DVI-D")] Dvi = 22,
        [InspectorName("D-sub 25 ピン（パラレル）")] DSub25 = 23,
        [InspectorName("セントロニクス 36 ピン（プリンター）")] Centronics36 = 24,
        [InspectorName("DC プラグ（L字）")] DcPlugL = 25,
        [InspectorName("ミニプラグ 3.5mm（L字）")] MiniPhoneL = 26,
        [InspectorName("AC アダプター（コンセントに挿す本体）")] AcAdapter = 27,
        // 自分で登録した端子（CableConnectorDefinition）。形は定義のメッシュから取る
        [InspectorName("登録した端子")] Custom = 100,
    }

    /// <summary>端子の色の輪の色</summary>
    public enum CableConnectorColor
    {
        [InspectorName("赤")] Red,
        [InspectorName("白")] White,
        [InspectorName("黄")] Yellow,
        [InspectorName("黒")] Black,
    }

    /// <summary>ケーブルと、端子の胴・ブーツの色（金属の部分と色の輪は変わらない）。番号は保存されるので変えない</summary>
    public enum CableColor
    {
        [InspectorName("黒")] Black = 0,
        [InspectorName("白")] White = 1,
        [InspectorName("グレー")] Gray = 2,
        [InspectorName("赤")] Red = 3,
        [InspectorName("青")] Blue = 4,
        [InspectorName("黄")] Yellow = 5,
        [InspectorName("緑")] Green = 6,
    }
}
#endif
