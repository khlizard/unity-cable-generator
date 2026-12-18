#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TokageWorks
{
    /// <summary>
    /// 端子の絵を撮る開発用の道具（マニュアル・告知画像・形の見直し用）。配布物には入れない。
    /// 開いているシーンには触らず、プレビュー用のシーンに端子付きの短いケーブルを置いて、画像ファイルに描く。
    /// </summary>
    public static class CableConnectorShots
    {
        /// <summary>撮り方</summary>
        public class Shot
        {
            public int width = 800;
            public int height = 800;
            public float yaw = 40f;          // 0 = 先端を正面から、90 = 真横から
            public float pitch = 22f;        // 上から見下ろす角度
            public float zoom = 1f;          // 大きいほど端子が大きく写る
            public float roll = 0f;          // 端子の軸まわりの回転
            public float bend = 0.35f;       // ケーブルを奥へ曲げる量（負なら手前へ。yaw を負にして左右を逆に撮るときに使う）
            public Vector2 shift = Vector2.zero; // 端子の大きさを 1 として、絵の中での位置をずらす（右・上が正）
            public bool transparent = true;
            public Color background = new Color(0.27f, 0.28f, 0.29f, 1f);
            public CableConnectorColor color = CableConnectorColor.Red;
            public CableColor body = CableColor.Black;   // ケーブルと端子の胴の色
            public int superSample = 2;
            // カールにするとき：外径 (m)、1 巻きの長さ (m)、端子の根元のまっすぐな長さ (m)、線の半径 (m。0 なら種類ごとの太さ)
            public float coilOuterRadius = 0f;
            public float coilPitch = 0f;
            public float coilStraight = 0.05f;
            public float wireRadius = 0f;
            // L字の端子を、機材の面（+X へ挿す）に挿した形で撮る。ケーブルは回転（roll）で決まる向きへ出る
            public bool insertL = false;
        }

        private const float FIELD_OF_VIEW = 18f;
        private static Cubemap studio;

        // 明るさの調整（撮りながら変えられるよう、外から書ける）
        public static float KeyIntensity = 1.15f;
        public static float FillIntensity = 0.45f;
        public static float BackIntensity = 0.35f;
        public static float AmbientLevel = 0.30f;
        public static float ReflectionIntensity = 1f;
        public static float StudioBase = 1f;
        public static float StudioPanels = 1f;
        public static string LastInfo = "";

        /// <summary>映り込みの環境を作り直す（明るさを変えたあとに呼ぶ）</summary>
        public static void ResetStudio()
        {
            if (studio != null) Object.DestroyImmediate(studio);
            studio = null;
        }

        /// <summary>見直しや画像に使う、ケーブルの半径</summary>
        public static float CableRadius(CableConnectorType type)
        {
            switch (type)
            {
                case CableConnectorType.UsbA:
                case CableConnectorType.UsbB: return 0.0020f;
                case CableConnectorType.UsbC:
                case CableConnectorType.MiniPhone:
                case CableConnectorType.MiniPhoneL:
                case CableConnectorType.DcPlug:
                case CableConnectorType.DcPlugL:
                case CableConnectorType.AcAdapter: return 0.0018f;
                case CableConnectorType.AcPlug2P:
                case CableConnectorType.IecC13:
                case CableConnectorType.IecC14: return 0.0035f;
                case CableConnectorType.AcPlug2PE: return 0.0050f;
                case CableConnectorType.CType30A: return 0.0090f;
                case CableConnectorType.Speakon: return 0.0045f;
                case CableConnectorType.Rj45: return 0.0027f;
                case CableConnectorType.Rca: return 0.0025f;
                case CableConnectorType.Vga:
                case CableConnectorType.Dvi:
                case CableConnectorType.DSub25:
                case CableConnectorType.Centronics36: return 0.0036f;
                default: return 0.0030f;
            }
        }

        /// <summary>端子 1 つを画像ファイルに描く</summary>
        public static string Render(CableConnectorType type, string path, Shot shot)
        {
            Texture2D image = RenderTexture2D(type, shot);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(image);
            }
            return path;
        }

        /// <summary>いくつかの端子を、同じ撮り方で 1 枚に並べて描く（見直し用）</summary>
        public static string RenderSheet(CableConnectorType[] types, string path, Shot shot, int columns)
        {
            int rows = (types.Length + columns - 1) / columns;
            var sheet = new Texture2D(shot.width * columns, shot.height * rows, TextureFormat.RGBA32, false);
            bool transparent = shot.transparent;
            shot.transparent = false;
            try
            {
                var fill = new Color[sheet.width * sheet.height];
                for (int i = 0; i < fill.Length; i++) fill[i] = shot.background;
                sheet.SetPixels(fill);
                for (int i = 0; i < types.Length; i++)
                {
                    Texture2D image = RenderTexture2D(types[i], shot);
                    int column = i % columns;
                    int row = rows - 1 - i / columns;
                    sheet.SetPixels(column * shot.width, row * shot.height, shot.width, shot.height, image.GetPixels());
                    Object.DestroyImmediate(image);
                }
                sheet.Apply();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, sheet.EncodeToPNG());
            }
            finally
            {
                shot.transparent = transparent;
                Object.DestroyImmediate(sheet);
            }
            return path;
        }

        private static Texture2D RenderTexture2D(CableConnectorType type, Shot shot)
        {
            Scene scene = EditorSceneManager.NewPreviewScene();
            Mesh mesh = null;
            RenderTexture target = null;
            RenderTexture resolved = null;
            RenderTexture previous = RenderTexture.active;
            bool overridden = false;
            try
            {
                // 端子の先を +X に向けた短いケーブル。根元から先は、奥へゆるく曲げて画面の外へ逃がす
                float radius = shot.wireRadius > 0f ? shot.wireRadius : CableRadius(type);
                var points = new List<Vector3>();
                const int COUNT = 48;
                const float LENGTH = 0.9f;
                Vector3 insertAxis = Vector3.zero;
                if (shot.insertL && CableConnectorBuilder.IsLShaped(type))
                {
                    // 端点（機材の面）は原点、挿す向きは +X。角から出る向きへまっすぐ伸ばし、先は奥へ曲げる
                    insertAxis = Vector3.right;
                    float h = CableConnectorBuilder.GetSeatLength(type, 1f, radius);
                    Vector3 corner = -insertAxis * h;
                    Vector3 exit = CableConnectorBuilder.LExitDirection(insertAxis, shot.roll);
                    for (int i = 0; i <= COUNT; i++)
                    {
                        float t = 1f - (float)i / COUNT;
                        points.Add(corner + exit * (LENGTH * 0.6f * t) - insertAxis * (shot.bend * t * t));
                    }
                    points.Add(Vector3.zero);
                }
                else
                {
                    for (int i = 0; i <= COUNT; i++)
                    {
                        float t = 1f - (float)i / COUNT;
                        points.Add(new Vector3(-LENGTH * t, 0f, shot.bend * t * t));
                    }
                }
                var options = new CableMeshOptions
                {
                    radius = radius, radialSegments = 20, sampleSpacing = 0f, simplifyTolerance = 0f, capRings = 0,
                    startConnector = CableConnectorType.None, endConnector = type, connectorScale = 1f,
                    endConnectorRoll = shot.roll,
                    endInsertAxis = insertAxis,
                    coilRadius = shot.coilOuterRadius > radius ? shot.coilOuterRadius - radius : 0f,
                    coilPitch = shot.coilPitch, coilStraightLength = shot.coilStraight, coilPointsPerTurn = 6, coilRadialSegments = 8,
                };
                CableMeshStats stats;
                mesh = CableMeshBuilder.Build(points.ToArray(), points.Count, options, null, out stats);

                var cable = new GameObject("Cable");
                SceneManager.MoveGameObjectToScene(cable, scene);
                cable.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = cable.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = new[]
                {
                    CableAssetBaker.GetStandardMaterial(shot.body), CableConnectorTextures.GetStandardMaterial(shot.color, shot.body),
                };
                renderer.shadowCastingMode = ShadowCastingMode.On;

                // 端子だけの範囲
                Bounds bounds = SubMeshBounds(mesh, 1);
                float size = bounds.extents.magnitude;

                AddLight(scene, new Vector3(38f, -40f, 0f), KeyIntensity, new Color(1f, 0.98f, 0.95f), true);
                AddLight(scene, new Vector3(20f, 150f, 0f), FillIntensity, new Color(0.85f, 0.9f, 1f), false);
                AddLight(scene, new Vector3(-30f, 60f, 0f), BackIntensity, Color.white, false);

                var cameraObject = new GameObject("Camera");
                SceneManager.MoveGameObjectToScene(cameraObject, scene);
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.scene = scene;
                camera.cameraType = CameraType.Preview;
                camera.fieldOfView = FIELD_OF_VIEW;
                camera.allowHDR = false;
                camera.allowMSAA = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = shot.transparent ? new Color(0f, 0f, 0f, 0f) : shot.background;
                camera.renderingPath = RenderingPath.Forward;

                float yaw = shot.yaw * Mathf.Deg2Rad;
                float pitch = shot.pitch * Mathf.Deg2Rad;
                var direction = new Vector3(Mathf.Cos(pitch) * Mathf.Cos(yaw), Mathf.Sin(pitch), -Mathf.Cos(pitch) * Mathf.Sin(yaw));
                float distance = size / Mathf.Sin(FIELD_OF_VIEW * 0.5f * Mathf.Deg2Rad) / Mathf.Max(shot.zoom, 0.01f);
                camera.transform.position = bounds.center + direction * distance;
                camera.transform.rotation = Quaternion.LookRotation(-direction, Vector3.up);
                camera.transform.position -= (camera.transform.right * shot.shift.x + camera.transform.up * shot.shift.y) * size;
                camera.nearClipPlane = Mathf.Max(distance - 2f, 0.01f);
                camera.farClipPlane = distance + 3f;

                int scale = Mathf.Max(shot.superSample, 1);
                target = new RenderTexture(shot.width * scale, shot.height * scale, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                target.antiAliasing = 8;
                camera.targetTexture = target;

                overridden = SetOverrideLighting(scene);
                if (overridden)
                {
                    RenderSettings.ambientMode = AmbientMode.Flat;
                    RenderSettings.ambientLight = new Color(AmbientLevel, AmbientLevel * 1.03f, AmbientLevel * 1.1f);
                    RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                    RenderSettings.customReflection = Studio;
                    RenderSettings.reflectionIntensity = ReflectionIntensity;
                    RenderSettings.fog = false;
                }
                LastInfo = "override=" + overridden + " ambient=" + RenderSettings.ambientLight + " mode=" + RenderSettings.ambientMode +
                           " refl=" + RenderSettings.defaultReflectionMode + " fog=" + RenderSettings.fog;
                camera.Render();

                // 縮めて、なめらかにする
                resolved = new RenderTexture(shot.width, shot.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(target, resolved);
                RenderTexture.active = resolved;
                var image = new Texture2D(shot.width, shot.height, TextureFormat.RGBA32, false);
                image.ReadPixels(new Rect(0, 0, shot.width, shot.height), 0, 0);
                image.Apply();
                camera.targetTexture = null;
                return image;
            }
            finally
            {
                if (overridden) RestoreOverrideLighting();
                RenderTexture.active = previous;
                if (target != null) target.Release();
                if (resolved != null) resolved.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(resolved);
                EditorSceneManager.ClosePreviewScene(scene);
                if (mesh != null) Object.DestroyImmediate(mesh);
            }
        }

        /// <summary>端子の範囲と三角形の数（見直し用）</summary>
        public static string Describe(CableConnectorType type)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            CableConnectorBuilder.Append(type, vertices, normals, tangents, uvs, triangles, Vector3.zero, Vector3.forward, CableRadius(type), 1f);
            var bounds = new Bounds(vertices[0], Vector3.zero);
            foreach (Vector3 v in vertices) bounds.Encapsulate(v);
            return type + ": 三角形 " + triangles.Count / 3 + "、頂点 " + vertices.Count +
                   "、幅 " + (bounds.size.x * 1000f).ToString("0.0") + "、高さ " + (bounds.size.y * 1000f).ToString("0.0") +
                   "、長さ " + (bounds.size.z * 1000f).ToString("0.0") + " mm";
        }

        private static Bounds SubMeshBounds(Mesh mesh, int subMesh)
        {
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.GetTriangles(subMesh);
            var bounds = new Bounds(vertices[triangles[0]], Vector3.zero);
            foreach (int index in triangles) bounds.Encapsulate(vertices[index]);
            return bounds;
        }

        private static void AddLight(Scene scene, Vector3 euler, float intensity, Color color, bool shadows)
        {
            var lightObject = new GameObject("Light");
            SceneManager.MoveGameObjectToScene(lightObject, scene);
            lightObject.transform.rotation = Quaternion.Euler(euler);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = intensity;
            light.color = color;
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            light.shadowStrength = 0.6f;
            light.shadowBias = 0.01f;
            light.shadowNormalBias = 0.1f;
        }

        // ---- 開いているシーンの明るさの設定を使わず、プレビュー用のシーンの設定で描く ----

        private static bool SetOverrideLighting(Scene scene)
        {
            MethodInfo method = typeof(Unsupported).GetMethod("SetOverrideLightingSettings",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (method == null) return false;
            method.Invoke(null, new object[] { scene });
            return true;
        }

        private static void RestoreOverrideLighting()
        {
            MethodInfo method = typeof(Unsupported).GetMethod("RestoreOverrideLightingSettings",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (method != null) method.Invoke(null, null);
        }

        /// <summary>金属に映り込む、撮影スタジオ風の環境（上と左右に明るい面、ほかは暗め）</summary>
        private static Cubemap Studio
        {
            get
            {
                if (studio != null) return studio;
                const int SIZE = 128;
                studio = new Cubemap(SIZE, TextureFormat.RGBAHalf, true);
                studio.hideFlags = HideFlags.HideAndDontSave;
                var pixels = new Color[SIZE * SIZE];
                for (int face = 0; face < 6; face++)
                {
                    for (int y = 0; y < SIZE; y++)
                    {
                        for (int x = 0; x < SIZE; x++)
                        {
                            float u = (x + 0.5f) / SIZE * 2f - 1f;
                            float v = (y + 0.5f) / SIZE * 2f - 1f;
                            pixels[y * SIZE + x] = StudioColor(FaceDirection((CubemapFace)face, u, v));
                        }
                    }
                    studio.SetPixels(pixels, (CubemapFace)face);
                }
                studio.Apply(true);
                return studio;
            }
        }

        private static Vector3 FaceDirection(CubemapFace face, float u, float v)
        {
            switch (face)
            {
                case CubemapFace.PositiveX: return new Vector3(1f, -v, -u).normalized;
                case CubemapFace.NegativeX: return new Vector3(-1f, -v, u).normalized;
                case CubemapFace.PositiveY: return new Vector3(u, 1f, v).normalized;
                case CubemapFace.NegativeY: return new Vector3(u, -1f, -v).normalized;
                case CubemapFace.PositiveZ: return new Vector3(u, -v, 1f).normalized;
                default: return new Vector3(-u, -v, -1f).normalized;
            }
        }

        private static Color StudioColor(Vector3 d)
        {
            // 下は暗い床、上へ向かって少し明るい壁
            float value = StudioBase * Mathf.Lerp(0.10f, 0.42f, Mathf.InverseLerp(-0.4f, 0.9f, d.y));
            // 真上の大きな面
            float panels = 0.9f * Step(0.80f, 0.92f, d.y);
            // 手前左上と右奥の、縦長の面
            panels += 1.0f * Panel(d, new Vector3(0.55f, 0.45f, -0.70f), 0.90f, 0.96f);
            panels += 0.6f * Panel(d, new Vector3(-0.60f, 0.30f, 0.74f), 0.88f, 0.95f);
            panels += 0.5f * Panel(d, new Vector3(0.20f, 0.10f, 0.97f), 0.93f, 0.97f);
            value += StudioPanels * 2.5f * panels;
            return new Color(value, value, value, 1f);
        }

        private static float Panel(Vector3 d, Vector3 center, float edge0, float edge1)
        {
            return Step(edge0, edge1, Vector3.Dot(d, center.normalized));
        }

        /// <summary>edge0 で 0、edge1 で 1 になる、なめらかな段（Mathf.SmoothStep とは引数の意味が違う）</summary>
        private static float Step(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
#endif
