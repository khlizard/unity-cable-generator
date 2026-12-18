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
            // 英数字の名前。言語が変わっても同じで、スクリプトの CableConnection.preset にも書ける
            public string id;
            // 正式な名前（日本語）。保存したケーブルの記録とスクリプトが使うので、変えない。画面には L を通して出す
            public string name;
            // 種類の一覧での分類（CATEGORIES のどれか）。置き方には無い
            public string category;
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
            public string MenuLabel => string.IsNullOrEmpty(menuNote) ? L.T(name) : L.F("{0}　— {1}", L.T(name), L.T(menuNote));
            /// <summary>置き方のボタンに出す名前</summary>
            public string ShortLabel => L.T(shortName);
            /// <summary>置き方のひとことの説明</summary>
            public string Summary => L.T(summary);

            /// <summary>
            /// プリセットを当てる。種類のときは、種類が決める項目（端子とカール）をまず既定に戻してから当てる
            /// （前の種類の端子やカールが残らないように。apply は書いた項目しか変えない）
            /// </summary>
            public void Apply(CableSettings s)
            {
                if (isStyle)
                {
                    apply(s);
                    return;
                }
                bool startTurned = CableConnectorBuilder.LExitFollowsPort(s.startConnector);
                bool endTurned = CableConnectorBuilder.LExitFollowsPort(s.endConnector);
                ResetTypeFields(s);
                apply(s);
                // AC アダプターの本体は、コードが下へ出る向きから始める（ほかの端子の「上」とは逆）。
                // 本体の端子に替えたときと、本体からほかへ替えたときだけ、回転をその端子のはじめの値にする
                if (startTurned || CableConnectorBuilder.LExitFollowsPort(s.startConnector)) s.startConnectorRoll = CableConnectorBuilder.DefaultRoll(s.startConnector);
                if (endTurned || CableConnectorBuilder.LExitFollowsPort(s.endConnector)) s.endConnectorRoll = CableConnectorBuilder.DefaultRoll(s.endConnector);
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
                // 回転は種類が決めない（当てたときに、はじめの値を入れることがあるだけ）ので、比べない
                copy.startConnectorRoll = settings.startConnectorRoll;
                copy.endConnectorRoll = settings.endConnectorRoll;
                if (UnityEngine.JsonUtility.ToJson(copy) == current) return i;
            }
            return -1;
        }

        /// <summary>settings が、index 番のプリセットを選んだままの値か（プリセットが決めない項目は、変えていてよい）</summary>
        public static bool Matches(CableSettings settings, int index)
        {
            if (settings == null || index < 0 || index >= TYPES.Length) return false;
            string current = UnityEngine.JsonUtility.ToJson(settings);
            var copy = UnityEngine.JsonUtility.FromJson<CableSettings>(current);
            TYPES[index].Apply(copy);
            copy.startConnectorRoll = settings.startConnectorRoll;
            copy.endConnectorRoll = settings.endConnectorRoll;
            return UnityEngine.JsonUtility.ToJson(copy) == current;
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
            s.tripleCord = defaults.tripleCord;
            s.tripleSplitLength = defaults.tripleSplitLength;
            s.tripleJackPitch = defaults.tripleJackPitch;
        }

        public static readonly Preset[] ALL =
        {
            new Preset
            {
                id = "power-standard", name = L.N("電源ケーブル（標準）"), category = L.N("電源"), menuNote = L.N("接地 2P → IEC C13"),
                apply = s =>
                {
                    s.diameter = 0.008f; s.segmentLength = 0.02f; s.bendStiffness = 0.5f; s.shapeMemory = 0.6f;
                    s.meanderStrength = 0.55f; s.meanderWavelength = 0.9f; s.loopAmount = 0.3f; s.loopRadius = 0.12f; s.curlStrength = 0.25f;
                    s.startConnector = CableConnectorType.AcPlug2PE; s.endConnector = CableConnectorType.IecC13;
                },
            },
            new Preset
            {
                id = "power-heavy", name = L.N("電源ケーブル（太・硬い）"), category = L.N("電源"), menuNote = L.N("接地 2P → IEC C13"),
                apply = s =>
                {
                    // 1.0.0 では 11mm。IEC C13 の端子に入る太さ（9mm）にした
                    s.diameter = 0.009f; s.segmentLength = 0.025f; s.bendStiffness = 0.75f; s.shapeMemory = 0.7f;
                    s.meanderStrength = 0.4f; s.meanderWavelength = 1.4f; s.loopAmount = 0.2f; s.loopRadius = 0.18f; s.curlStrength = 0.3f;
                    s.startConnector = CableConnectorType.AcPlug2PE; s.endConnector = CableConnectorType.IecC13;
                },
            },
            new Preset
            {
                id = "mic-xlr-phone", name = L.N("マイク・音響ケーブル (XLR)"), category = L.N("音響"), menuNote = L.N("XLR メス → フォーン"),
                apply = s =>
                {
                    s.diameter = 0.006f; s.segmentLength = 0.018f; s.bendStiffness = 0.4f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.6f; s.meanderWavelength = 0.8f; s.loopAmount = 0.4f; s.loopRadius = 0.11f; s.curlStrength = 0.4f;
                    // XLR ケーブル（メス → オス）と同じ太さ・硬さなので、端子で分ける（マイクをミキサーやアンプのフォーンの口へ）
                    s.startConnector = CableConnectorType.XlrFemale; s.endConnector = CableConnectorType.Phone;
                },
            },
            new Preset
            {
                id = "thin-usb-a-c", name = L.N("細いケーブル (USB・RCA)"), category = L.N("映像・PC"), menuNote = "USB Type-A → Type-C",
                apply = s =>
                {
                    s.diameter = 0.004f; s.segmentLength = 0.012f; s.bendStiffness = 0.25f; s.shapeMemory = 0.5f;
                    s.meanderStrength = 0.7f; s.meanderWavelength = 0.45f; s.loopAmount = 0.35f; s.loopRadius = 0.06f; s.curlStrength = 0.35f;
                    // USB ケーブル（Type-A → Type-B）と同じ太さ・硬さなので、端子で分ける（充電・スマホ用）
                    s.startConnector = CableConnectorType.UsbA; s.endConnector = CableConnectorType.UsbC;
                },
            },
            new Preset
            {
                id = "rca", name = L.N("RCA ケーブル（両端に端子）"), category = L.N("音響"),
                apply = s =>
                {
                    s.diameter = 0.005f; s.segmentLength = 0.014f; s.bendStiffness = 0.3f; s.shapeMemory = 0.55f;
                    s.meanderStrength = 0.65f; s.meanderWavelength = 0.5f; s.loopAmount = 0.35f; s.loopRadius = 0.07f; s.curlStrength = 0.35f;
                    s.startConnector = CableConnectorType.Rca; s.endConnector = CableConnectorType.Rca;
                },
            },
            new Preset
            {
                id = "usb-a-b", name = L.N("USB ケーブル（Type-A → Type-B）"), category = L.N("映像・PC"),
                apply = s =>
                {
                    s.diameter = 0.004f; s.segmentLength = 0.012f; s.bendStiffness = 0.25f; s.shapeMemory = 0.5f;
                    s.meanderStrength = 0.7f; s.meanderWavelength = 0.45f; s.loopAmount = 0.35f; s.loopRadius = 0.06f; s.curlStrength = 0.35f;
                    s.startConnector = CableConnectorType.UsbA; s.endConnector = CableConnectorType.UsbB;
                },
            },
            new Preset
            {
                id = "xlr", name = L.N("XLR ケーブル（メス → オス）"), category = L.N("音響"),
                apply = s =>
                {
                    s.diameter = 0.006f; s.segmentLength = 0.018f; s.bendStiffness = 0.4f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.6f; s.meanderWavelength = 0.8f; s.loopAmount = 0.4f; s.loopRadius = 0.11f; s.curlStrength = 0.4f;
                    s.startConnector = CableConnectorType.XlrFemale; s.endConnector = CableConnectorType.XlrMale;
                },
            },
            new Preset
            {
                id = "phone", name = L.N("フォーンケーブル（両端 6.3mm）"), category = L.N("音響"),
                apply = s =>
                {
                    s.diameter = 0.006f; s.segmentLength = 0.018f; s.bendStiffness = 0.4f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.6f; s.meanderWavelength = 0.8f; s.loopAmount = 0.4f; s.loopRadius = 0.11f; s.curlStrength = 0.4f;
                    s.startConnector = CableConnectorType.Phone; s.endConnector = CableConnectorType.Phone;
                },
            },
            new Preset
            {
                id = "power-2p-iec", name = L.N("機材の電源ケーブル（平行 2P → IEC C13）"), category = L.N("電源"), menuNote = L.N("両端に端子"),
                apply = s =>
                {
                    s.diameter = 0.007f; s.segmentLength = 0.02f; s.bendStiffness = 0.5f; s.shapeMemory = 0.6f;
                    s.meanderStrength = 0.55f; s.meanderWavelength = 0.9f; s.loopAmount = 0.3f; s.loopRadius = 0.12f; s.curlStrength = 0.25f;
                    s.startConnector = CableConnectorType.AcPlug2P; s.endConnector = CableConnectorType.IecC13;
                },
            },
            new Preset
            {
                id = "extension-reel", name = L.N("延長コード・リール（接地 2P プラグ）"), category = L.N("電源"), menuNote = L.N("片側だけ端子"),
                apply = s =>
                {
                    s.diameter = 0.010f; s.segmentLength = 0.025f; s.bendStiffness = 0.7f; s.shapeMemory = 0.7f;
                    s.meanderStrength = 0.4f; s.meanderWavelength = 1.4f; s.loopAmount = 0.2f; s.loopRadius = 0.18f; s.curlStrength = 0.3f;
                    s.startConnector = CableConnectorType.AcPlug2PE; s.endConnector = CableConnectorType.None;
                },
            },
            new Preset
            {
                id = "mains-c30", name = L.N("幹線（C 型 30A、太い）"), category = L.N("電源"), menuNote = L.N("片側だけ端子"),
                apply = s =>
                {
                    s.diameter = 0.018f; s.segmentLength = 0.04f; s.bendStiffness = 0.9f; s.shapeMemory = 0.75f;
                    s.meanderStrength = 0.3f; s.meanderWavelength = 2.2f; s.loopAmount = 0.15f; s.loopRadius = 0.3f; s.curlStrength = 0.2f;
                    s.startConnector = CableConnectorType.CType30A; s.endConnector = CableConnectorType.None;
                },
            },
            new Preset
            {
                id = "multicore", name = L.N("太い多芯ケーブル"), category = L.N("音響"), menuNote = L.N("両端 スピコン"),
                apply = s =>
                {
                    // 多芯のスピーカーケーブル（バイアンプ用など）。1.0.0 では 16mm。スピコンの端子に入る太さ（15mm）にした
                    s.diameter = 0.015f; s.segmentLength = 0.035f; s.bendStiffness = 0.9f; s.shapeMemory = 0.75f;
                    s.meanderStrength = 0.3f; s.meanderWavelength = 2.2f; s.loopAmount = 0.15f; s.loopRadius = 0.3f; s.curlStrength = 0.2f;
                    s.startConnector = CableConnectorType.Speakon; s.endConnector = CableConnectorType.Speakon;
                },
            },
            // ここから下の種類は 1.1.0 で足した。スクリプト（CableConnection.preset）が名前で呼ぶので名前は変えず、ウィンドウが番号で覚えているので並びも変えない
            new Preset
            {
                id = "hdmi", name = L.N("HDMI ケーブル（両端に端子）"), category = L.N("映像・PC"),
                apply = s =>
                {
                    s.diameter = 0.007f; s.segmentLength = 0.02f; s.bendStiffness = 0.55f; s.shapeMemory = 0.6f;
                    s.meanderStrength = 0.5f; s.meanderWavelength = 0.9f; s.loopAmount = 0.3f; s.loopRadius = 0.12f; s.curlStrength = 0.25f;
                    s.startConnector = CableConnectorType.Hdmi; s.endConnector = CableConnectorType.Hdmi;
                },
            },
            new Preset
            {
                id = "usb-c", name = L.N("USB Type-C ケーブル（両端に端子）"), category = L.N("映像・PC"),
                apply = s =>
                {
                    s.diameter = 0.004f; s.segmentLength = 0.012f; s.bendStiffness = 0.25f; s.shapeMemory = 0.5f;
                    s.meanderStrength = 0.7f; s.meanderWavelength = 0.45f; s.loopAmount = 0.35f; s.loopRadius = 0.06f; s.curlStrength = 0.35f;
                    s.startConnector = CableConnectorType.UsbC; s.endConnector = CableConnectorType.UsbC;
                },
            },
            new Preset
            {
                id = "lan", name = L.N("LAN ケーブル（両端 RJ45）"), category = L.N("映像・PC"),
                apply = s =>
                {
                    s.diameter = 0.0055f; s.segmentLength = 0.016f; s.bendStiffness = 0.45f; s.shapeMemory = 0.6f;
                    s.meanderStrength = 0.55f; s.meanderWavelength = 0.7f; s.loopAmount = 0.3f; s.loopRadius = 0.09f; s.curlStrength = 0.3f;
                    s.startConnector = CableConnectorType.Rj45; s.endConnector = CableConnectorType.Rj45;
                },
            },
            new Preset
            {
                id = "mini-plug", name = L.N("ミニプラグ ケーブル（両端 3.5mm）"), category = L.N("音響"),
                apply = s =>
                {
                    s.diameter = 0.0035f; s.segmentLength = 0.012f; s.bendStiffness = 0.2f; s.shapeMemory = 0.5f;
                    s.meanderStrength = 0.7f; s.meanderWavelength = 0.4f; s.loopAmount = 0.35f; s.loopRadius = 0.05f; s.curlStrength = 0.35f;
                    s.startConnector = CableConnectorType.MiniPhone; s.endConnector = CableConnectorType.MiniPhone;
                },
            },
            new Preset
            {
                id = "speakon", name = L.N("スピーカーケーブル（両端 スピコン）"), category = L.N("音響"),
                apply = s =>
                {
                    s.diameter = 0.009f; s.segmentLength = 0.022f; s.bendStiffness = 0.6f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.5f; s.meanderWavelength = 1.1f; s.loopAmount = 0.3f; s.loopRadius = 0.15f; s.curlStrength = 0.3f;
                    s.startConnector = CableConnectorType.Speakon; s.endConnector = CableConnectorType.Speakon;
                },
            },
            new Preset
            {
                id = "dmx", name = L.N("DMX ケーブル（5 ピン メス → オス）"), category = L.N("その他"),
                apply = s =>
                {
                    s.diameter = 0.006f; s.segmentLength = 0.018f; s.bendStiffness = 0.4f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.6f; s.meanderWavelength = 0.8f; s.loopAmount = 0.4f; s.loopRadius = 0.11f; s.curlStrength = 0.4f;
                    s.startConnector = CableConnectorType.Xlr5Female; s.endConnector = CableConnectorType.Xlr5Male;
                },
            },
            new Preset
            {
                id = "bnc", name = L.N("BNC ケーブル（同軸、両端に端子）"), category = L.N("映像・PC"),
                apply = s =>
                {
                    s.diameter = 0.006f; s.segmentLength = 0.018f; s.bendStiffness = 0.6f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.45f; s.meanderWavelength = 1.0f; s.loopAmount = 0.3f; s.loopRadius = 0.13f; s.curlStrength = 0.25f;
                    s.startConnector = CableConnectorType.Bnc; s.endConnector = CableConnectorType.Bnc;
                },
            },
            new Preset
            {
                id = "iec-extension", name = L.N("電源の延長ケーブル（IEC C14 → C13）"), category = L.N("電源"), menuNote = L.N("両端に端子"),
                apply = s =>
                {
                    s.diameter = 0.007f; s.segmentLength = 0.02f; s.bendStiffness = 0.5f; s.shapeMemory = 0.6f;
                    s.meanderStrength = 0.55f; s.meanderWavelength = 0.9f; s.loopAmount = 0.3f; s.loopRadius = 0.12f; s.curlStrength = 0.25f;
                    s.startConnector = CableConnectorType.IecC14; s.endConnector = CableConnectorType.IecC13;
                },
            },
            new Preset
            {
                id = "dc-adapter", name = L.N("AC アダプターのコード（DC プラグ）"), category = L.N("電源"), menuNote = L.N("片側だけ端子"),
                apply = s =>
                {
                    s.diameter = 0.0035f; s.segmentLength = 0.012f; s.bendStiffness = 0.2f; s.shapeMemory = 0.5f;
                    s.meanderStrength = 0.7f; s.meanderWavelength = 0.4f; s.loopAmount = 0.35f; s.loopRadius = 0.05f; s.curlStrength = 0.35f;
                    s.startConnector = CableConnectorType.None; s.endConnector = CableConnectorType.DcPlug;
                },
            },
            new Preset
            {
                id = "vga", name = L.N("VGA ケーブル（両端 D-sub 15 ピン）"), category = L.N("映像・PC"),
                apply = s =>
                {
                    s.diameter = 0.0075f; s.segmentLength = 0.02f; s.bendStiffness = 0.55f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.5f; s.meanderWavelength = 1.0f; s.loopAmount = 0.3f; s.loopRadius = 0.13f; s.curlStrength = 0.3f;
                    s.startConnector = CableConnectorType.Vga; s.endConnector = CableConnectorType.Vga;
                },
            },
            new Preset
            {
                id = "dvi", name = L.N("DVI ケーブル（両端 DVI-D）"), category = L.N("映像・PC"),
                apply = s =>
                {
                    s.diameter = 0.008f; s.segmentLength = 0.02f; s.bendStiffness = 0.6f; s.shapeMemory = 0.65f;
                    s.meanderStrength = 0.5f; s.meanderWavelength = 1.0f; s.loopAmount = 0.3f; s.loopRadius = 0.14f; s.curlStrength = 0.3f;
                    s.startConnector = CableConnectorType.Dvi; s.endConnector = CableConnectorType.Dvi;
                },
            },
            new Preset
            {
                id = "printer", name = L.N("プリンターのケーブル（D-sub 25 → セントロニクス 36）"), category = L.N("映像・PC"), menuNote = L.N("両端に端子"),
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
                id = "headphone-curl", name = L.N("ヘッドホンのカールコード（ミニプラグ）"), category = L.N("音響"), menuNote = L.N("片側だけ端子"),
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
                id = "guitar-curl", name = L.N("ギターのカールシールド（フォーン）"), category = L.N("音響"), menuNote = L.N("両端に端子"),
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
                id = "dc-adapter-angled", name = L.N("AC アダプターのコード（DC プラグ L字）"), category = L.N("電源"), menuNote = L.N("片側だけ端子"),
                apply = s =>
                {
                    s.diameter = 0.0035f; s.segmentLength = 0.012f; s.bendStiffness = 0.2f; s.shapeMemory = 0.5f;
                    s.meanderStrength = 0.7f; s.meanderWavelength = 0.4f; s.loopAmount = 0.35f; s.loopRadius = 0.05f; s.curlStrength = 0.35f;
                    s.startConnector = CableConnectorType.None; s.endConnector = CableConnectorType.DcPlugL;
                },
            },
            new Preset
            {
                id = "av-rca", name = L.N("AV ケーブル（3 色の RCA）"), category = L.N("映像・PC"),
                apply = s =>
                {
                    s.diameter = 0.004f; s.segmentLength = 0.014f; s.bendStiffness = 0.3f; s.shapeMemory = 0.55f;
                    s.meanderStrength = 0.65f; s.meanderWavelength = 0.5f; s.loopAmount = 0.35f; s.loopRadius = 0.07f; s.curlStrength = 0.35f;
                    s.startConnector = CableConnectorType.Rca; s.endConnector = CableConnectorType.Rca;
                    s.tripleCord = true; s.tripleSplitLength = 0.12f; s.tripleJackPitch = 0.016f;
                },
            },
            new Preset
            {
                id = "neat", name = L.N("置き方: きれいめ（ゆるい蛇行）"), isStyle = true, shortName = L.N("きれいめ"), summary = L.N("ゆるく蛇行"),
                apply = s => { s.meanderStrength = 0.3f; s.loopAmount = 0f; s.curlStrength = 0.1f; s.spreadWidth = 0.35f; s.gatherLoops = false; },
            },
            new Preset
            {
                id = "casual", name = L.N("置き方: 無造作"), isStyle = true, shortName = L.N("無造作"), summary = L.N("ばらけたループ"),
                apply = s => { s.meanderStrength = 0.7f; s.loopAmount = 0.35f; s.curlStrength = 0.3f; s.spreadWidth = 0.7f; s.gatherLoops = false; },
            },
            new Preset
            {
                id = "gathered", name = L.N("置き方: 余りを束ねて置いた"), isStyle = true, shortName = L.N("輪にして置く"), summary = L.N("たるみを 1 か所に"),
                // 余りを 1 か所に巻いて束ね、束ねた所のほかは素直に流す
                apply = s => { s.meanderStrength = 0.3f; s.loopAmount = 0.85f; s.curlStrength = 0.15f; s.spreadWidth = 0.45f; s.gatherLoops = true; },
            },
            // 1.2.0 で足した種類。置き方のあとに足す（前からある並びを、1 つも動かさない）
            new Preset
            {
                id = "ac-adapter-wall", name = L.N("AC アダプター（本体をコンセントに挿す）"), category = L.N("電源"), menuNote = L.N("本体 → DC プラグ"),
                apply = s =>
                {
                    s.diameter = 0.0035f; s.segmentLength = 0.012f; s.bendStiffness = 0.2f; s.shapeMemory = 0.5f;
                    s.meanderStrength = 0.7f; s.meanderWavelength = 0.4f; s.loopAmount = 0.35f; s.loopRadius = 0.05f; s.curlStrength = 0.35f;
                    s.startConnector = CableConnectorType.AcAdapter; s.endConnector = CableConnectorType.DcPlug;
                },
            },
        };

        /// <summary>ケーブルの種類のプリセット（太さ・硬さ・端子など）</summary>
        public static readonly Preset[] TYPES = Array.FindAll(ALL, p => !p.isStyle);
        /// <summary>置き方のプリセット</summary>
        public static readonly Preset[] STYLES = Array.FindAll(ALL, p => p.isStyle);

        /// <summary>種類の一覧の分類（この順に並べる）。一覧が長いので、まず用途で選べるようにする</summary>
        public static readonly string[] CATEGORIES = { L.N("音響"), L.N("映像・PC"), L.N("電源"), L.N("その他") };
        // 分類を決めていない種類の行き先（CATEGORIES の最後）
        private const string OTHER = "その他";

        /// <summary>種類の分類。分類の無い種類（足し忘れ）は「その他」</summary>
        public static string CategoryOf(Preset type)
        {
            return type != null && !string.IsNullOrEmpty(type.category) ? type.category : OTHER;
        }

        /// <summary>分類を決めてある種類か（テスト用。足し忘れを見つける）</summary>
        public static bool HasCategory(Preset type)
        {
            return type != null && !string.IsNullOrEmpty(type.category);
        }

        /// <summary>
        /// 種類の一覧を、分類ごとのサブメニュー（「分類/名前」）にして返す。0 番目は「カスタム」。
        /// typeOfItem[i] は、一覧の i 番目の TYPES の番号（カスタムは -1）
        /// </summary>
        public static string[] BuildTypeMenu(out int[] typeOfItem)
        {
            string[] labels;
            return BuildTypeMenu(out typeOfItem, out labels);
        }

        /// <param name="labels">分類を付けない、項目だけの名前（選んだあとの欄に出す）</param>
        public static string[] BuildTypeMenu(out int[] typeOfItem, out string[] labels)
        {
            var items = new System.Collections.Generic.List<string> { L.T("カスタム") };
            var plain = new System.Collections.Generic.List<string> { L.T("カスタム") };
            var indices = new System.Collections.Generic.List<int> { -1 };
            foreach (string category in CATEGORIES)
            {
                for (int i = 0; i < TYPES.Length; i++)
                {
                    if (CategoryOf(TYPES[i]) != category) continue;
                    items.Add(L.T(category) + "/" + TYPES[i].MenuLabel);
                    plain.Add(TYPES[i].MenuLabel);
                    indices.Add(i);
                }
            }
            typeOfItem = indices.ToArray();
            labels = plain.ToArray();
            return items.ToArray();
        }

        // いまの名前（上の STYLES の定義と同じ文字）
        private const string NEW_GATHER_NAME = "置き方: 余りを束ねて置いた";
        private const string OLD_GATHER_NAME = "置き方: 余りを巻いて置いた";
        // 新旧の名前で同じなのは「置き方: 余りを」まで
        private const int OLD_GATHER_COMMON = 8;

        /// <summary>id で探す。なければ null</summary>
        public static Preset FindById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (Preset p in ALL)
            {
                if (p.id == id) return p;
            }
            return null;
        }

        /// <summary>id（全体が同じ）か、名前の前方一致で探す。なければ null</summary>
        public static Preset Find(string namePrefix)
        {
            if (string.IsNullOrEmpty(namePrefix)) return null;
            Preset byId = FindById(namePrefix);
            if (byId != null) return byId;
            // 以前の名前（「巻いて置く」は、棒への巻きつけと紛らわしいので変えた）
            if (OLD_GATHER_NAME.StartsWith(namePrefix, StringComparison.Ordinal) && namePrefix.Length > OLD_GATHER_COMMON) namePrefix = NEW_GATHER_NAME;
            foreach (Preset p in ALL)
            {
                if (p.name.StartsWith(namePrefix, StringComparison.Ordinal)) return p;
            }
            return null;
        }
    }
}
#endif
