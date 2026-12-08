#if UNITY_EDITOR
using System;

namespace TokageWorks
{
    /// <summary>
    /// よく使うケーブルの種類と置き方のプリセット。全長・制御点・シードは変えない。
    /// </summary>
    public static class CablePresets
    {
        public class Preset
        {
            public string name;
            public Action<CableSettings> apply;
            // true なら置き方だけを変えるプリセット（太さ・硬さ・端子は変えない）
            public bool isStyle;
            // 置き方のボタンに出す短い名前
            public string shortName;
            // 種類の一覧で、名前のあとに足す一言（端子が付くかどうかなど）。name は保存したケーブルの記録に使うので変えない
            public string menuNote;
            // 置き方のボタンの下に出す、ひとことの説明
            public string summary;

            /// <summary>種類の一覧に出す文字</summary>
            public string MenuLabel => string.IsNullOrEmpty(menuNote) ? name : name + "　— " + menuNote;

            /// <summary>
            /// プリセットを当てる。種類のときは、種類が決める項目（端子とカール）をまず既定に戻してから当てる
            /// （前の種類の端子やカールが残らないように。apply は書いた項目しか変えない）
            /// </summary>
            public void Apply(CableSettings s)
            {
                if (!isStyle) ResetTypeFields(s);
                apply(s);
            }
        }

        /// <summary>
        /// settings が、ある種類を選んだままの値なら、TYPES の番号を返す。無ければ -1。
        /// 種類を当て直しても値が変わらなければ、その種類とみなす（色・回転など、種類が決めない値は比べない）
        /// </summary>
        public static int FindMatchingType(CableSettings settings)
        {
            if (settings == null) return -1;
            string current = UnityEngine.JsonUtility.ToJson(settings);
            for (int i = 0; i < TYPES.Length; i++)
            {
                var copy = UnityEngine.JsonUtility.FromJson<CableSettings>(current);
                TYPES[i].Apply(copy);
                if (UnityEngine.JsonUtility.ToJson(copy) == current) return i;
            }
            return -1;
        }

        /// <summary>種類が決める項目のうち、書かない種類もあるもの（端子とカール）を既定に戻す</summary>
        public static void ResetTypeFields(CableSettings s)
        {
            var defaults = new CableSettings();
            s.startConnector = defaults.startConnector;
            s.endConnector = defaults.endConnector;
            s.coil = defaults.coil;
            s.coilWireDiameter = defaults.coilWireDiameter;
            s.coilPitch = defaults.coilPitch;
            s.coilStraightLength = defaults.coilStraightLength;
            s.coilPointsPerTurn = defaults.coilPointsPerTurn;
            s.coilRadialSegments = defaults.coilRadialSegments;
        }

        private const string NOTE_BARE = "線だけ・端子なし";

