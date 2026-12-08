#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// カールを「太い管＋ノーマルマップ」で描くときの、ノーマルマップとマテリアル（試作。ウィンドウには出していない）。
    /// 管の UV は、u が周（0〜1）、v が 1 巻きで 1 進む。らせんの線は u − v が整数の所を通る斜めの縞になる
    /// </summary>
    public static class CableCoilNormalMap
    {
        private const int SIZE = 256;
        // 線の直径 ÷ ピッチ。同梱の 2 種類（ヘッドホン 3/4.5、ギター 6/9）がどちらも 2/3
        private const float WIRE_RATIO = 2f / 3f;
        // 周の長さに対するピッチの比（u 方向の傾きを弱める）。ヘッドホンとギターでおよそ 0.13〜0.15
        private const float PITCH_PER_CIRCUMFERENCE = 0.14f;
        private const string TEXTURE_NAME = "CableCoil_Normal";
        private const string MATERIAL_SUFFIX = "_CoilNormal";

        public static string TexturePath => CablePaths.VariantMaterialFolder + "/" + TEXTURE_NAME + ".png";

        /// <summary>ケーブルのマテリアルの写しに、カールのノーマルマップを入れたもの。無ければ作る</summary>
        public static Material GetMaterial(Material cable)
        {
            if (cable == null) return null;
            string path = CablePaths.VariantMaterialFolder + "/" + cable.name + MATERIAL_SUFFIX + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            Texture2D normal = GetTexture();
            if (normal == null) return cable;

            var material = new Material(cable);
            material.name = cable.name + MATERIAL_SUFFIX;
            if (material.HasProperty("_NormalMap"))
            {
                // Mochie Standard
                material.SetTexture("_NormalMap", normal);
                material.SetFloat("_NormalStrength", 1f);
                material.EnableKeyword("_NORMALMAP_ON");
            }
            if (material.HasProperty("_BumpMap"))
            {
                // Standard、Light Volume PBR
                material.SetTexture("_BumpMap", normal);
                material.SetFloat("_BumpScale", 1f);
                material.EnableKeyword("_NORMALMAP");
            }
            AssetDatabase.CreateAsset(material, path);
            // SaveAssets は使わない（無関係なアセットまで書き出してしまう）
            AssetDatabase.SaveAssetIfDirty(material);
            var saved = AssetDatabase.LoadAssetAtPath<Material>(path);
            return saved != null ? saved : material;
        }

        /// <summary>らせんの縞のノーマルマップ。無ければ作る</summary>
        public static Texture2D GetTexture()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            if (existing != null) return existing;
            if (!CableAssetBaker.EnsureFolder(CablePaths.VariantMaterialFolder)) return null;

            var pixels = new Color[SIZE * SIZE];
            float half = WIRE_RATIO * 0.5f;
            for (int y = 0; y < SIZE; y++)
            {
                for (int x = 0; x < SIZE; x++)
                {
                    float u = (x + 0.5f) / SIZE;
                    float v = (y + 0.5f) / SIZE;
                    // 線の中心からの、軸方向のずれ（ピッチを 1 とした長さ）
                    float t = Mathf.Repeat(v - u, 1f);
                    float d = t - 0.5f;
                    Vector3 n;
                    if (Mathf.Abs(d) < half)
                    {
                        // 線の断面（円）の面の向き。軸方向へ d/half 傾く。周方向の傾きは弱く、向きは逆
                        float a = d / half;
                        float h = Mathf.Sqrt(Mathf.Max(0f, 1f - a * a));
                        n = new Vector3(-a * PITCH_PER_CIRCUMFERENCE, a, Mathf.Max(h, 0.05f)).normalized;
                    }
                    else
                    {
                        n = Vector3.forward;
                    }
                    pixels[y * SIZE + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }

            var tex = new Texture2D(SIZE, SIZE, TextureFormat.RGBA32, false, true);
            tex.SetPixels(pixels);
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            File.WriteAllBytes(Path.GetFullPath(TexturePath), png);
            AssetDatabase.ImportAsset(TexturePath, ImportAssetOptions.ForceUpdate);

            var importer = AssetImporter.GetAtPath(TexturePath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 8;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
        }
    }
}
#endif
