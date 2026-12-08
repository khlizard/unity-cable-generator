#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TokageWorks
{
    /// <summary>
    /// 紹介動画を撮るためのシーン（机、機材に見立てた箱、床の電源タップ、照明スタンド）を作る。
    /// Unity 標準の形だけで作るので、何度作り直しても同じものができる。
    /// </summary>
    public static class DemoSceneBuilder
    {
        public const string FOLDER = "Assets/CableGeneratorDev/Demo";
        public const string SCENE_PATH = FOLDER + "/CableDemo.unity";
        private const string MATERIAL_FOLDER = FOLDER + "/Materials";

        // 機材の名前（演出スクリプトが探す）
        public const string MIXER = "Mixer";
        public const string PLAYER = "Player";
        public const string STRIP = "PowerStrip";
        // つなぐ先の名前
        public const string PORT_PLAYER_OUT = "Port_Player_RCA_Out";
        public const string PORT_MIXER_IN = "Port_Mixer_RCA_In";
        public const string PORT_MIXER_POWER = "Port_Mixer_Power_Inlet";
        public const string PORT_STRIP = "Port_Strip_Outlet1";

        // 照明スタンド（巻きつけのカットだけで使う。ほかのカットに映らないよう、シーンでは非表示にしてある）
        public const string STAND = "LightStand";
        public const string STAND_POLE = "Stand_Pole";
        public const string STAND_LEG = "Stand_Leg_0";
        // スタンドの足元の中心、脚の付け根の高さ、脚の長さ（水平方向）
        public static readonly Vector3 STAND_POSITION = new Vector3(1.75f, 0f, 0.55f);
        public const float STAND_HUB_HEIGHT = 0.45f;
        public const float STAND_LEG_REACH = 0.5f;
        private const float STAND_POLE_RADIUS = 0.0175f;
        private const float STAND_LEG_RADIUS = 0.011f;
        // 灯体の背面の、電源の差し込み口
        public static readonly Vector3 STAND_INLET = STAND_POSITION + new Vector3(0.06f, 1.75f, 0.07f);

        /// <summary>巻きつける脚（電源タップのほうへ伸びる脚）の、付け根と先</summary>
        public static void GetStandLeg(out Vector3 hub, out Vector3 foot)
        {
            hub = STAND_POSITION + Vector3.up * STAND_HUB_HEIGHT;
            foot = STAND_POSITION + StandLegDirection(0) * STAND_LEG_REACH + Vector3.up * STAND_LEG_RADIUS;
        }

        private static Vector3 StandLegDirection(int index)
        {
            // 1 本目は、床の電源タップのほうへ向ける
            Vector3 first = new Vector3(0.45f - STAND_POSITION.x, 0f, 0.95f - STAND_POSITION.z).normalized;
            return Quaternion.Euler(0f, 120f * index, 0f) * first;
        }

        [MenuItem("Tools/TokageWorks/Demo/デモ用シーンを作り直す")]
        public static void Build()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Material floor = GetMaterial("Demo_Floor", new Color(0.36f, 0.37f, 0.38f), 0.25f, 0f);
            Material wall = GetMaterial("Demo_Wall", new Color(0.62f, 0.62f, 0.60f), 0.1f, 0f);
            Material wood = GetMaterial("Demo_Wood", new Color(0.45f, 0.31f, 0.20f), 0.35f, 0f);
            Material leg = GetMaterial("Demo_Leg", new Color(0.12f, 0.12f, 0.13f), 0.5f, 0.6f);
            Material gearDark = GetMaterial("Demo_GearDark", new Color(0.16f, 0.17f, 0.19f), 0.45f, 0.2f);
            Material gearSilver = GetMaterial("Demo_GearSilver", new Color(0.62f, 0.63f, 0.65f), 0.6f, 0.7f);
            Material panel = GetMaterial("Demo_Panel", new Color(0.07f, 0.07f, 0.08f), 0.3f, 0.1f);
            Material jack = GetMaterial("Demo_Jack", new Color(0.75f, 0.68f, 0.35f), 0.7f, 1f);
            Material white = GetMaterial("Demo_White", new Color(0.86f, 0.86f, 0.84f), 0.4f, 0f);
            Material accent = GetMaterial("Demo_Accent", new Color(0.85f, 0.35f, 0.12f), 0.5f, 0f);

            // 環境
            var environment = new GameObject("Environment");
            Box("Floor", new Vector3(0f, -0.05f, 0f), new Vector3(30f, 0.1f, 30f), floor, environment.transform);
            Box("Wall", new Vector3(0f, 4f, -1.6f), new Vector3(30f, 8f, 0.1f), wall, environment.transform);

            var lightObject = new GameObject("Light");
            lightObject.transform.SetParent(environment.transform, false);
            // 向きだけが効く。アイコンが画面に入らないよう、カメラの後ろに置く
            lightObject.transform.position = new Vector3(0f, 6f, 12f);
            lightObject.transform.rotation = Quaternion.Euler(48f, 160f, 0f);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.color = new Color(1f, 0.97f, 0.92f);
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.7f;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.50f, 0.52f, 0.56f);
            RenderSettings.ambientEquatorColor = new Color(0.36f, 0.36f, 0.37f);
            RenderSettings.ambientGroundColor = new Color(0.20f, 0.19f, 0.18f);

            // 机（天板の上面は高さ 0.74 m）
            var desk = new GameObject("Desk");
            Box("Top", new Vector3(0f, 0.72f, 0f), new Vector3(1.6f, 0.04f, 0.7f), wood, desk.transform);
            Box("Leg_FL", new Vector3(-0.74f, 0.35f, -0.29f), new Vector3(0.05f, 0.70f, 0.05f), leg, desk.transform);
            Box("Leg_FR", new Vector3(0.74f, 0.35f, -0.29f), new Vector3(0.05f, 0.70f, 0.05f), leg, desk.transform);
            Box("Leg_BL", new Vector3(-0.74f, 0.35f, 0.29f), new Vector3(0.05f, 0.70f, 0.05f), leg, desk.transform);
            Box("Leg_BR", new Vector3(0.74f, 0.35f, 0.29f), new Vector3(0.05f, 0.70f, 0.05f), leg, desk.transform);

            // 機材。背面（+Z 側）をカメラに向ける
            GameObject mixer = Box(MIXER, new Vector3(-0.36f, 0.79f, -0.04f), new Vector3(0.34f, 0.10f, 0.34f), gearDark, null);
            Decor("RearPanel", mixer, new Vector3(-0.36f, 0.79f, 0.1305f), new Vector3(0.30f, 0.07f, 0.002f), panel);
            Decor("Fader", mixer, new Vector3(-0.36f, 0.845f, -0.06f), new Vector3(0.22f, 0.012f, 0.03f), gearSilver);
            Jack(mixer, new Vector3(-0.44f, 0.795f, 0.13f), jack);
            Jack(mixer, new Vector3(-0.41f, 0.795f, 0.13f), jack);
            Jack(mixer, new Vector3(-0.26f, 0.785f, 0.13f), white);
            Port(PORT_MIXER_IN, mixer, new Vector3(-0.44f, 0.795f, 0.13f), Quaternion.identity);
            Port(PORT_MIXER_POWER, mixer, new Vector3(-0.26f, 0.785f, 0.13f), Quaternion.identity);
            Port("Port_Mixer_RCA_In2", mixer, new Vector3(-0.41f, 0.795f, 0.13f), Quaternion.identity);

            GameObject player = Box(PLAYER, new Vector3(0.34f, 0.80f, -0.04f), new Vector3(0.42f, 0.12f, 0.34f), gearSilver, null);
            Decor("RearPanel", player, new Vector3(0.34f, 0.80f, 0.1305f), new Vector3(0.38f, 0.09f, 0.002f), panel);
            Decor("Platter", player, new Vector3(0.34f, 0.865f, -0.04f), new Vector3(0.26f, 0.012f, 0.26f), gearDark);
            Jack(player, new Vector3(0.46f, 0.805f, 0.13f), jack);
            Jack(player, new Vector3(0.43f, 0.805f, 0.13f), jack);
            Port(PORT_PLAYER_OUT, player, new Vector3(0.46f, 0.805f, 0.13f), Quaternion.identity);
            Port("Port_Player_RCA_Out2", player, new Vector3(0.43f, 0.805f, 0.13f), Quaternion.identity);

            // 床の電源タップ（差し込み口は上向き）
            GameObject strip = Box(STRIP, new Vector3(0.45f, 0.02f, 0.95f), new Vector3(0.32f, 0.04f, 0.07f), white, null);
            for (int i = 0; i < 4; i++)
            {
                Decor("Outlet_" + i, strip, new Vector3(0.34f + i * 0.07f, 0.0405f, 0.95f), new Vector3(0.035f, 0.002f, 0.03f), panel);
            }
            Decor("Switch", strip, new Vector3(0.585f, 0.042f, 0.95f), new Vector3(0.02f, 0.006f, 0.03f), accent);
            Port(PORT_STRIP, strip, new Vector3(0.34f, 0.04f, 0.95f), Quaternion.Euler(-90f, 0f, 0f));
            // 残りの差し込み口にも目印を置く（どこをクリックしても、つなぐ先に入るように）
            for (int i = 1; i < 4; i++)
            {
                Port("Port_Strip_Outlet" + (i + 1), strip, new Vector3(0.34f + i * 0.07f, 0.04f, 0.95f), Quaternion.Euler(-90f, 0f, 0f));
            }

            // 飾り（スピーカーに見立てた箱）
            GameObject speaker = Box("Speaker", new Vector3(1.25f, 0.30f, -0.2f), new Vector3(0.36f, 0.60f, 0.34f), gearDark, null);
            Decor("Grille", speaker, new Vector3(1.25f, 0.30f, -0.029f), new Vector3(0.30f, 0.52f, 0.002f), panel);

            // 照明スタンド（支柱と脚 3 本、上に灯体）。支柱と脚は、黒いケーブルが見えるよう銀色にする
            var stand = new GameObject(STAND);
            Vector3 hub, foot;
            GetStandLeg(out hub, out foot);
            Rod(STAND_POLE, STAND_POSITION + Vector3.up * 0.03f, STAND_POSITION + Vector3.up * 1.70f, STAND_POLE_RADIUS, gearSilver, stand.transform, true);
            for (int i = 0; i < 3; i++)
            {
                Vector3 tip = STAND_POSITION + StandLegDirection(i) * STAND_LEG_REACH + Vector3.up * STAND_LEG_RADIUS;
                Rod("Stand_Leg_" + i, hub, tip, STAND_LEG_RADIUS, gearSilver, stand.transform, true);
            }
            Rod("Hub", hub - Vector3.up * 0.025f, hub + Vector3.up * 0.025f, 0.028f, gearDark, stand.transform, false);
            Rod("Collar", STAND_POSITION + Vector3.up * 1.62f, STAND_POSITION + Vector3.up * 1.70f, 0.024f, gearDark, stand.transform, false);
            Rod("Foot", STAND_POSITION, STAND_POSITION + Vector3.up * 0.04f, 0.022f, gearDark, stand.transform, false);
            GameObject head = Box("Stand_Light", STAND_POSITION + new Vector3(0f, 1.78f, 0f), new Vector3(0.24f, 0.16f, 0.14f), gearDark, stand.transform);
            Decor("Inlet", head, STAND_INLET + new Vector3(0f, 0f, 0.0005f), new Vector3(0.03f, 0.025f, 0.002f), white);
            Port("Port_Light_Inlet", head, STAND_INLET, Quaternion.identity);
            Decor("Lens", head, STAND_POSITION + new Vector3(0f, 1.78f, -0.0705f), new Vector3(0.20f, 0.12f, 0.002f), white);
            stand.SetActive(false);

            EditorSceneManager.SaveScene(scene, SCENE_PATH);
            AssetDatabase.Refresh();
            Debug.Log("デモ用シーンを作りました: " + SCENE_PATH);
        }

        // ---------- 部品 ----------

        private static GameObject Box(string name, Vector3 position, Vector3 size, Material material, Transform parent)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = position;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            go.isStatic = false;
            if (parent != null) go.transform.SetParent(parent, true);
            return go;
        }

        /// <summary>2 点を結ぶ丸棒。collide が false なら見た目だけ</summary>
        private static void Rod(string name, Vector3 from, Vector3 to, float radius, Material material, Transform parent, bool collide)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            if (!collide) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.position = (from + to) * 0.5f;
            go.transform.rotation = Quaternion.FromToRotation(Vector3.up, to - from);
            go.transform.localScale = new Vector3(radius * 2f, (to - from).magnitude * 0.5f, radius * 2f);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            go.transform.SetParent(parent, true);
        }

        /// <summary>見た目だけの部品。クリックが機材の本体に当たるよう、Collider は外す</summary>
        private static void Decor(string name, GameObject parent, Vector3 position, Vector3 size, Material material)
        {
            GameObject go = Box(name, position, size, material, null);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent.transform, true);
        }

        /// <summary>背面の差し込み口（見た目だけ）</summary>
        private static void Jack(GameObject parent, Vector3 position, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "Jack";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(0.014f, 0.003f, 0.014f);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            go.transform.SetParent(parent.transform, true);
        }

        /// <summary>つなぐ先（位置＝面に当たる点、+Z＝ケーブルが出ていく向き）</summary>
        private static void Port(string name, GameObject parent, Vector3 position, Quaternion rotation)
        {
            var go = new GameObject(name);
            go.transform.position = position;
            go.transform.rotation = rotation;
            go.transform.SetParent(parent.transform, true);
        }

        private static Material GetMaterial(string name, Color color, float smoothness, float metallic)
        {
            if (!AssetDatabase.IsValidFolder(MATERIAL_FOLDER)) AssetDatabase.CreateFolder(FOLDER, "Materials");
            string path = MATERIAL_FOLDER + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Standard"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.color = color;
            material.SetFloat("_Glossiness", smoothness);
            material.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }
    }
}
#endif