        public static readonly Preset[] ALL =
        {
            new Preset
            {
                name = "電源ケーブル（標準）", menuNote = NOTE_BARE,
                apply = s =>
                {
                    s.diameter = 0.008f; s.segmentLength = 0.02f; s.bendStiffness = 0.5f; s.shapeMemory = 0.6f;
                    s.meanderStrength = 0.55f; s.meanderWavelength = 0.9f; s.loopAmount = 0.3f; s.loopRadius = 0.12f; s.curlStrength = 0.25f;
                },
            },
            new Preset
            {
                name = "電源ケーブル（太・硬い）", menuNote = NOTE_BARE,
                apply = s =>
                {
                    s.diameter = 0.011f; s.segmentLength = 0.025f; s.bendStiffness = 0.75f; s.shapeMemory = 0.7f;
                    s.meanderStrength = 0.4f; s.meanderWavelength = 1.4f; s.loopAmount = 0.2f; s.loopRadius = 0.18f; s.curlStrength = 0.3f;
                },
            },
            new Preset
            {
                name = "マイク・音響ケーブル (XLR)", menuNote = NOTE_BARE,
                apply = s =>
                {
                    s.diameter = 0.006f; s.segmentLength = 0.018f; s.bendStiffness = 0.4f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.6f; s.meanderWavelength = 0.8f; s.loopAmount = 0.4f; s.loopRadius = 0.11f; s.curlStrength = 0.4f;
                },
            },
            new Preset
            {
                name = "細いケーブル (USB・RCA)", menuNote = NOTE_BARE,
                apply = s =>
                {
                    s.diameter = 0.004f; s.segmentLength = 0.012f; s.bendStiffness = 0.25f; s.shapeMemory = 0.5f;
                    s.meanderStrength = 0.7f; s.meanderWavelength = 0.45f; s.loopAmount = 0.35f; s.loopRadius = 0.06f; s.curlStrength = 0.35f;
                },
            },
            new Preset
            {
                name = "RCA ケーブル（両端に端子）",
                apply = s =>
                {
                    s.diameter = 0.005f; s.segmentLength = 0.014f; s.bendStiffness = 0.3f; s.shapeMemory = 0.55f;
                    s.meanderStrength = 0.65f; s.meanderWavelength = 0.5f; s.loopAmount = 0.35f; s.loopRadius = 0.07f; s.curlStrength = 0.35f;
                    s.startConnector = CableConnectorType.Rca; s.endConnector = CableConnectorType.Rca;
                },
            },
            new Preset
            {
                name = "USB ケーブル（Type-A → Type-B）",
                apply = s =>
                {
                    s.diameter = 0.004f; s.segmentLength = 0.012f; s.bendStiffness = 0.25f; s.shapeMemory = 0.5f;
                    s.meanderStrength = 0.7f; s.meanderWavelength = 0.45f; s.loopAmount = 0.35f; s.loopRadius = 0.06f; s.curlStrength = 0.35f;
                    s.startConnector = CableConnectorType.UsbA; s.endConnector = CableConnectorType.UsbB;
                },
            },
            new Preset
            {
                name = "XLR ケーブル（メス → オス）",
                apply = s =>
                {
                    s.diameter = 0.006f; s.segmentLength = 0.018f; s.bendStiffness = 0.4f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.6f; s.meanderWavelength = 0.8f; s.loopAmount = 0.4f; s.loopRadius = 0.11f; s.curlStrength = 0.4f;
                    s.startConnector = CableConnectorType.XlrFemale; s.endConnector = CableConnectorType.XlrMale;
                },
            },
            new Preset
            {
                name = "フォーンケーブル（両端 6.3mm）",
                apply = s =>
                {
                    s.diameter = 0.006f; s.segmentLength = 0.018f; s.bendStiffness = 0.4f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.6f; s.meanderWavelength = 0.8f; s.loopAmount = 0.4f; s.loopRadius = 0.11f; s.curlStrength = 0.4f;
                    s.startConnector = CableConnectorType.Phone; s.endConnector = CableConnectorType.Phone;
                },
            },
            new Preset
            {
                name = "機材の電源ケーブル（平行 2P → IEC C13）", menuNote = "両端に端子",
                apply = s =>
                {
                    s.diameter = 0.007f; s.segmentLength = 0.02f; s.bendStiffness = 0.5f; s.shapeMemory = 0.6f;
                    s.meanderStrength = 0.55f; s.meanderWavelength = 0.9f; s.loopAmount = 0.3f; s.loopRadius = 0.12f; s.curlStrength = 0.25f;
                    s.startConnector = CableConnectorType.AcPlug2P; s.endConnector = CableConnectorType.IecC13;
                },
            },
            new Preset
            {
                name = "延長コード・リール（接地 2P プラグ）", menuNote = "片側だけ端子",
                apply = s =>
                {
                    s.diameter = 0.010f; s.segmentLength = 0.025f; s.bendStiffness = 0.7f; s.shapeMemory = 0.7f;
                    s.meanderStrength = 0.4f; s.meanderWavelength = 1.4f; s.loopAmount = 0.2f; s.loopRadius = 0.18f; s.curlStrength = 0.3f;
                    s.startConnector = CableConnectorType.AcPlug2PE; s.endConnector = CableConnectorType.None;
                },
            },
            new Preset
            {
                name = "幹線（C 型 30A、太い）", menuNote = "片側だけ端子",
                apply = s =>
                {
                    s.diameter = 0.018f; s.segmentLength = 0.04f; s.bendStiffness = 0.9f; s.shapeMemory = 0.75f;
                    s.meanderStrength = 0.3f; s.meanderWavelength = 2.2f; s.loopAmount = 0.15f; s.loopRadius = 0.3f; s.curlStrength = 0.2f;
                    s.startConnector = CableConnectorType.CType30A; s.endConnector = CableConnectorType.None;
                },
            },
            new Preset
            {
                name = "太い多芯ケーブル", menuNote = NOTE_BARE,
                apply = s =>
                {
                    s.diameter = 0.016f; s.segmentLength = 0.035f; s.bendStiffness = 0.9f; s.shapeMemory = 0.75f;
                    s.meanderStrength = 0.3f; s.meanderWavelength = 2.2f; s.loopAmount = 0.15f; s.loopRadius = 0.3f; s.curlStrength = 0.2f;
                },
            },
            // ここから下の種類は 1.0.1 で足した。記録した名前で引くので、前の種類の並びと名前は変えない
            new Preset
            {
                name = "HDMI ケーブル（両端に端子）",
                apply = s =>
                {
                    s.diameter = 0.007f; s.segmentLength = 0.02f; s.bendStiffness = 0.55f; s.shapeMemory = 0.6f;
                    s.meanderStrength = 0.5f; s.meanderWavelength = 0.9f; s.loopAmount = 0.3f; s.loopRadius = 0.12f; s.curlStrength = 0.25f;
                    s.startConnector = CableConnectorType.Hdmi; s.endConnector = CableConnectorType.Hdmi;
                },
            },
            new Preset
            {
                name = "USB Type-C ケーブル（両端に端子）",
                apply = s =>
                {
                    s.diameter = 0.004f; s.segmentLength = 0.012f; s.bendStiffness = 0.25f; s.shapeMemory = 0.5f;
                    s.meanderStrength = 0.7f; s.meanderWavelength = 0.45f; s.loopAmount = 0.35f; s.loopRadius = 0.06f; s.curlStrength = 0.35f;
                    s.startConnector = CableConnectorType.UsbC; s.endConnector = CableConnectorType.UsbC;
                },
            },
            new Preset
            {
                name = "LAN ケーブル（両端 RJ45）",
                apply = s =>
                {
                    s.diameter = 0.0055f; s.segmentLength = 0.016f; s.bendStiffness = 0.45f; s.shapeMemory = 0.6f;
                    s.meanderStrength = 0.55f; s.meanderWavelength = 0.7f; s.loopAmount = 0.3f; s.loopRadius = 0.09f; s.curlStrength = 0.3f;
                    s.startConnector = CableConnectorType.Rj45; s.endConnector = CableConnectorType.Rj45;
                },
            },
            new Preset
            {
                name = "ミニプラグ ケーブル（両端 3.5mm）",
                apply = s =>
                {
                    s.diameter = 0.0035f; s.segmentLength = 0.012f; s.bendStiffness = 0.2f; s.shapeMemory = 0.5f;
                    s.meanderStrength = 0.7f; s.meanderWavelength = 0.4f; s.loopAmount = 0.35f; s.loopRadius = 0.05f; s.curlStrength = 0.35f;
                    s.startConnector = CableConnectorType.MiniPhone; s.endConnector = CableConnectorType.MiniPhone;
                },
            },
            new Preset
            {
                name = "スピーカーケーブル（両端 スピコン）",
                apply = s =>
                {
                    s.diameter = 0.009f; s.segmentLength = 0.022f; s.bendStiffness = 0.6f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.5f; s.meanderWavelength = 1.1f; s.loopAmount = 0.3f; s.loopRadius = 0.15f; s.curlStrength = 0.3f;
                    s.startConnector = CableConnectorType.Speakon; s.endConnector = CableConnectorType.Speakon;
                },
            },
            new Preset
            {
                name = "DMX ケーブル（5 ピン メス → オス）",
                apply = s =>
                {
                    s.diameter = 0.006f; s.segmentLength = 0.018f; s.bendStiffness = 0.4f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.6f; s.meanderWavelength = 0.8f; s.loopAmount = 0.4f; s.loopRadius = 0.11f; s.curlStrength = 0.4f;
                    s.startConnector = CableConnectorType.Xlr5Female; s.endConnector = CableConnectorType.Xlr5Male;
                },
            },
            new Preset
            {
                name = "BNC ケーブル（同軸、両端に端子）",
                apply = s =>
                {
                    s.diameter = 0.006f; s.segmentLength = 0.018f; s.bendStiffness = 0.6f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.45f; s.meanderWavelength = 1.0f; s.loopAmount = 0.3f; s.loopRadius = 0.13f; s.curlStrength = 0.25f;
                    s.startConnector = CableConnectorType.Bnc; s.endConnector = CableConnectorType.Bnc;
                },
            },
            new Preset
            {
                name = "電源の延長ケーブル（IEC C14 → C13）", menuNote = "両端に端子",
                apply = s =>
                {
                    s.diameter = 0.007f; s.segmentLength = 0.02f; s.bendStiffness = 0.5f; s.shapeMemory = 0.6f;
                    s.meanderStrength = 0.55f; s.meanderWavelength = 0.9f; s.loopAmount = 0.3f; s.loopRadius = 0.12f; s.curlStrength = 0.25f;
                    s.startConnector = CableConnectorType.IecC14; s.endConnector = CableConnectorType.IecC13;
                },
            },
            new Preset
            {
                name = "AC アダプターのコード（DC プラグ）", menuNote = "片側だけ端子",
                apply = s =>
                {
                    s.diameter = 0.0035f; s.segmentLength = 0.012f; s.bendStiffness = 0.2f; s.shapeMemory = 0.5f;
                    s.meanderStrength = 0.7f; s.meanderWavelength = 0.4f; s.loopAmount = 0.35f; s.loopRadius = 0.05f; s.curlStrength = 0.35f;
                    s.startConnector = CableConnectorType.None; s.endConnector = CableConnectorType.DcPlug;
                },
            },
            new Preset
            {
                name = "VGA ケーブル（両端 D-sub 15 ピン）",
                apply = s =>
                {
                    s.diameter = 0.0075f; s.segmentLength = 0.02f; s.bendStiffness = 0.55f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.5f; s.meanderWavelength = 1.0f; s.loopAmount = 0.3f; s.loopRadius = 0.13f; s.curlStrength = 0.3f;
                    s.startConnector = CableConnectorType.Vga; s.endConnector = CableConnectorType.Vga;
                },
            },
            new Preset
            {
                name = "DVI ケーブル（両端 DVI-D）",
                apply = s =>
                {
                    s.diameter = 0.008f; s.segmentLength = 0.02f; s.bendStiffness = 0.6f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.5f; s.meanderWavelength = 1.0f; s.loopAmount = 0.3f; s.loopRadius = 0.14f; s.curlStrength = 0.3f;
                    s.startConnector = CableConnectorType.Dvi; s.endConnector = CableConnectorType.Dvi;
                },
            },
            new Preset
            {
                name = "プリンターのケーブル（D-sub 25 → セントロニクス 36）", menuNote = "両端に端子",
                apply = s =>
                {
                    s.diameter = 0.0065f; s.segmentLength = 0.02f; s.bendStiffness = 0.5f; s.shapeMemory = 0.6f;
                    s.meanderStrength = 0.5f; s.meanderWavelength = 0.9f; s.loopAmount = 0.3f; s.loopRadius = 0.12f; s.curlStrength = 0.3f;
                    s.startConnector = CableConnectorType.DSub25; s.endConnector = CableConnectorType.Centronics36;
                },
            },
            new Preset
            {
                // 「直径」はカールの外径。線の太さは coilWireDiameter
                name = "ヘッドホンのカールコード（ミニプラグ）", menuNote = "片側だけ端子",
                apply = s =>
                {
                    s.diameter = 0.010f; s.segmentLength = 0.015f; s.bendStiffness = 0.3f; s.shapeMemory = 0.6f;
                    s.meanderStrength = 0.4f; s.meanderWavelength = 0.6f; s.loopAmount = 0.15f; s.loopRadius = 0.08f; s.curlStrength = 0.3f;
                    s.coil = true; s.coilWireDiameter = 0.003f; s.coilPitch = 0.0045f; s.coilStraightLength = 0.2f;
                    s.coilPointsPerTurn = 6; s.coilRadialSegments = 6;
                    s.startConnector = CableConnectorType.None; s.endConnector = CableConnectorType.MiniPhone;
                },
            },
            new Preset
            {
                name = "ギターのカールシールド（フォーン）", menuNote = "両端に端子",
                apply = s =>
                {
                    s.diameter = 0.022f; s.segmentLength = 0.025f; s.bendStiffness = 0.2f; s.shapeMemory = 0.6f;
                    s.meanderStrength = 0.4f; s.meanderWavelength = 0.9f; s.loopAmount = 0.15f; s.loopRadius = 0.15f; s.curlStrength = 0.3f;
                    s.coil = true; s.coilWireDiameter = 0.006f; s.coilPitch = 0.009f; s.coilStraightLength = 0.3f;
                    s.coilPointsPerTurn = 6; s.coilRadialSegments = 8;
                    s.startConnector = CableConnectorType.Phone; s.endConnector = CableConnectorType.Phone;
                },
            },
            new Preset
            {
                name = "AC アダプターのコード（DC プラグ L字）", menuNote = "片側だけ端子",
                apply = s =>
                {
                    s.diameter = 0.0035f; s.segmentLength = 0.012f; s.bendStiffness = 0.2f; s.shapeMemory = 0.5f;
                    s.meanderStrength = 0.7f; s.meanderWavelength = 0.4f; s.loopAmount = 0.35f; s.loopRadius = 0.05f; s.curlStrength = 0.35f;
                    s.startConnector = CableConnectorType.None; s.endConnector = CableConnectorType.DcPlugL;
                },
            },
            new Preset
            {
                name = "置き方: きれいめ（ゆるい蛇行）", isStyle = true, shortName = "きれいめ", summary = "ゆるく蛇行",
                apply = s => { s.meanderStrength = 0.3f; s.loopAmount = 0f; s.curlStrength = 0.1f; s.spreadWidth = 0.35f; s.gatherLoops = false; },
            },
            new Preset
            {
                name = "置き方: 無造作", isStyle = true, shortName = "無造作", summary = "ばらけたループ",
                apply = s => { s.meanderStrength = 0.7f; s.loopAmount = 0.35f; s.curlStrength = 0.3f; s.spreadWidth = 0.7f; s.gatherLoops = false; },
            },
            new Preset
            {
                name = "置き方: 余りを束ねて置いた", isStyle = true, shortName = "束ねて置く", summary = "たるみを 1 か所に",
                // 余りを 1 か所に巻いて束ね、束ねた所のほかは素直に流す
                apply = s => { s.meanderStrength = 0.3f; s.loopAmount = 0.85f; s.curlStrength = 0.15f; s.spreadWidth = 0.45f; s.gatherLoops = true; },
            },
        };

        /// <summary>ケーブルの種類のプリセット（太さ・硬さ・端子など）</summary>
        public static readonly Preset[] TYPES = Array.FindAll(ALL, p => !p.isStyle);
        /// <summary>置き方のプリセット</summary>
        public static readonly Preset[] STYLES = Array.FindAll(ALL, p => p.isStyle);

        private const string OLD_GATHER_NAME = "置き方: 余りを巻いて置いた";
        // 新旧の名前で同じなのは「置き方: 余りを」まで
        private const int OLD_GATHER_COMMON = 8;

        /// <summary>名前の前方一致で探す。なければ null</summary>
        public static Preset Find(string namePrefix)
        {
            if (string.IsNullOrEmpty(namePrefix)) return null;
            // 以前の名前（「巻いて置く」は、棒への巻きつけと紛らわしいので変えた）
            if (OLD_GATHER_NAME.StartsWith(namePrefix, StringComparison.Ordinal) && namePrefix.Length > OLD_GATHER_COMMON) namePrefix = "置き方: 余りを束ねて置いた";
            foreach (Preset p in ALL)
            {
                if (p.name.StartsWith(namePrefix, StringComparison.Ordinal)) return p;
            }
            return null;
        }
    }
}
#endif
