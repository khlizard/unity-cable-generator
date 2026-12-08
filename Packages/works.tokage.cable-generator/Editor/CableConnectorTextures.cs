#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 全種類の端子で共有するアトラス（ノーマル、メタリック＋スムースネス、色別アルベド）とマテリアルをコードで生成して保存する。
    /// u は円周方向（左右でつながる）、v は軸方向（y = 0 が下）。
    /// 下側（v 0.00〜0.70）は u 方向に周回する帯、上側（v 0.70〜0.95）は u を 4 等分した面の絵。
    /// </summary>
    public static class CableConnectorTextures
    {
        public const int WIDTH = 512;
        public const int HEIGHT = 512;

        private const string NORMAL_NAME = "Connector_Normal";
        private const string METALLIC_NAME = "Connector_MetallicSmoothness";

        // 帯の番号
        private const int BAND_KNURL = 0;
        private const int BAND_GROOVE = 1;
        private const int BAND_RING = 2;
        private const int BAND_GOLD = 3;
        private const int BAND_GOLD_SLIT = 4;
        private const int BAND_NICKEL = 5;
        private const int BAND_PLASTIC = 6;
        private const int BAND_RUBBER = 7;
        private const int BAND_BRASS = 8;
        private const int BAND_GRIP = 9;
        private const int BAND_COUNT = 10;

        // 帯の v 範囲 [下端, 上端)
        private static readonly float[] BAND_MIN = { 0.00f, 0.25f, 0.31f, 0.34f, 0.37f, 0.45f, 0.48f, 0.51f, 0.59f, 0.62f };
        private static readonly float[] BAND_MAX = { 0.25f, 0.31f, 0.34f, 0.37f, 0.45f, 0.48f, 0.51f, 0.59f, 0.62f, 0.66f };
        // 帯ごとのノーマルの強さ
        private static readonly float[] BAND_STRENGTH = { 4.0f, 3.0f, 0f, 0f, 3.0f, 0f, 0f, 3.0f, 0f, 3.0f };

        // 領域 ID：帯は 0〜9、すき間埋めは 10 / 11、面のセルは 20〜23
        private const int REGION_FILL_LOW = 10;
        private const int REGION_FILL_HIGH = 11;
        private const int REGION_CELL_BASE = 20;
        // 足した単色の帯（穴の色、白い樹脂）と、いちばん上の小さな面のセル
        private const int REGION_BAND_HOLE = 12;
        private const int REGION_BAND_WHITE = 13;
        private const int REGION_SMALL_CELL_BASE = 30;

        // すき間埋め（PLASTIC と同じ値）の範囲
        private const float FILL_LOW_MIN = 0.66f;
        private const float FILL_LOW_MAX = 0.70f;
        private const float FILL_HIGH_MIN = 0.95f;

        // 足した単色の帯の境目（FILL_LOW の範囲を 2 つに分ける）。前の版ではここは使っていなかった
        private const float EXTRA_BAND_SPLIT = 0.68f;
        // 小さな面の絵（FILL_HIGH の範囲）。横に 8 つ並べられ、今は 7 つ使っている。前の版ではここは使っていなかった
        private const float SMALL_CELL_WIDTH = 0.125f;
        private const float SMALL_CELL_V_CENTER = 0.975f;
        private const float SMALL_CELL_V_HALF = 0.025f;
        private const int SMALL_CELL_COUNT = 7;
        // 面に貼られるのはセルの内側だけ（CableConnectorBuilder の FACE_* と合わせる）
        private const float SMALL_CELL_USED_X = 0.92f;
        private const float SMALL_CELL_USED_Y = 0.84f;

        // 面の絵の範囲
        private const float CELL_V_MIN = 0.70f;
        private const float CELL_V_MAX = 0.95f;
        private const float CELL_V_CENTER = 0.825f;
        private const float CELL_V_HALF = 0.125f;
        private const float CELL_WIDTH = 0.25f;
        private const float CELL_STRENGTH = 2.0f;
        private const float HOLE_EDGE = 0.05f;

        private static readonly float[] SLIT_CENTERS = { 0.125f, 0.375f, 0.625f, 0.875f };
        private const float SLIT_HALF_WIDTH = 0.014f;
        private const float SLIT_EDGE = 0.006f;
        private const float SLIT_MIN_T = 0.35f;

        private static readonly Color KNURL_ALBEDO = new Color(0.80f, 0.80f, 0.82f, 1f);
        private static readonly Color GROOVE_ALBEDO = new Color(0.42f, 0.42f, 0.44f, 1f);
        private static readonly Color GOLD_ALBEDO = new Color(1.00f, 0.78f, 0.36f, 1f);
        private static readonly Color SLIT_ALBEDO = new Color(0.04f, 0.04f, 0.04f, 1f);
        private static readonly Color NICKEL_ALBEDO = new Color(0.78f, 0.78f, 0.80f, 1f);
        private static readonly Color PLASTIC_ALBEDO = new Color(0.035f, 0.035f, 0.04f, 1f);
        private static readonly Color RUBBER_ALBEDO = new Color(0.03f, 0.03f, 0.03f, 1f);
        private static readonly Color BRASS_ALBEDO = new Color(0.86f, 0.68f, 0.34f, 1f);
        private static readonly Color HOLE_ALBEDO = new Color(0.01f, 0.01f, 0.01f, 1f);
        private static readonly Color WHITE_RESIN_ALBEDO = new Color(0.85f, 0.85f, 0.83f, 1f);

        /// <summary>1 画素ぶんの情報。</summary>
        private struct Texel
        {
            public int region;
            public float h;
            public Color albedo;
            public float metallic;
            public float smooth;
            public float strength;
        }

        /// <summary>端子のマテリアル（全種類で共有、色の輪の色だけ違う）を返す。ウィンドウで選んだ種類のものを返す。</summary>
        public static Material GetMaterial(CableConnectorColor color)
        {
            return CableMaterialLibrary.GetConnector(CableMaterialLibrary.Selected, color, CableColor.Black);
        }

        /// <summary>
        /// 端子のマテリアルとテクスチャの名前の元。胴が黒なら前の版と同じ名前（Connector_Red など）にして、保存済みのケーブルの参照を変えない
        /// </summary>
        public static string BaseName(CableConnectorColor ring, CableColor body)
        {
            return body == CableColor.Black ? "Connector_" + ring : "Connector_" + ring + "_" + body;
        }

        /// <summary>ケーブルの被覆の色（マテリアルの _Color）。黒は前の版と同じ値</summary>
        public static Color CableAlbedo(CableColor color)
        {
            switch (color)
            {
                case CableColor.White: return new Color(0.80f, 0.80f, 0.78f, 1f);
                case CableColor.Gray: return new Color(0.30f, 0.30f, 0.31f, 1f);
                case CableColor.Red: return new Color(0.62f, 0.06f, 0.06f, 1f);
                case CableColor.Blue: return new Color(0.06f, 0.22f, 0.62f, 1f);
                case CableColor.Yellow: return new Color(0.88f, 0.68f, 0.06f, 1f);
                case CableColor.Green: return new Color(0.08f, 0.45f, 0.16f, 1f);
                default: return new Color(0.03f, 0.03f, 0.03f, 1f);
            }
        }

        /// <summary>Standard シェーダーの端子のマテリアルを、作らずに探す（同梱のもの → 前に作ったもの）。無ければ null。</summary>
        public static Material LoadStandardMaterial(CableConnectorColor color)
        {
            return LoadStandardMaterial(color, CableColor.Black);
        }

        public static Material LoadStandardMaterial(CableConnectorColor ring, CableColor body)
        {
            string name = BaseName(ring, body);
            var existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(CablePaths.ConnectorFolder, name));
            if (existing != null) return existing;
            return AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(CablePaths.GeneratedConnectorFolder, name));
        }

        /// <summary>Standard シェーダーの端子のマテリアル。なければテクスチャごと作る。</summary>
        public static Material GetStandardMaterial(CableConnectorColor color)
        {
            return GetStandardMaterial(color, CableColor.Black);
        }

        /// <summary>Standard シェーダーの端子のマテリアル（色の輪 ring、胴 body）。なければテクスチャごと作る。</summary>
        public static Material GetStandardMaterial(CableConnectorColor ring, CableColor body)
        {
            string name = BaseName(ring, body);
            // 同梱のもの → 前に作ったもの の順に探す
            var existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(CablePaths.ConnectorFolder, name));
            if (existing != null) return existing;
            folder = CablePaths.GeneratedConnectorFolder;
            string matPath = MaterialPath(folder, name);
            existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Standard");
            if (shader == null) return null;
            if (!CableAssetBaker.EnsureFolder(folder)) return null;

            // ノーマルとメタリックは色によらないので、同梱のものがあればそれを使う。足りない PNG だけ作る
            string normalPath = BundledOr(NORMAL_NAME);
            string metallicPath = BundledOr(METALLIC_NAME);
            string albedoPath = AlbedoPath(ring, body);
            bool needNormal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath) == null;
            bool needMetallic = AssetDatabase.LoadAssetAtPath<Texture2D>(metallicPath) == null;
            bool needAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath) == null;
            if (needNormal || needMetallic || needAlbedo)
            {
                Texel[] texels = BuildTexels(ring, body);
                if (needNormal) WriteNormal(texels);
                if (needMetallic) WriteMetallic(texels);
                if (needAlbedo) WriteAlbedo(texels, ring, body);
            }

            var material = new Material(shader);
            material.name = name;
            material.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath));
            material.SetColor("_Color", Color.white);
            material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
            material.SetFloat("_BumpScale", 1f);
            material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(metallicPath));
            material.SetFloat("_GlossMapScale", 1f);
            material.EnableKeyword("_METALLICGLOSSMAP");
            AssetDatabase.CreateAsset(material, matPath);
            // SaveAssets は使わない（無関係なアセットまで書き出してしまう）
            AssetDatabase.SaveAssetIfDirty(material);
            // 保存で読み込み直されることがあるので、アセットとして読み直したものを返す（2 回目以降に返すものと同じにする）
            var saved = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            return saved != null ? saved : material;
        }

        /// <summary>
        /// 同梱のテクスチャ（Connectors フォルダーの PNG）を作り直す。開発用で、帯や面の絵を足したときに呼ぶ。
        /// マテリアルと .meta はそのまま残るので、参照は切れない。
        /// </summary>
        public static void RegenerateBundledTextures()
        {
            // 同梱するのは胴が黒の 4 色だけ。ほかの色は使ったときに Assets 側へ作る
            folder = CablePaths.ConnectorFolder;
            bool first = true;
            foreach (CableConnectorColor color in System.Enum.GetValues(typeof(CableConnectorColor)))
            {
                Texel[] texels = BuildTexels(color, CableColor.Black);
                if (first)
                {
                    WriteNormal(texels);
                    WriteMetallic(texels);
                    first = false;
                }
                WriteAlbedo(texels, color, CableColor.Black);
            }
        }

        // ---- パス ----

        // 作るときの書き込み先。GetStandardMaterial と RegenerateBundledTextures が入れる
        private static string folder;

        private static string TexturePath(string name)
        {
            return folder + "/" + name + ".png";
        }

        /// <summary>同梱のテクスチャがあればそのパス、無ければ書き込み先のパス</summary>
        private static string BundledOr(string name)
        {
            string bundled = CablePaths.ConnectorFolder + "/" + name + ".png";
            return AssetDatabase.LoadAssetAtPath<Texture2D>(bundled) != null ? bundled : TexturePath(name);
        }

        private static string AlbedoPath(CableConnectorColor ring, CableColor body)
        {
            // 胴が黒なら前の版と同じ名前（Connector_Albedo_Red など）
            string suffix = body == CableColor.Black ? ring.ToString() : ring + "_" + body;
            return TexturePath("Connector_Albedo_" + suffix);
        }

        private static string MaterialPath(string inFolder, string baseName)
        {
            return inFolder + "/" + baseName + ".mat";
        }

        // ---- 数学の補助 ----

        private static float Frac(float x)
        {
            return x - Mathf.Floor(x);
        }

        private static float Smoothstep(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private static float Tri(float x)
        {
            return 1f - Mathf.Abs(2f * x - 1f);
        }

        /// <summary>スリットの内側度合い s（0〜1）。縁はなめらかにつなぐ。</summary>
        private static float SlitAmount(float u, float t)
        {
            if (t <= SLIT_MIN_T) return 0f;
            float s = 0f;
            for (int i = 0; i < SLIT_CENTERS.Length; i++)
            {
                float d = Mathf.Abs(Frac(u - SLIT_CENTERS[i] + 0.5f) - 0.5f);
                float a = 1f - Smoothstep(SLIT_HALF_WIDTH - SLIT_EDGE, SLIT_HALF_WIDTH, d);
                if (a > s) s = a;
            }
            return s;
        }

        // ---- 素材の値 ----

        private static Texel Make(int region, float h, Color albedo, float metallic, float smooth, float strength)
        {
            albedo.a = 1f;
            Texel t;
            t.region = region;
            t.h = h;
            t.albedo = albedo;
            t.metallic = metallic;
            t.smooth = smooth;
            t.strength = strength;
            return t;
        }

        // 胴（樹脂）とブーツ（ゴム）の色。BuildTexels が胴の色から入れる
        private static Color plasticAlbedo = PLASTIC_ALBEDO;
        private static Color rubberAlbedo = RUBBER_ALBEDO;

        private static Texel Plastic(int region, float strength)
        {
            return Make(region, 1f, plasticAlbedo, 0f, 0.35f, strength);
        }

        private static Texel Nickel(int region, float strength)
        {
            return Make(region, 1f, NICKEL_ALBEDO, 1f, 0.78f, strength);
        }

        private static Texel WhiteResin(int region, float strength)
        {
            return Make(region, 1f, WHITE_RESIN_ALBEDO, 0f, 0.4f, strength);
        }

        private static Texel Hole(int region, float strength)
        {
            return Make(region, 0f, HOLE_ALBEDO, 0f, 0.1f, strength);
        }

        /// <summary>a から b へ k（0〜1）で補間する。領域と強さは a のものを使う。</summary>
        private static Texel Blend(Texel a, Texel b, float k)
        {
            return Make(
                a.region,
                Mathf.Lerp(a.h, b.h, k),
                Color.Lerp(a.albedo, b.albedo, k),
                Mathf.Lerp(a.metallic, b.metallic, k),
                Mathf.Lerp(a.smooth, b.smooth, k),
                a.strength);
        }

        /// <summary>符号付き距離 sd（負が内側）から、縁をなめらかにした内側度合い（0〜1）を返す。</summary>
        private static float InsideAmount(float sd)
        {
            return 1f - Smoothstep(-HOLE_EDGE * 0.5f, HOLE_EDGE * 0.5f, sd);
        }

        private static float CircleSd(float fx, float fy, float cx, float cy, float radius)
        {
            float dx = fx - cx;
            float dy = fy - cy;
            return Mathf.Sqrt(dx * dx + dy * dy) - radius;
        }

        private static float BoxSd(float fx, float fy, float cx, float cy, float halfW, float halfH)
        {
            return Mathf.Max(Mathf.Abs(fx - cx) - halfW, Mathf.Abs(fy - cy) - halfH);
        }

        // ---- 画素の計算 ----

        private static Color RingColor(CableConnectorColor color)
        {
            switch (color)
            {
                case CableConnectorColor.Red: return new Color(0.75f, 0.05f, 0.05f, 1f);
                case CableConnectorColor.White: return new Color(0.90f, 0.90f, 0.88f, 1f);
                case CableConnectorColor.Yellow: return new Color(0.90f, 0.72f, 0.05f, 1f);
                default: return new Color(0.03f, 0.03f, 0.03f, 1f);
            }
        }

        private static Texel[] BuildTexels(CableConnectorColor color, CableColor body)
        {
            Color ring = RingColor(color);
            // 黒は前の版と同じ値（同梱のテクスチャを作り直しても変わらない）。ほかはケーブルと同じ色にそろえる
            plasticAlbedo = body == CableColor.Black ? PLASTIC_ALBEDO : CableAlbedo(body);
            rubberAlbedo = body == CableColor.Black ? RUBBER_ALBEDO : CableAlbedo(body);
            var texels = new Texel[WIDTH * HEIGHT];
            for (int y = 0; y < HEIGHT; y++)
            {
                float v = (y + 0.5f) / HEIGHT;
                for (int x = 0; x < WIDTH; x++)
                {
                    float u = (x + 0.5f) / WIDTH;
                    texels[y * WIDTH + x] = Evaluate(u, v, ring);
                }
            }
            return texels;
        }

        private static Texel Evaluate(float u, float v, Color ring)
        {
            if (v < FILL_LOW_MAX)
            {
                if (v >= FILL_LOW_MIN)
                {
                    return v < EXTRA_BAND_SPLIT ? Hole(REGION_BAND_HOLE, 0f) : WhiteResin(REGION_BAND_WHITE, 0f);
                }
                return EvaluateBand(u, v, ring);
            }
            if (v < CELL_V_MAX) return EvaluateCell(u, v);
            return EvaluateSmallCell(u, v);
        }

        /// <summary>いちばん上の細い帯に並べた、小さな面の絵</summary>
        private static Texel EvaluateSmallCell(float u, float v)
        {
            int cell = (int)(u / SMALL_CELL_WIDTH);
            if (cell < 0 || cell >= SMALL_CELL_COUNT) return Plastic(REGION_FILL_HIGH, 0f);
            int region = REGION_SMALL_CELL_BASE + cell;
            // 面に貼られる範囲が -1〜1 になる座標
            float fx = (u - (cell + 0.5f) * SMALL_CELL_WIDTH) / (SMALL_CELL_WIDTH * 0.5f) / SMALL_CELL_USED_X;
            float fy = (v - SMALL_CELL_V_CENTER) / SMALL_CELL_V_HALF / SMALL_CELL_USED_Y;

            switch (cell)
            {
                case 0:
                    {
                        // HDMI の先：ニッケルの殻の内側は暗い空洞で、上と下の壁に金の接点が並ぶ（中央の板は機材側にある）
                        if (Mathf.Abs(fx) > 0.93f || Mathf.Abs(fy) > 0.66f) return Nickel(region, CELL_STRENGTH);
                        Texel hole = Hole(region, CELL_STRENGTH);
                        Texel gold = Make(region, 1f, GOLD_ALBEDO, 1f, 0.82f, CELL_STRENGTH);
                        float sd = Mathf.Min(BoxSd(fx, fy, 0f, 0.52f, 0.80f, 0.07f), BoxSd(fx, fy, 0f, -0.52f, 0.70f, 0.07f));
                        return Blend(hole, gold, InsideAmount(sd));
                    }
                case 1:
                    {
                        // LAN (RJ45) の先：白っぽい樹脂に、下寄り（爪の反対側）の金の接点 8 本
                        Texel tex = WhiteResin(region, CELL_STRENGTH);
                        Texel gold = Make(region, 1f, GOLD_ALBEDO, 1f, 0.82f, CELL_STRENGTH);
                        float sd = float.MaxValue;
                        for (int i = 0; i < 8; i++)
                        {
                            sd = Mathf.Min(sd, BoxSd(fx, fy, -0.7f + 0.2f * i, -0.45f, 0.045f, 0.40f));
                        }
                        return Blend(tex, gold, InsideAmount(sd));
                    }
                case 2:
                    {
                        // USB Type-C の先：ニッケルの殻の内側は暗い空洞（中央の板は機材側にある）
                        if (Mathf.Abs(fx) > 0.93f || Mathf.Abs(fy) > 0.62f) return Nickel(region, CELL_STRENGTH);
                        return Hole(region, CELL_STRENGTH);
                    }
                case 3: return EvaluateVgaCell(fx, fy, region);
                case 4: return EvaluateDSub25Cell(fx, fy, region);
                case 5: return EvaluateDviCell(fx, fy, region);
                case 6: return EvaluateCentronicsCell(fx, fy, region);
                default: return Plastic(REGION_FILL_HIGH, 0f);
            }
        }

        // ---- D-sub 系の先の面（実寸 mm で形を決める。fx、fy は殻の外形の範囲が -1〜1） ----

        // 殻の縁（内側へ向かう幅 mm）
        private const float SHELL_RIM_MM = 0.5f;

        /// <summary>
        /// 台形の殻の縁と外側なら true。台形は上が広く、y に応じて half 幅が下の値から上の値へ直線で変わる。
        /// chamferMm が 0 より大きいときは、下の左右の角を斜めに落とす（DVI-D）。
        /// </summary>
        private static bool IsShellRim(float xMm, float yMm, float halfTopMm, float halfBottomMm, float halfHeightMm, float chamferMm)
        {
            float t = (yMm + halfHeightMm) / (2f * halfHeightMm);
            float half = Mathf.Lerp(halfBottomMm, halfTopMm, t);
            // 斜めの辺までの距離は、横の差に傾きを掛けて近似する
            float slope = 2f * halfHeightMm;
            float cos = slope / Mathf.Sqrt(slope * slope + (halfTopMm - halfBottomMm) * (halfTopMm - halfBottomMm));
            float sd = Mathf.Max((Mathf.Abs(xMm) - half) * cos, Mathf.Abs(yMm) - halfHeightMm);
            if (chamferMm > 0f && yMm < 0f)
            {
                float diagonal = ((Mathf.Abs(xMm) - halfBottomMm) + (-yMm - halfHeightMm) + chamferMm) * 0.70710678f;
                sd = Mathf.Max(sd, diagonal);
            }
            return sd > -SHELL_RIM_MM;
        }

        private static Texel GoldTexel(int region)
        {
            return Make(region, 1f, GOLD_ALBEDO, 1f, 0.82f, CELL_STRENGTH);
        }

        /// <summary>VGA（D-sub 15 ピン）：暗い穴に、金のピンが 3 列 × 5 本</summary>
        private static Texel EvaluateVgaCell(float fx, float fy, int region)
        {
            const float TOP = 8.1f, BOTTOM = 6.8f, HEIGHT = 3.9f;
            float x = fx * TOP;
            float y = fy * HEIGHT;
            if (IsShellRim(x, y, TOP, BOTTOM, HEIGHT, 0f)) return Nickel(region, CELL_STRENGTH);
            float sd = float.MaxValue;
            for (int i = 0; i < 5; i++)
            {
                float edge = -4.58f + 2.29f * i;
                sd = Mathf.Min(sd, CircleSd(x, y, edge, 1.98f, 0.5f));
                sd = Mathf.Min(sd, CircleSd(x, y, edge, -1.98f, 0.5f));
                // 真ん中の列は半ピッチずらす
                sd = Mathf.Min(sd, CircleSd(x, y, -5.72f + 2.29f * i, 0f, 0.5f));
            }
            return Blend(Hole(region, CELL_STRENGTH), GoldTexel(region), InsideAmount(sd / HEIGHT));
        }

        /// <summary>D-sub 25 ピン：暗い穴に、金のピンが上の列 13 本・下の列 12 本</summary>
        private static Texel EvaluateDSub25Cell(float fx, float fy, int region)
        {
            const float TOP = 19.2f, BOTTOM = 17.8f, HEIGHT = 3.9f, PITCH = 2.77f;
            float x = fx * TOP;
            float y = fy * HEIGHT;
            if (IsShellRim(x, y, TOP, BOTTOM, HEIGHT, 0f)) return Nickel(region, CELL_STRENGTH);
            float sd = float.MaxValue;
            for (int i = 0; i < 13; i++) sd = Mathf.Min(sd, CircleSd(x, y, (i - 6f) * PITCH, 1.42f, 0.5f));
            for (int i = 0; i < 12; i++) sd = Mathf.Min(sd, CircleSd(x, y, (i - 5.5f) * PITCH, -1.42f, 0.5f));
            return Blend(Hole(region, CELL_STRENGTH), GoldTexel(region), InsideAmount(sd / HEIGHT));
        }

        /// <summary>DVI-D：暗い樹脂に、金の四角いピンが 3 列 × 8 本。左に平たい刃</summary>
        private static Texel EvaluateDviCell(float fx, float fy, int region)
        {
            const float HALF_WIDTH = 13.0f, HEIGHT = 4.2f, PITCH = 1.905f;
            float x = fx * HALF_WIDTH;
            float y = fy * HEIGHT;
            if (IsShellRim(x, y, HALF_WIDTH, HALF_WIDTH, HEIGHT, 2.0f)) return Nickel(region, CELL_STRENGTH);
            float sd = BoxSd(x, y, -9.5f, 0f, 2.2f, 0.4f);
            for (int row = 0; row < 3; row++)
            {
                for (int i = 0; i < 8; i++)
                {
                    sd = Mathf.Min(sd, BoxSd(x, y, 2.5f + (i - 3.5f) * PITCH, (row - 1f) * PITCH, 0.4f, 0.4f));
                }
            }
            return Blend(Hole(region, CELL_STRENGTH), GoldTexel(region), InsideAmount(sd / HEIGHT));
        }

        /// <summary>セントロニクス 36 ピン：暗い穴の中央に白い樹脂の舌。舌の上下の縁に金の接点が 18 本ずつ</summary>
        private static Texel EvaluateCentronicsCell(float fx, float fy, int region)
        {
            const float TOP = 26.2f, BOTTOM = 24.5f, HEIGHT = 5.2f, PITCH = 2.16f;
            const float TONGUE_HALF_WIDTH = 21f, TONGUE_HALF_HEIGHT = 1.3f;
            float x = fx * TOP;
            float y = fy * HEIGHT;
            if (IsShellRim(x, y, TOP, BOTTOM, HEIGHT, 0f)) return Nickel(region, CELL_STRENGTH);
            Texel tex = Blend(Hole(region, CELL_STRENGTH), WhiteResin(region, CELL_STRENGTH),
                InsideAmount(BoxSd(x, y, 0f, 0f, TONGUE_HALF_WIDTH, TONGUE_HALF_HEIGHT) / HEIGHT));
            // 接点は舌の縁から内側へ（高さ 0.5mm）
            float contactY = TONGUE_HALF_HEIGHT - 0.25f;
            float sd = float.MaxValue;
            for (int i = 0; i < 18; i++)
            {
                float cx = (i - 8.5f) * PITCH;
                sd = Mathf.Min(sd, BoxSd(x, y, cx, contactY, 0.5f, 0.25f));
                sd = Mathf.Min(sd, BoxSd(x, y, cx, -contactY, 0.5f, 0.25f));
            }
            return Blend(tex, GoldTexel(region), InsideAmount(sd / HEIGHT));
        }

        private static Texel EvaluateBand(float u, float v, Color ring)
        {
            int band = 0;
            for (int i = BAND_COUNT - 1; i > 0; i--)
            {
                if (v >= BAND_MIN[i]) { band = i; break; }
            }
            float t = (v - BAND_MIN[band]) / (BAND_MAX[band] - BAND_MIN[band]);
            float strength = BAND_STRENGTH[band];

            switch (band)
            {
                case BAND_KNURL:
                    {
                        float h = 1f;
                        if (t >= 0.04f && t <= 0.96f)
                        {
                            float a = Frac(20f * u + 14f * t);
                            float b = Frac(20f * u - 14f * t);
                            h = Smoothstep(0f, 0.6f, Mathf.Min(Tri(a), Tri(b)));
                        }
                        float k = Mathf.Lerp(0.7f, 1f, h);
                        var c = new Color(KNURL_ALBEDO.r * k, KNURL_ALBEDO.g * k, KNURL_ALBEDO.b * k, 1f);
                        return Make(band, h, c, 1f, Mathf.Lerp(0.5f, 0.75f, h), strength);
                    }
                case BAND_GROOVE:
                    return Make(band, 0.5f + 0.5f * Mathf.Cos(2f * Mathf.PI * 4f * t), GROOVE_ALBEDO, 1f, 0.55f, strength);
                case BAND_RING:
                    return Make(band, 1f, ring, 0f, 0.5f, strength);
                case BAND_GOLD:
                    return Make(band, 1f, GOLD_ALBEDO, 1f, 0.82f, strength);
                case BAND_GOLD_SLIT:
                    {
                        float s = SlitAmount(u, t);
                        return Make(band, 1f - s, Color.Lerp(GOLD_ALBEDO, SLIT_ALBEDO, s),
                            Mathf.Lerp(1f, 0f, s), Mathf.Lerp(0.8f, 0.2f, s), strength);
                    }
                case BAND_NICKEL:
                    return Nickel(band, strength);
                case BAND_PLASTIC:
                    return Plastic(band, strength);
                case BAND_RUBBER:
                    {
                        float h = 0.5f + 0.5f * Mathf.Cos(2f * Mathf.PI * 5f * t);
                        float k = Mathf.Lerp(0.6f, 1f, h);
                        var c = new Color(rubberAlbedo.r * k, rubberAlbedo.g * k, rubberAlbedo.b * k, 1f);
                        return Make(band, h, c, 0f, 0.25f, strength);
                    }
                case BAND_BRASS:
                    return Make(band, 1f, BRASS_ALBEDO, 1f, 0.7f, strength);
                default:
                    {
                        float h = 0.5f + 0.5f * Mathf.Cos(2f * Mathf.PI * 24f * u);
                        float k = Mathf.Lerp(0.6f, 1f, h);
                        var c = new Color(rubberAlbedo.r * k, rubberAlbedo.g * k, rubberAlbedo.b * k, 1f);
                        return Make(band, h, c, 0f, 0.25f, strength);
                    }
            }
        }

        private static Texel EvaluateCell(float u, float v)
        {
            int cell = Mathf.Clamp((int)(u / CELL_WIDTH), 0, 3);
            int region = REGION_CELL_BASE + cell;
            float fx = (u - (cell * CELL_WIDTH + CELL_WIDTH * 0.5f)) / 0.125f;
            float fy = (v - CELL_V_CENTER) / CELL_V_HALF;

            switch (cell)
            {
                case 0:
                    {
                        // XLR メスの面：外周はニッケルの筒、内側は黒い樹脂に穴 3 つ
                        float r = Mathf.Sqrt(fx * fx + fy * fy);
                        if (r > 0.9f) return Nickel(region, CELL_STRENGTH);
                        Texel tex = Plastic(region, CELL_STRENGTH);
                        Texel hole = Hole(region, CELL_STRENGTH);
                        float sd = Mathf.Min(CircleSd(fx, fy, -0.34f, 0.20f, 0.15f),
                            Mathf.Min(CircleSd(fx, fy, 0.34f, 0.20f, 0.15f), CircleSd(fx, fy, 0f, -0.38f, 0.15f)));
                        return Blend(tex, hole, InsideAmount(sd));
                    }
                case 1:
                    {
                        // IEC C13 の面：黒い樹脂にスロット 3 つ
                        Texel tex = Plastic(region, CELL_STRENGTH);
                        Texel hole = Hole(region, CELL_STRENGTH);
                        float sd = Mathf.Min(BoxSd(fx, fy, -0.5f, -0.2f, 0.07f, 0.30f),
                            Mathf.Min(BoxSd(fx, fy, 0.5f, -0.2f, 0.07f, 0.30f), BoxSd(fx, fy, 0f, 0.35f, 0.07f, 0.30f)));
                        return Blend(tex, hole, InsideAmount(sd));
                    }
                case 2:
                    {
                        // USB-A の先：ニッケルの殻、内側は暗い穴で、下寄りに白い樹脂の舌
                        if (Mathf.Abs(fx) > 0.92f || Mathf.Abs(fy) > 0.80f) return Nickel(region, CELL_STRENGTH);
                        Texel hole = Hole(region, CELL_STRENGTH);
                        Texel tongue = WhiteResin(region, CELL_STRENGTH);
                        float sd = BoxSd(fx, fy, 0f, -0.40f, 0.88f, 0.35f);
                        return Blend(hole, tongue, InsideAmount(sd));
                    }
                default:
                    {
                        // USB-B の先：ニッケルの殻、内側は暗い穴で、中央に白い樹脂
                        if (Mathf.Abs(fx) > 0.85f || Mathf.Abs(fy) > 0.85f) return Nickel(region, CELL_STRENGTH);
                        Texel hole = Hole(region, CELL_STRENGTH);
                        Texel tongue = WhiteResin(region, CELL_STRENGTH);
                        float sd = BoxSd(fx, fy, 0f, 0f, 0.45f, 0.40f);
                        return Blend(hole, tongue, InsideAmount(sd));
                    }
            }
        }

        // ---- テクスチャの書き出し ----

        private static void WriteNormal(Texel[] texels)
        {
            var pixels = new Color[WIDTH * HEIGHT];
            for (int y = 0; y < HEIGHT; y++)
            {
                for (int x = 0; x < WIDTH; x++)
                {
                    int i = y * WIDTH + x;
                    Texel self = texels[i];
                    // 差分は同じ領域の中だけで取る（隣が別の領域なら自分の値を使う）
                    int xl = (x - 1 + WIDTH) % WIDTH;
                    int xr = (x + 1) % WIDTH;
                    int yd = y > 0 ? y - 1 : y;
                    int yu = y < HEIGHT - 1 ? y + 1 : y;
                    float hl = SameOrSelf(texels[y * WIDTH + xl], self);
                    float hr = SameOrSelf(texels[y * WIDTH + xr], self);
                    float hd = SameOrSelf(texels[yd * WIDTH + x], self);
                    float hu = SameOrSelf(texels[yu * WIDTH + x], self);
                    float dx = (hr - hl) * 0.5f;
                    float dy = (hu - hd) * 0.5f;
                    var n = new Vector3(-dx * self.strength, -dy * self.strength, 1f).normalized;
                    pixels[i] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }
            WriteTexture(TexturePath(NORMAL_NAME), pixels, true, importer =>
            {
                importer.textureType = TextureImporterType.NormalMap;
            });
        }

        private static float SameOrSelf(Texel neighbor, Texel self)
        {
            return neighbor.region == self.region ? neighbor.h : self.h;
        }

        private static void WriteMetallic(Texel[] texels)
        {
            var pixels = new Color[WIDTH * HEIGHT];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = new Color(texels[i].metallic, 0f, 0f, texels[i].smooth);
            }
            WriteTexture(TexturePath(METALLIC_NAME), pixels, true, importer =>
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = false;
            });
        }

        private static void WriteAlbedo(Texel[] texels, CableConnectorColor color, CableColor body)
        {
            var pixels = new Color[WIDTH * HEIGHT];
            for (int i = 0; i < pixels.Length; i++)
            {
                Color c = texels[i].albedo;
                c.a = 1f;
                pixels[i] = c;
            }
            WriteTexture(AlbedoPath(color, body), pixels, false, importer =>
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
            });
        }

        /// <summary>PNG として書き出して取り込み、共通の importer 設定と個別の設定を適用する。</summary>
        private static void WriteTexture(string assetPath, Color[] pixels, bool linear, System.Action<TextureImporter> configure)
        {
            var tex = new Texture2D(WIDTH, HEIGHT, TextureFormat.RGBA32, false, linear);
            tex.SetPixels(pixels);
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);

            File.WriteAllBytes(Path.GetFullPath(assetPath), png);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;
            importer.mipmapEnabled = true;
            importer.wrapModeU = TextureWrapMode.Repeat;
            importer.wrapModeV = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.maxTextureSize = 512;
            if (configure != null) configure(importer);
            importer.SaveAndReimport();
        }
    }
}
#endif
