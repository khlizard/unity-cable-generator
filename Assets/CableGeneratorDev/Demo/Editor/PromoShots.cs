#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace TokageWorks
{
    /// <summary>
    /// 告知用の画像（Booth・SNS）を撮る。バッチモードで呼ぶ。開いているシーンは使わず、空のシーンに場面を作って撮る。
    /// <code>PROMO_SHOT_DIR=出力フォルダ Unity.exe -batchmode -quit -projectPath . -executeMethod TokageWorks.PromoShots.ShootAll</code>
    /// このプロジェクトを Unity で開いているときは、写しのフォルダで回す。
    /// 撮るもの：留めて這わせる（床と壁）、ケーブルの上に乗る、色・カール・3 本並び・L字。それぞれ 16:9 と正方形。
    /// </summary>
    public static class PromoShots
    {
        private const string TEMP_FOLDER = "Assets/__PromoShotsTemp";
        private static readonly List<Object> temp = new List<Object>();
        private static string outDir;

        public static void ShootAll()
        {
            outDir = System.Environment.GetEnvironmentVariable("PROMO_SHOT_DIR");
            if (string.IsNullOrEmpty(outDir)) { Debug.LogError("PROMO PROMO_SHOT_DIR が決まっていません"); return; }
            Directory.CreateDirectory(outDir);
            try
            {
                Fasten();
                Stack();
                Variety();
                Desk();
                Styles();
                TwoClicks();
            }
            finally
            {
                foreach (Object o in temp) if (o != null) Object.DestroyImmediate(o);
                temp.Clear();
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
            }
        }

        /// <summary>
        /// 紹介動画の 3D のカットを、コマの連番（JPG、30 コマ/秒）で書き出す。画面も本物のカーソルも使わない。
        /// <code>PROMO_SHOT_DIR=出力フォルダ Unity.exe -batchmode -quit -projectPath . -executeMethod TokageWorks.PromoShots.ShootVideo</code>
        /// 出力は「出力フォルダ/video/カットの名前/f_00001.jpg」。動画にまとめるのは tools/promo/promo_video.py。
        /// </summary>
        public static void ShootVideo()
        {
            outDir = System.Environment.GetEnvironmentVariable("PROMO_SHOT_DIR");
            if (string.IsNullOrEmpty(outDir)) { Debug.LogError("PROMO PROMO_SHOT_DIR が決まっていません"); return; }
            // PROMO_CUTS にカットの名前（desk,wrap,fasten,fastendesk,bundle,stack,variety,connectors）を並べると、そのカットだけ撮り直す
            string only = System.Environment.GetEnvironmentVariable("PROMO_CUTS");
            var cuts = new Dictionary<string, System.Action>
            {
                { "desk", VideoDesk }, { "wrap", VideoWrap }, { "fasten", VideoFasten }, { "fastendesk", VideoFastenDesk }, { "bundle", VideoBundle },
                { "stack", VideoStack }, { "variety", VideoVariety }, { "connectors", VideoConnectors },
            };
            try
            {
                foreach (KeyValuePair<string, System.Action> cut in cuts)
                {
                    if (string.IsNullOrEmpty(only) || System.Array.IndexOf(only.Split(','), cut.Key) >= 0) cut.Value();
                }
            }
            finally
            {
                EndFilm();
                foreach (Object o in temp) if (o != null) Object.DestroyImmediate(o);
                temp.Clear();
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
            }
        }

        /// <summary>床の電源タップから机の脚を伝い、天板の出っ張りを回り込んで、机の上の機材へ（「机にきれいに這わせる」の見本）。出力は promo_desk_*.png。ShootAll でも撮る</summary>
        public static void ShootDesk()
        {
            outDir = System.Environment.GetEnvironmentVariable("PROMO_SHOT_DIR");
            if (string.IsNullOrEmpty(outDir)) { Debug.LogError("PROMO PROMO_SHOT_DIR が決まっていません"); return; }
            try
            {
                Desk();
            }
            finally
            {
                foreach (Object o in temp) if (o != null) Object.DestroyImmediate(o);
                temp.Clear();
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
            }
        }

        private static void Desk()
        {
            EditorSceneManager.OpenScene("Assets/CableGeneratorDev/Demo/CableDemo.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            QualitySettings.shadowDistance = 12f;
            QualitySettings.shadows = ShadowQuality.All;
            CableData cable = DeskRoute();
            Build(cable, "DeskFasten");
            Debug.Log($"PROMO desk length={cable.settings.cableLength:0.00} points={cable.controlPoints.Count}");
            Shot("promo_desk_wide.png", 1920, 1080, DESK_WIDE.from, DESK_WIDE.lookAt, DESK_WIDE.fov);
            Shot("promo_desk_close.png", 1920, 1080, DESK_CLOSE.from, DESK_CLOSE.lookAt, DESK_CLOSE.fov);
            Shot("promo_desk_edge.png", 1920, 1080, DESK_EDGE.from, DESK_EDGE.lookAt, DESK_EDGE.fov);
            DeskBundle("DeskFasten");
            Shot("promo_bundle_wide.png", 1920, 1080, DESK_WIDE.from, DESK_WIDE.lookAt, DESK_WIDE.fov);
            Shot("promo_bundle_close.png", 1920, 1080, DESK_CLOSE.from, DESK_CLOSE.lookAt, DESK_CLOSE.fov);
            Shot("promo_bundle_edge.png", 1920, 1080, DESK_EDGE.from, DESK_EDGE.lookAt, DESK_EDGE.fov);
        }

        /// <summary>
        /// 机に這わせた 1 本（leaderName）と束ねて、色違いの 3 本を足す（「ほかのケーブルと束ねる」の見本）。
        /// ウィンドウと同じく、相手の留める点の横に留める点を写す。出力は promo_bundle_*.png
        /// </summary>
        private static void DeskBundle(string leaderName) { DeskBundle(leaderName, (cable, index) => Build(cable, "DeskBundle" + index)); }

        /// <summary>place は、束ねる点を入れたケーブルを、なじませて保存する処理（動画では、なじむ所を撮りながら）</summary>
        private static void DeskBundle(string leaderName, System.Action<CableData, int> place)
        {
            Vector3[] starts = { new Vector3(0.41f, 0.04f, 0.95f), new Vector3(0.27f, 0.04f, 0.95f), new Vector3(0.48f, 0.04f, 0.95f) };
            Vector3[] ends = { new Vector3(-0.44f, 0.795f, 0.13f), new Vector3(0.46f, 0.805f, 0.13f), new Vector3(-0.38f, 0.795f, 0.13f) };
            CableColor[] colors = { CableColor.White, CableColor.Red, CableColor.Blue };
            GameObject leaderObject = GameObject.Find(leaderName);
            CableData leader;
            if (leaderObject == null || !CableAssetBaker.TryFindAsset(leaderObject, out leader)) { Debug.LogError("PROMO bundle 相手のケーブルがありません"); return; }
            for (int i = 0; i < starts.Length; i++)
            {
                var occupied = new List<CableBundle.Occupied>();
                foreach (MeshFilter filter in Object.FindObjectsOfType<MeshFilter>())
                {
                    CableData other;
                    if (CableAssetBaker.TryFindAsset(filter.gameObject, out other))
                    {
                        CableBundle.CollectOccupied(other.controlPoints, filter.transform.localToWorldMatrix, other.settings, occupied);
                    }
                }
                CableData cable = New("機材の電源ケーブル", colors[i], starts[i], ends[i], 20 + i, DESK_SLACK);
                Direction(cable, true, Vector3.up);
                Direction(cable, false, Vector3.forward);
                CableSettings settings = cable.settings;
                CableFasten.SurfaceProbe probe = (Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 hitNormal) =>
                {
                    RaycastHit hit;
                    bool found = Physics.Raycast(from, direction, out hit, distance, settings.collisionMask);
                    point = hit.point;
                    hitNormal = hit.normal;
                    return found;
                };
                List<CableControlPoint> pins;
                string error;
                if (!CableBundle.TryBuild(leader.controlPoints, leaderObject.transform.localToWorldMatrix, leader.settings, CableFollow.HalfWidth(settings), settings.Radius,
                        starts[i], ends[i], occupied, probe, out pins, out error))
                {
                    Debug.LogError("PROMO bundle " + i + " " + error);
                    continue;
                }
                cable.controlPoints.InsertRange(1, pins);
                place(cable, i);
            }
        }

        private static readonly Pose DESK_WIDE = new Pose(new Vector3(-1.75f, 0.95f, 1.75f), new Vector3(-0.42f, 0.42f, 0.42f), 40f);
        private static readonly Pose DESK_CLOSE = new Pose(new Vector3(-1.22f, 0.93f, 0.95f), new Vector3(-0.66f, 0.62f, 0.30f), 40f);
        // 天板の出っ張りを回り込む所を、少し下から
        private static readonly Pose DESK_EDGE = new Pose(new Vector3(-1.08f, 0.66f, 0.80f), new Vector3(-0.72f, 0.66f, 0.31f), 36f);

        /// <summary>
        /// 机に這わせる見本のケーブル。脚の手前の面（z = 0.315）をクリップで上がり、脚より出っ張った天板の縁（z = 0.35）と
        /// 天板の上（y = 0.74）をテープで留めて、機材へ向かう。
        /// </summary>
        private static CableData DeskRoute()
        {
            CableData cable = New("機材の電源ケーブル", CableColor.Gray, new Vector3(0.34f, 0.04f, 0.95f), new Vector3(-0.26f, 0.785f, 0.13f), 3, DESK_SLACK);
            Direction(cable, true, Vector3.up);
            Direction(cable, false, Vector3.forward);
            // 黒い脚と木の天板の上で見分けがつくよう、ケーブルは灰色、テープは白にする
            cable.settings.fastenTapeColor = CableFastenerColor.White;
            cable.settings.fastenTapeWidth = 0.03f;
            const float x = -0.741f;
            Pin(cable, new Vector3(x, 0.105f, 0.315f), Vector3.forward, CableFastenerType.Clip);
            Pin(cable, new Vector3(x, 0.375f, 0.315f), Vector3.forward, CableFastenerType.Clip);
            Pin(cable, new Vector3(x, 0.563f, 0.315f), Vector3.forward, CableFastenerType.Clip);
            // 縁の面は高さが 4 cm しかないので、はみ出さないクリップで留める。天板の上のテープは、縁から少し入った所に貼る
            Pin(cable, new Vector3(x, 0.718f, 0.35f), Vector3.forward, CableFastenerType.Clip);
            Pin(cable, new Vector3(x, 0.74f, 0.285f), Vector3.up, CableFastenerType.Tape);
            return cable;
        }

        private const float DESK_SLACK = 0.05f;

        // ---------- 動画のカット ----------

        /// <summary>机の上の機材を 2 か所クリックして、ケーブルが重力でなじむ。続けて、床の電源タップから机の上へ</summary>
        private static void VideoDesk()
        {
            EditorSceneManager.OpenScene("Assets/CableGeneratorDev/Demo/CableDemo.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            QualitySettings.shadowDistance = 12f;
            QualitySettings.shadows = ShadowQuality.All;
            BeginFilm("desk");
            var playerOut = new Vector3(0.46f, 0.805f, 0.13f);
            var mixerIn = new Vector3(-0.44f, 0.795f, 0.13f);
            var mixerPower = new Vector3(-0.26f, 0.785f, 0.13f);
            var strip = new Vector3(0.34f, 0.04f, 0.95f);
            Pose from = Orbit(new Vector3(0.0f, 0.74f, 0.12f), 22f, 188f, 1.75f);
            Pose to = Orbit(new Vector3(0.0f, 0.72f, 0.14f), 26f, 196f, 1.55f);

            Hold(from, from, 14);
            GameObject a = Marker(playerOut, new Color(0.2f, 0.9f, 0.3f));
            Hold(from, from, 12);
            GameObject b = Marker(mixerIn, new Color(0.95f, 0.25f, 0.2f));
            Hold(from, from, 8);
            CableData rca = New("RCA ケーブル（両端に端子）", CableColor.Black, playerOut, mixerIn, 7, 0.2f);
            Direction(rca, true, Vector3.forward);
            Direction(rca, false, Vector3.forward);
            Settle(rca, "DeskRca", from, to, 16, 96, 5);
            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);

            // 床の電源タップから、机の上の機材へ（段差をまたぐ）
            Pose wide = Orbit(new Vector3(0.05f, 0.45f, 0.45f), 24f, 200f, 2.35f);
            Hold(to, wide, 24);
            a = Marker(strip, new Color(0.2f, 0.9f, 0.3f));
            Hold(wide, wide, 10);
            b = Marker(mixerPower, new Color(0.95f, 0.25f, 0.2f));
            Hold(wide, wide, 8);
            CableData power = New("機材の電源ケーブル", CableColor.Black, strip, mixerPower, 12, 0.2f);
            Direction(power, true, Vector3.up);
            Direction(power, false, Vector3.forward);
            Pose wideEnd = Orbit(new Vector3(0.05f, 0.45f, 0.45f), 26f, 190f, 2.2f);
            Settle(power, "DeskPower", wide, wideEnd, 12, 100, 6);
            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);
            Hold(wideEnd, wideEnd, 16);
        }

        /// <summary>照明スタンドの灯体から、支柱に巻きつけて、床の電源タップへ</summary>
        private static void VideoWrap()
        {
            EditorSceneManager.OpenScene("Assets/CableGeneratorDev/Demo/CableDemo.unity", OpenSceneMode.Single);
            // 照明スタンドは、ふだんは隠してある
            foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
                if (root.name == DemoSceneBuilder.STAND) root.SetActive(true);
            Physics.SyncTransforms();
            BeginFilm("wrap");
            Vector3 stand = DemoSceneBuilder.STAND_POSITION;
            Pose p0 = new Pose(new Vector3(3.3f, 1.25f, 2.7f), stand + new Vector3(-0.25f, 0.95f, 0f), 40f);
            Pose p1 = new Pose(new Vector3(3.1f, 1.2f, 2.45f), stand + new Vector3(-0.3f, 0.9f, 0f), 40f);
            Hold(p0, p0, 8);
            CableData cable = New("機材の電源ケーブル", CableColor.Black, DemoSceneBuilder.STAND_INLET, new Vector3(0.48f, 0.04f, 0.95f), 4, 0.12f);
            Direction(cable, true, Vector3.forward);
            Direction(cable, false, Vector3.up);
            CableSceneHandles.AddWrap(cable, stand + Vector3.up * 1.45f, stand + Vector3.up * 0.55f, 0.0175f);
            Settle(cable, "FilmWrap", p0, p1, 14, 90, 6);
            Hold(p1, p1, 14);
        }

        /// <summary>床にテープで留めたケーブルを、カメラが追う</summary>
        private static void VideoFasten()
        {
            Stage(new Color(0.20f, 0.20f, 0.21f), new Color(0.13f, 0.13f, 0.14f));
            Light(new Vector3(-1.6f, 2.5f, 2.8f), new Vector3(0.2f, 0.15f, 0.5f), 6.0f);
            BeginFilm("fasten");
            Pose p0 = new Pose(new Vector3(1.30f, 0.34f, 1.15f), new Vector3(0.55f, 0.12f, 0.3f), 42f);
            Pose p1 = new Pose(new Vector3(0.45f, 0.44f, 1.40f), new Vector3(0.1f, 0.2f, 0.2f), 46f);
            Hold(p0, p0, 4);

            // 床：テープを 1 つずつ足していく見せ方にはせず、できた形をなじませる所を見せる
            CableData floor = New("電源ケーブル（太・硬い）", CableColor.Black, new Vector3(1.9f, 0.006f, 0.45f), new Vector3(-0.66f, 0.006f, 1.7f), 5, 0.05f);
            floor.settings.fastenTapeColor = CableFastenerColor.Silver;
            floor.settings.fastenTapeWidth = 0.06f;
            for (int i = 0; i <= 5; i++) Pin(floor, new Vector3(1.47f - i * 0.45f, 0f, 0.34f), Vector3.up, CableFastenerType.Tape);
            CableFasten.SplitCorner(floor.controlPoints, floor.controlPoints.Count - 2, new Vector3(-0.78f, 0f, 1.3f), Vector3.up, floor.settings);
            Pin(floor, new Vector3(-0.78f, 0f, 0.82f), Vector3.up, CableFastenerType.Tape);
            Pin(floor, new Vector3(-0.78f, 0f, 1.3f), Vector3.up, CableFastenerType.Tape);
            Settle(floor, "FilmFloor", p0, p1, 10, 50, 8);

            Hold(p1, p1, 14);
        }

        /// <summary>床の電源タップから机の脚を伝い、天板の出っ張りを回り込んで、机の上の機材へ</summary>
        private static void VideoFastenDesk()
        {
            EditorSceneManager.OpenScene("Assets/CableGeneratorDev/Demo/CableDemo.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            QualitySettings.shadowDistance = 12f;
            QualitySettings.shadows = ShadowQuality.All;
            BeginFilm("fastendesk");
            Hold(DESK_WIDE, DESK_WIDE, 6);
            Settle(DeskRoute(), "FilmDesk", DESK_WIDE, DESK_CLOSE, 12, 78, 2);
            Hold(DESK_CLOSE, DESK_CLOSE, 24);
        }

        /// <summary>机に這わせた 1 本の横に、色違いの 3 本が 1 本ずつ束ねられていく。机の角から、縁を回り込む所へ寄る</summary>
        private static void VideoBundle()
        {
            EditorSceneManager.OpenScene("Assets/CableGeneratorDev/Demo/CableDemo.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            QualitySettings.shadowDistance = 12f;
            QualitySettings.shadows = ShadowQuality.All;
            Build(DeskRoute(), "DeskFasten");
            BeginFilm("bundle");
            Hold(DESK_CLOSE, DESK_CLOSE, 6);
            DeskBundle("DeskFasten", (cable, index) =>
                Settle(cable, "FilmBundle" + index, Mix(DESK_CLOSE, DESK_EDGE, index / 3f), Mix(DESK_CLOSE, DESK_EDGE, (index + 1) / 3f), 4, 26, 6));
            Hold(DESK_EDGE, DESK_EDGE, 14);
        }

        /// <summary>あとから引いたケーブルが、先のケーブルの上に乗る</summary>
        private static void VideoStack()
        {
            Stage(new Color(0.20f, 0.20f, 0.21f), new Color(0.13f, 0.13f, 0.14f));
            Light(new Vector3(-1.6f, 1.5f, 2.2f), new Vector3(0.05f, 0f, 0.8f), 4.6f);
            Build(New("電源ケーブル（太・硬い）", CableColor.Black, new Vector3(-0.9f, 0.006f, 0.75f), new Vector3(0.9f, 0.006f, 0.85f), 2, 0.04f), "FilmStackA");
            Build(New("LAN ケーブル", CableColor.Gray, new Vector3(-0.9f, 0.004f, 1.0f), new Vector3(0.9f, 0.004f, 0.62f), 4, 0.04f), "FilmStackB");
            BeginFilm("stack");
            Pose p0 = new Pose(new Vector3(0.05f, 0.40f, 1.85f), new Vector3(0.05f, 0.0f, 0.8f), 38f);
            Pose p1 = new Pose(new Vector3(0.30f, 0.22f, 1.40f), new Vector3(0.15f, 0.0f, 0.8f), 36f);
            Pose p2 = new Pose(new Vector3(0.42f, 0.14f, 1.14f), new Vector3(0.18f, 0.01f, 0.8f), 34f);
            Hold(p0, p0, 12);
            Settle(New("RCA ケーブル（両端に端子）", CableColor.Red, new Vector3(-0.25f, 0.004f, 0.35f), new Vector3(-0.05f, 0.004f, 1.35f), 6, 0.06f), "FilmStackC", p0, Mix(p0, p1, 0.5f), 8, 40, 8);
            Settle(New("XLR ケーブル", CableColor.Blue, new Vector3(0.15f, 0.005f, 0.35f), new Vector3(0.4f, 0.005f, 1.35f), 8, 0.06f), "FilmStackD", Mix(p0, p1, 0.5f), p1, 8, 40, 8);
            Settle(New("HDMI ケーブル", CableColor.White, new Vector3(0.6f, 0.005f, 0.4f), new Vector3(-0.45f, 0.005f, 1.3f), 9, 0.05f), "FilmStackE", p1, p2, 8, 44, 8);
            Hold(p2, p2, 24);
        }

        /// <summary>7 色と、カール・3 本並び・L字を、横へ流して見せる</summary>
        private static void VideoVariety()
        {
            Variety(false);
            BeginFilm("variety");
            Pose p0 = new Pose(new Vector3(0.55f, 0.36f, 1.75f), new Vector3(0.50f, 0.0f, 0.9f), 38f);
            Pose p1 = new Pose(new Vector3(-0.55f, 0.36f, 1.75f), new Vector3(-0.50f, 0.0f, 0.9f), 38f);
            Hold(p0, p0, 10);
            Hold(p0, p1, 80);
            Hold(p1, p1, 14);
        }

        /// <summary>1.0.0 のあとに増えた端子 16 種類を、床にばらっと並べて、横へ流して見せる</summary>
        private static void VideoConnectors()
        {
            Stage(new Color(0.20f, 0.20f, 0.21f), new Color(0.13f, 0.13f, 0.14f));
            Light(new Vector3(-1.1f, 1.9f, 2.3f), new Vector3(0f, 0f, 1.0f), 5.2f);
            // 端子と、太さ・硬さを借りるプリセット（手前の端だけに端子を付ける）
            var list = new (CableConnectorType type, string preset)[]
            {
                (CableConnectorType.Vga, "VGA ケーブル"), (CableConnectorType.Xlr5Male, "DMX ケーブル"),
                (CableConnectorType.Rj45, "LAN ケーブル"), (CableConnectorType.Speakon, "スピーカーケーブル"),
                (CableConnectorType.DcPlug, "AC アダプターのコード（DC プラグ）"), (CableConnectorType.Dvi, "DVI ケーブル"),
                (CableConnectorType.Bnc, "BNC ケーブル"), (CableConnectorType.Centronics36, "プリンターのケーブル"),
                (CableConnectorType.Hdmi, "HDMI ケーブル"), (CableConnectorType.MiniPhoneL, "ミニプラグ ケーブル"),
                (CableConnectorType.IecC14, "電源の延長ケーブル"), (CableConnectorType.UsbC, "USB Type-C ケーブル"),
                (CableConnectorType.Xlr5Female, "DMX ケーブル"), (CableConnectorType.DSub25, "プリンターのケーブル"),
                (CableConnectorType.MiniPhone, "ミニプラグ ケーブル"), (CableConnectorType.DcPlugL, "AC アダプターのコード（DC プラグ L字）"),
            };
            for (int i = 0; i < list.Length; i++)
            {
                // 奥の列を先に、手前の列をあとに置く。奥の端は 1 か所へ寄せて、束から広がる形にする
                bool front = i >= 8;
                int k = i % 8;
                float x = -0.34f + k * 0.09f + (front ? 0.045f : 0f);
                float z = (front ? 1.21f : 1.08f) + (CableNoise.Hash01(i, 5) - 0.5f) * 0.03f;
                float yaw = (CableNoise.Hash01(i, 91) - 0.5f) * 40f;
                Vector3 start = new Vector3(x * 0.55f + (CableNoise.Hash01(i, 17) - 0.5f) * 0.08f, 0.012f, 0.50f + (front ? 0f : 0.05f));
                CableData c = New(list[i].preset, CableColor.Black, start, new Vector3(x, 0.014f, z), 60 + i, 0.035f);
                c.settings.meanderStrength *= 0.35f;
                c.settings.startConnector = CableConnectorType.None;
                c.settings.endConnector = list[i].type;
                // L字は、ケーブルが横へ出る向きに寝かせる（上へ出すと、ケーブルが宙に浮いて床に影だけが落ちる）
                if (CableConnectorBuilder.IsLShaped(list[i].type)) c.settings.endConnectorRoll = 90f;
                Direction(c, false, Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0f, -1f));
                Build(c, "Connector" + i);
            }
            BeginFilm("connectors");
            Pose p0 = new Pose(new Vector3(-0.17f, 0.40f, 1.44f), new Vector3(-0.15f, 0.0f, 1.13f), 34f);
            Pose p1 = new Pose(new Vector3(0.22f, 0.40f, 1.44f), new Vector3(0.20f, 0.0f, 1.13f), 34f);
            Hold(p0, p0, 8);
            Hold(p0, p1, 84);
            Hold(p1, p1, 12);
        }

        // ---------- 動画の部品 ----------

        private struct Pose
        {
            public Vector3 from;
            public Vector3 lookAt;
            public float fov;
            public Pose(Vector3 from, Vector3 lookAt, float fov) { this.from = from; this.lookAt = lookAt; this.fov = fov; }
        }

        /// <summary>Scene ビューと同じ決め方の視点（注視点、見下ろす角度、向き、注視点からの距離）</summary>
        private static Pose Orbit(Vector3 pivot, float pitch, float yaw, float distance)
        {
            Vector3 forward = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
            return new Pose(pivot - forward * distance, pivot, 40f);
        }

        private static Pose Mix(Pose a, Pose b, float t)
        {
            t = t * t * (3f - 2f * t);
            return new Pose(Vector3.Lerp(a.from, b.from, t), Vector3.Lerp(a.lookAt, b.lookAt, t), Mathf.Lerp(a.fov, b.fov, t));
        }

        private static Camera filmCamera;
        private static RenderTexture filmTarget;
        private static Texture2D filmTexture;
        private static string filmDir;
        private static int filmFrame;
        private const int FILM_W = 1920, FILM_H = 1080;

        private static void BeginFilm(string cut)
        {
            EndFilm();
            filmDir = Path.Combine(outDir, "video", cut);
            if (Directory.Exists(filmDir)) Directory.Delete(filmDir, true);
            Directory.CreateDirectory(filmDir);
            filmFrame = 0;
            var camObject = new GameObject("FilmCam");
            filmCamera = camObject.AddComponent<Camera>();
            filmCamera.nearClipPlane = 0.05f;
            filmCamera.farClipPlane = 40f;
            filmCamera.clearFlags = CameraClearFlags.SolidColor;
            filmCamera.backgroundColor = new Color(0.05f, 0.05f, 0.055f);
            filmCamera.allowHDR = false;
            filmTarget = new RenderTexture(FILM_W, FILM_H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 8 };
            filmTexture = new Texture2D(FILM_W, FILM_H, TextureFormat.RGB24, false);
            filmCamera.targetTexture = filmTarget;
        }

        private static void EndFilm()
        {
            if (filmCamera != null) { filmCamera.targetTexture = null; Object.DestroyImmediate(filmCamera.gameObject); }
            if (filmTarget != null) { filmTarget.Release(); Object.DestroyImmediate(filmTarget); }
            if (filmTexture != null) Object.DestroyImmediate(filmTexture);
            filmCamera = null;
            filmTarget = null;
            filmTexture = null;
            if (filmDir != null) Debug.Log("PROMO filmed " + filmDir + " frames=" + filmFrame);
            filmDir = null;
        }

        private static void Frame(Pose pose)
        {
            filmCamera.transform.position = pose.from;
            filmCamera.transform.LookAt(pose.lookAt);
            filmCamera.fieldOfView = pose.fov;
            filmCamera.Render();
            RenderTexture.active = filmTarget;
            filmTexture.ReadPixels(new Rect(0, 0, FILM_W, FILM_H), 0, 0);
            filmTexture.Apply();
            RenderTexture.active = null;
            filmFrame++;
            File.WriteAllBytes(Path.Combine(filmDir, $"f_{filmFrame:00000}.jpg"), filmTexture.EncodeToJPG(93));
        }

        /// <summary>frames コマのあいだ、視点を a から b へ動かす</summary>
        private static void Hold(Pose a, Pose b, int frames)
        {
            for (int i = 0; i < frames; i++) Frame(Mix(a, b, frames > 1 ? i / (float)(frames - 1) : 1f));
        }

        /// <summary>クリックした所の印（光る小さな球）</summary>
        private static GameObject Marker(Vector3 position, Color color)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.position = position;
            go.transform.localScale = Vector3.one * 0.03f;
            var m = new Material(Shader.Find("Standard"));
            temp.Add(m);
            m.color = color;
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", color * 1.6f);
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        /// <summary>
        /// ケーブルを置いてなじませる所を撮る。はじめの形を show コマ見せ、そのあと 1 コマにつき stepsPerFrame 歩ずつ進める。
        /// settle コマで止まらなければ、残りは一気に解く。撮り終えたら保存する（あとのケーブルの相手になる）。
        /// </summary>
        private static void Settle(CableData data, string name, Pose a, Pose b, int show, int settle, int stepsPerFrame)
        {
            if (data.autoLength) data.ApplyAutoLength();
            string message;
            if (!CablePipeline.Generate(data, out message)) { Debug.LogError("PROMO generate " + name + ": " + message); return; }
            var go = new GameObject(name + "_live");
            var filter = go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            CableMeshStats stats;
            Mesh mesh = CablePipeline.BuildMesh(data, null, false, out stats);
            temp.Add(mesh);
            filter.sharedMesh = mesh;
            renderer.sharedMaterials = CablePipeline.GetMaterials(data, mesh);
            int total = show + settle;
            for (int i = 0; i < show; i++) Frame(Mix(a, b, i / (float)(total - 1)));
            CableSimulationSolver solver = CablePipeline.CreateSolver(data);
            try
            {
                for (int i = 0; i < settle; i++)
                {
                    for (int k = 0; k < stepsPerFrame && solver != null && !solver.Finished; k++) solver.Step();
                    if (solver != null)
                    {
                        data.positions = (Vector3[])solver.Pos.Clone();
                        mesh = CablePipeline.BuildMesh(data, mesh, false, out stats);
                        filter.sharedMesh = mesh;
                    }
                    Frame(Mix(a, b, (show + i) / (float)(total - 1)));
                }
                if (solver != null)
                {
                    int left = 0;
                    while (!solver.Finished && solver.StepCount < data.settings.maxSteps) { solver.Step(); left++; }
                    data.positions = (Vector3[])solver.Pos.Clone();
                    Debug.Log($"PROMO settle {name}: steps={solver.StepCount} afterFilm={left}");
                }
            }
            finally
            {
                if (solver != null) solver.Dispose();
            }
            Object.DestroyImmediate(go);
            CableData asset;
            if (CableAssetBaker.BakeNew(data, TEMP_FOLDER, name, out asset) == null) Debug.LogError("PROMO bake " + name);
        }

        // ---------- 場面 ----------

        /// <summary>床にテープで留めて這わせる。手前に新しい端子の端を並べる（机に這わせる見本は ShootDesk）</summary>
        private static void Fasten()
        {
            Stage(new Color(0.20f, 0.20f, 0.21f), new Color(0.13f, 0.13f, 0.14f));

            CableData floor = New("電源ケーブル（太・硬い）", CableColor.Black, new Vector3(1.9f, 0.006f, 0.45f), new Vector3(-0.66f, 0.006f, 1.7f), 5, 0.05f);
            floor.settings.fastenTapeColor = CableFastenerColor.Silver;
            floor.settings.fastenTapeWidth = 0.06f;
            for (int i = 0; i <= 5; i++) Pin(floor, new Vector3(1.47f - i * 0.45f, 0f, 0.34f), Vector3.up, CableFastenerType.Tape);
            CableFasten.SplitCorner(floor.controlPoints, floor.controlPoints.Count - 2, new Vector3(-0.78f, 0f, 1.3f), Vector3.up, floor.settings);
            Pin(floor, new Vector3(-0.78f, 0f, 0.82f), Vector3.up, CableFastenerType.Tape);
            Pin(floor, new Vector3(-0.78f, 0f, 1.3f), Vector3.up, CableFastenerType.Tape);
            Build(floor, "FastenFloor");

            CableData curl = New("ギターのカールシールド", CableColor.Red, new Vector3(0.70f, 0.014f, 0.50f), new Vector3(0.38f, 0.014f, 1.00f), 11, 0.2f);
            Direction(curl, false, new Vector3(0.1f, 0f, -1f));
            Build(curl, "FastenCurl");

            string[] presets = { "AV ケーブル（3 色の RCA）", "HDMI ケーブル", "LAN ケーブル", "USB Type-C ケーブル", "DMX ケーブル", "VGA ケーブル" };
            CableColor[] colors = { CableColor.Black, CableColor.Black, CableColor.Gray, CableColor.White, CableColor.Black, CableColor.Gray };
            for (int i = 0; i < presets.Length; i++)
            {
                float x = 0.24f - i * 0.15f;
                CableData c = New(presets[i], colors[i], new Vector3(x * 0.7f + 0.02f, 0.012f, 0.52f + (i % 2) * 0.04f), new Vector3(x, 0.012f, 1.03f - (i % 2) * 0.03f), 31 + i, 0.05f);
                Direction(c, false, new Vector3(0f, 0f, -1f));
                Direction(c, true, new Vector3(0f, 0f, 1f));
                Build(c, "FastenNew" + i);
            }

            Light(new Vector3(-2.2f, 2.3f, 2.4f), new Vector3(0.1f, 0.15f, 0.55f), 5.2f);
            Shot("promo_fasten_wide.png", 1920, 1080, new Vector3(-0.08f, 0.44f, 1.66f), new Vector3(-0.08f, 0.13f, 0.5f), 50f);
            Shot("promo_fasten_square.png", 1080, 1080, new Vector3(0.55f, 0.62f, 1.75f), new Vector3(0.25f, 0.2f, 0.3f), 46f);
            // 床のテープと角に寄る
            Shot("promo_fasten_close.png", 1920, 1080, new Vector3(1.55f, 0.36f, 1.05f), new Vector3(0.75f, 0.2f, 0.15f), 40f);
        }

        /// <summary>あとから作ったケーブルが、先のケーブルの上に乗る</summary>
        private static void Stack()
        {
            Stage(new Color(0.20f, 0.20f, 0.21f), new Color(0.13f, 0.13f, 0.14f));

            // 先に引く 2 本（太い電源と、灰色の LAN）。床に寝かせる
            CableData a = New("電源ケーブル（太・硬い）", CableColor.Black, new Vector3(-0.9f, 0.006f, 0.75f), new Vector3(0.9f, 0.006f, 0.85f), 2, 0.04f);
            Build(a, "StackA");
            CableData b = New("LAN ケーブル", CableColor.Gray, new Vector3(-0.9f, 0.004f, 1.0f), new Vector3(0.9f, 0.004f, 0.62f), 4, 0.04f);
            Build(b, "StackB");
            // あとから、またいで引く 3 本
            CableData c = New("RCA ケーブル（両端に端子）", CableColor.Red, new Vector3(-0.25f, 0.004f, 0.35f), new Vector3(-0.05f, 0.004f, 1.35f), 6, 0.06f);
            Build(c, "StackC");
            CableData d = New("XLR ケーブル", CableColor.Blue, new Vector3(0.15f, 0.005f, 0.35f), new Vector3(0.4f, 0.005f, 1.35f), 8, 0.06f);
            Build(d, "StackD");
            CableData e = New("HDMI ケーブル", CableColor.White, new Vector3(0.6f, 0.005f, 0.4f), new Vector3(-0.45f, 0.005f, 1.3f), 9, 0.05f);
            Build(e, "StackE");

            Light(new Vector3(-1.6f, 1.5f, 2.2f), new Vector3(0.05f, 0f, 0.8f), 4.6f);
            Shot("promo_stack_wide.png", 1920, 1080, new Vector3(0.05f, 0.34f, 1.75f), new Vector3(0.05f, 0.0f, 0.8f), 40f);
            Shot("promo_stack_square.png", 1080, 1080, new Vector3(0.15f, 0.30f, 1.55f), new Vector3(0.12f, 0.0f, 0.8f), 40f);
            // 交わる所に寄る
            Shot("promo_stack_close.png", 1920, 1080, new Vector3(0.42f, 0.13f, 1.12f), new Vector3(0.18f, 0.01f, 0.8f), 34f);
        }

        /// <summary>7 色と、カール・3 本並び・L字</summary>
        private static void Variety() { Variety(true); }

        private static void Variety(bool shoot)
        {
            Stage(new Color(0.20f, 0.20f, 0.21f), new Color(0.13f, 0.13f, 0.14f));

            CableColor[] colors = { CableColor.White, CableColor.Gray, CableColor.Red, CableColor.Blue, CableColor.Yellow, CableColor.Green, CableColor.Black };
            for (int i = 0; i < colors.Length; i++)
            {
                // 並べて見せるので、たるみは小さくして重ならないようにする
                float x = -0.86f + i * 0.12f;
                CableData c = New("フォーンケーブル", colors[i], new Vector3(x, 0.006f, 0.45f), new Vector3(x + 0.01f, 0.006f, 1.2f), 20 + i, 0.012f);
                // まっすぐ並べる：長さを両端の距離より少しだけ長くし、蛇行させない
                c.autoLength = false;
                c.settings.cableLength = 0.75f * 1.03f;
                c.settings.meanderStrength = 0f;
                Build(c, "Color" + i);
            }
            CableData coil = New("ヘッドホンのカールコード", CableColor.Black, new Vector3(0.04f, 0.006f, 0.5f), new Vector3(0.08f, 0.006f, 1.2f), 41, 0.2f);
            Direction(coil, false, new Vector3(0f, 0f, -1f));
            Build(coil, "Coil");
            CableData guitar = New("ギターのカールシールド", CableColor.Red, new Vector3(0.27f, 0.014f, 0.5f), new Vector3(0.30f, 0.014f, 1.2f), 43, 0.2f);
            Direction(guitar, false, new Vector3(0f, 0f, -1f));
            Build(guitar, "Guitar");
            CableData av = New("AV ケーブル（3 色の RCA）", CableColor.Black, new Vector3(0.52f, 0.012f, 0.5f), new Vector3(0.53f, 0.012f, 1.2f), 45, 0.05f);
            Direction(av, false, new Vector3(0f, 0f, -1f));
            Direction(av, true, new Vector3(0f, 0f, 1f));
            Build(av, "Av");
            CableData dc = New("AC アダプターのコード（DC プラグ L字）", CableColor.Black, new Vector3(0.74f, 0.006f, 0.5f), new Vector3(0.75f, 0.006f, 1.2f), 47, 0.05f);
            Direction(dc, false, new Vector3(0f, 0f, -1f));
            Build(dc, "DcL");

            Light(new Vector3(-2.0f, 2.2f, 2.6f), new Vector3(0f, 0f, 0.8f), 5.0f);
            if (!shoot) return;
            Shot("promo_variety_wide.png", 1920, 1080, new Vector3(-0.05f, 0.62f, 2.0f), new Vector3(-0.05f, 0.0f, 0.88f), 44f);
            Shot("promo_variety_square.png", 1080, 1080, new Vector3(0.40f, 0.5f, 1.85f), new Vector3(0.40f, 0.0f, 0.95f), 38f);
            Shot("promo_colors_square.png", 1080, 1080, new Vector3(-0.50f, 0.5f, 1.85f), new Vector3(-0.50f, 0.0f, 0.95f), 38f);
        }

        /// <summary>Styles だけを撮る（PROMO_SHOT_DIR に出す）</summary>
        public static void ShootStyles()
        {
            outDir = System.Environment.GetEnvironmentVariable("PROMO_SHOT_DIR");
            if (string.IsNullOrEmpty(outDir)) { Debug.LogError("PROMO PROMO_SHOT_DIR が決まっていません"); return; }
            Directory.CreateDirectory(outDir);
            try { Styles(); TwoClicks(); }
            finally
            {
                foreach (Object o in temp) if (o != null) Object.DestroyImmediate(o);
                temp.Clear();
                AssetDatabase.DeleteAsset(TEMP_FOLDER);
            }
        }

        /// <summary>
        /// 置き方 3 通り（きれいめ・無造作・輪にして置く）を混ぜた、デモの机まわりの配線。
        /// 中身は DemoDirector.PerformMany（画面の操作で作るカット）と同じ 8 本。Booth の「置き方は 3 通り」に使う
        /// </summary>
        private static void Styles()
        {
            EditorSceneManager.OpenScene("Assets/CableGeneratorDev/Demo/CableDemo.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            QualitySettings.shadowDistance = 12f;
            QualitySettings.shadows = ShadowQuality.All;
            Vector3 back = new Vector3(0f, 0f, 1f), up = Vector3.up;
            // 机の上：RCA を 2 本
            StyleCable("Neat", "RCA ケーブル", new Vector3(0.46f, 0.805f, 0.13f), back, new Vector3(-0.44f, 0.795f, 0.13f), back, null, -1f, "置き方: きれいめ", 11);
            StyleCable("Casual", "RCA ケーブル", new Vector3(0.43f, 0.805f, 0.13f), back, new Vector3(-0.41f, 0.795f, 0.13f), back, null, -1f, "置き方: 無造作", 12);
            // 電源 2 本（床の電源タップ → 机の上の機材）
            StyleCable("Power1", "機材の電源ケーブル", new Vector3(0.34f, 0.04f, 0.95f), up, new Vector3(-0.26f, 0.785f, 0.13f), back, null, -1f, null, 13);
            StyleCable("Power2", "機材の電源ケーブル", new Vector3(0.41f, 0.04f, 0.95f), up, new Vector3(0.20f, 0.80f, 0.13f), back, null, -1f, null, 14);
            // XLR：机の縁に沿わせて、スピーカーへ
            StyleCable("Xlr", "XLR ケーブル", new Vector3(-0.33f, 0.79f, 0.13f), back, new Vector3(1.25f, 0.18f, -0.03f), back,
                new[] { new Vector3(-0.33f, 0.74f, 0.31f), new Vector3(0.74f, 0.74f, 0.31f) }, 0.04f, null, 15);
            // 延長コード：床を直角に這わせる（なじませない）
            StyleCable("Extension", "延長コード", new Vector3(1.75f, 0f, 0.45f), Vector3.zero, new Vector3(0.59f, 0.04f, 0.95f), up,
                new[] { new Vector3(0.95f, 0f, 0.45f), new Vector3(0.95f, 0f, 0.95f) }, 0.02f, null, 16, false);
            // 余ったケーブルを、床に輪にして置く
            StyleCable("Coil", "フォーンケーブル", new Vector3(-0.38f, 0.79f, 0.13f), back, new Vector3(-0.15f, 0f, 1.15f), Vector3.zero, null, 1.3f, "置き方: 余りを束ねて置いた", 17);
            // 太いケーブルを、無造作に
            StyleCable("Thick", "太い多芯", new Vector3(0.75f, 0f, 1.30f), Vector3.zero, new Vector3(-0.55f, 0f, 0.75f), Vector3.zero, null, 0.6f, "置き方: 無造作", 18);
            // DemoDirector の VIEW_MANY_END と同じ向き（Scene ビューの距離は size の 2 倍）
            Quaternion rot = Quaternion.Euler(30f, 184f, 0f);
            Vector3 pivot = new Vector3(0.12f, 0.34f, 0.50f);
            Shot("promo_styles.png", 1968, 1632, pivot - rot * Vector3.forward * 2.24f, pivot, 50f);
        }

        /// <summary>
        /// Booth の「両端をクリックするだけ」の 2 コマ：何も無い机の機材と、RCA を 1 本引いたあと。
        /// 始点・終点の印はスライドを作る側で描くので、画面の中の位置（左下が 0,0、右上が 1,1）を promo_two_clicks.txt に書く
        /// </summary>
        private static void TwoClicks()
        {
            EditorSceneManager.OpenScene("Assets/CableGeneratorDev/Demo/CableDemo.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            QualitySettings.shadowDistance = 12f;
            QualitySettings.shadows = ShadowQuality.All;
            Vector3 start = new Vector3(0.46f, 0.805f, 0.13f), end = new Vector3(-0.44f, 0.795f, 0.13f), back = new Vector3(0f, 0f, 1f);
            Quaternion rot = Quaternion.Euler(24f, 198f, 0f);
            Vector3 pivot = new Vector3(0.02f, 0.80f, 0.05f);
            Vector3 from = pivot - rot * Vector3.forward * 1.5f;
            const float FOV = 23f;
            const int W = 1968, H = 796;
            Shot("promo_two_clicks_1.png", W, H, from, pivot, FOV);
            StyleCable("TwoClicks", "RCA ケーブル", start, back, end, back, null, -1f, null, 11);
            Shot("promo_two_clicks_2.png", W, H, from, pivot, FOV);
            var camObject = new GameObject("Cam");
            var cam = camObject.AddComponent<Camera>();
            cam.transform.position = from;
            cam.transform.LookAt(pivot);
            cam.fieldOfView = FOV;
            cam.aspect = (float)W / H;
            Vector3 a = cam.WorldToViewportPoint(start), b = cam.WorldToViewportPoint(end);
            File.WriteAllText(Path.Combine(outDir, "promo_two_clicks.txt"), string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} {1} {2} {3}", a.x, a.y, b.x, b.y));
            Object.DestroyImmediate(camObject);
        }

        private static void StyleCable(string name, string preset, Vector3 start, Vector3 startDir, Vector3 end, Vector3 endDir, Vector3[] pinned, float slack, string style, int seed, bool settle = true)
        {
            CableData data = New(preset, CableColor.Black, start, end, seed, slack >= 0f ? slack : CableData.DEFAULT_LENGTH_SLACK);
            if (style != null) CablePresets.Find(style).Apply(data.settings);
            data.settings.seed = seed;
            if (startDir != Vector3.zero) Direction(data, true, startDir);
            if (endDir != Vector3.zero) Direction(data, false, endDir);
            if (pinned != null)
            {
                foreach (Vector3 p in pinned) data.controlPoints.Insert(data.controlPoints.Count - 1, new CableControlPoint { position = p, pinned = true });
            }
            if (settle) { Build(data, "Style" + name); return; }
            // なじませない 1 本は、中間点の間をまっすぐ通す
            data.settings.meanderStrength = 0f;
            data.ApplyAutoLength();
            string message;
            if (!CablePipeline.Generate(data, out message)) { Debug.LogError("PROMO generate " + name + ": " + message); return; }
            CableData asset;
            CableAssetBaker.BakeNew(data, TEMP_FOLDER, "Style" + name, out asset);
        }

        // ---------- 部品 ----------

        private static void Stage(Color floor, Color wall)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Box("Floor", new Vector3(0f, -0.5f, 1f), new Vector3(8f, 1f, 6f), floor, 0.42f);
            Box("Wall", new Vector3(0f, 1.5f, -0.5f), new Vector3(8f, 3f, 1f), wall, 0.12f);
            Physics.SyncTransforms();

            // 金属に映る、暗めの空
            var sky = new Cubemap(16, TextureFormat.RGBA32, false);
            temp.Add(sky);
            foreach (CubemapFace face in new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY, CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ })
            {
                Color col = face == CubemapFace.PositiveY ? new Color(0.75f, 0.76f, 0.80f) : face == CubemapFace.NegativeY ? new Color(0.08f, 0.08f, 0.09f) : face == CubemapFace.NegativeX ? new Color(0.50f, 0.51f, 0.54f) : new Color(0.16f, 0.16f, 0.18f);
                var px = new Color[16 * 16];
                for (int k = 0; k < px.Length; k++) px[k] = col;
                sky.SetPixels(px, face);
            }
            sky.Apply();
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflection = sky;
            RenderSettings.reflectionIntensity = 0.55f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.085f, 0.09f, 0.10f);
            QualitySettings.shadowDistance = 10f;
            QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.pixelLightCount = 4;
        }

        private static void Light(Vector3 from, Vector3 lookAt, float intensity)
        {
            var lightObject = new GameObject("Key");
            lightObject.transform.position = from;
            lightObject.transform.LookAt(lookAt);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Spot;
            light.range = 12f;
            light.spotAngle = 46f;
            light.innerSpotAngle = 14f;
            light.intensity = intensity;
            light.color = new Color(1f, 0.975f, 0.94f);
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.85f;
            light.shadowBias = 0.01f;
            light.shadowNormalBias = 0.1f;
            light.shadowResolution = LightShadowResolution.VeryHigh;
        }

        private static GameObject Box(string name, Vector3 center, Vector3 size, Color color, float gloss)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = center;
            go.transform.localScale = size;
            var m = new Material(Shader.Find("Standard"));
            temp.Add(m);
            m.color = color;
            m.SetFloat("_Glossiness", gloss);
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        private static CableData New(string preset, CableColor color, Vector3 start, Vector3 end, int seed, float slack)
        {
            var data = ScriptableObject.CreateInstance<CableData>();
            temp.Add(data);
            CablePresets.Find(preset).Apply(data.settings);
            data.settings.color = color;
            data.settings.seed = seed;
            data.settings.environmentCollision = true;
            data.settings.useFloorPlane = false;
            data.EnsureEndpoints(start, end);
            data.autoLength = true;
            data.lengthSlack = slack;
            return data;
        }

        private static void Pin(CableData data, Vector3 surfacePoint, Vector3 normal, CableFastenerType type)
        {
            data.controlPoints.Insert(data.controlPoints.Count - 1, new CableControlPoint
            {
                position = surfacePoint + normal * data.settings.Radius, pinned = true,
                surfaceNormal = normal, surfacePoint = surfacePoint, fastener = type,
            });
        }

        private static void Direction(CableData data, bool start, Vector3 dir)
        {
            CableControlPoint cp = data.controlPoints[start ? 0 : data.controlPoints.Count - 1];
            cp.useDirection = true;
            cp.direction = dir.normalized;
        }

        /// <summary>なじませて保存する（保存したケーブルだけが、あとのケーブルの相手になる）</summary>
        private static void Build(CableData data, string name)
        {
            if (data.autoLength) data.ApplyAutoLength();
            string message;
            if (!CablePipeline.Generate(data, out message)) { Debug.LogError("PROMO generate " + name + ": " + message); return; }
            CablePipeline.SimulateBlocking(data);
            CableData asset;
            GameObject go = CableAssetBaker.BakeNew(data, TEMP_FOLDER, name, out asset);
            if (go == null) Debug.LogError("PROMO bake " + name);
        }

        private static void Shot(string file, int width, int height, Vector3 from, Vector3 lookAt, float fov)
        {
            var camObject = new GameObject("Cam");
            var cam = camObject.AddComponent<Camera>();
            cam.transform.position = from;
            cam.transform.LookAt(lookAt);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 30f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.05f, 0.055f);
            cam.allowHDR = false;
            var rt = new RenderTexture(width * 2, height * 2, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.Render();
            var small = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(rt, small);
            RenderTexture.active = small;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(outDir, file), tex.EncodeToPNG());
            cam.targetTexture = null;
            Object.DestroyImmediate(camObject);
            Object.DestroyImmediate(tex);
            rt.Release();
            small.Release();
            Debug.Log("PROMO wrote " + file);
        }
    }
}
#endif
