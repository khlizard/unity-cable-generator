#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ケーブルをアセットとして保存し、MeshFilter と MeshRenderer だけを持つ GameObject を作る。
    /// アセットは CableData が本体で、メッシュはそのサブアセット。シーンのオブジェクトはメッシュだけを参照するので、
    /// ワールドに独自のコンポーネントは残らない。再編集は「メッシュ → アセット」とたどって読み込む。
    /// </summary>
    public static class CableAssetBaker
    {
        public const string DEFAULT_FOLDER = CablePaths.DEFAULT_BAKE_FOLDER;
        public const string DEFAULT_NAME = "Cable";

        /// <summary>既定のマテリアル（黒いゴム被覆）。ウィンドウで選んだ種類のものを返す。なければ作る。</summary>
        public static Material GetDefaultMaterial()
        {
            return CableMaterialLibrary.GetCable(CableMaterialLibrary.Selected);
        }

        /// <summary>Standard シェーダーの既定のマテリアル。ほかの種類のマテリアルは、これの値を写して作る。</summary>
        public static Material GetStandardMaterial()
        {
            return GetStandardMaterial(CableColor.Black);
        }

        /// <summary>Standard シェーダーの、色 color のケーブルのマテリアル。無ければ作る</summary>
        public static Material GetStandardMaterial(CableColor color)
        {
            var material = LoadStandardMaterial(color);
            if (material != null) return material;
            string path = CablePaths.GeneratedCableMaterialPath(color);
            Shader shader = Shader.Find("Standard");
            if (shader == null) return null;
            if (!EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'))) return null;
            material = new Material(shader);
            material.name = CablePaths.CableMaterialName(color);
            material.SetColor("_Color", CableConnectorTextures.CableAlbedo(color));
            material.SetFloat("_Glossiness", 0.35f);
            material.SetFloat("_Metallic", 0f);
            AssetDatabase.CreateAsset(material, path);
            // SaveAssets は使わない（プロジェクト中の無関係な変更待ちアセットまで書き出してしまう）
            AssetDatabase.SaveAssetIfDirty(material);
            // 保存で読み込み直されることがあるので、アセットとして読み直したものを返す（2 回目以降に返すものと同じにする）
            var saved = AssetDatabase.LoadAssetAtPath<Material>(path);
            return saved != null ? saved : material;
        }

        /// <summary>Standard シェーダーの、色 color のケーブルのマテリアルを、作らずに探す（同梱のもの → 前に作ったもの）。無ければ null</summary>
        public static Material LoadStandardMaterial(CableColor color)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(CablePaths.BundledCableMaterialPath(color));
            if (material != null) return material;
            return AssetDatabase.LoadAssetAtPath<Material>(CablePaths.GeneratedCableMaterialPath(color));
        }

        /// <summary>
        /// 新しいアセットと GameObject を作る。同じ名前があれば連番を付け、既存のアセットは上書きしない。
        /// </summary>
        public static GameObject BakeNew(CableData working, string folder, string name, out CableData asset)
        {
            asset = null;
            if (working == null || !working.HasShape) return null;
            if (string.IsNullOrEmpty(folder)) folder = DEFAULT_FOLDER;
            if (string.IsNullOrEmpty(name)) name = DEFAULT_NAME;
            folder = folder.TrimEnd('/');
            if (!EnsureFolder(folder)) return null;

            string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + ".asset");
            string finalName = Path.GetFileNameWithoutExtension(path);

            // オブジェクトの原点は始点に置く
            Vector3 origin = working.controlPoints[0].position;
            asset = ScriptableObject.CreateInstance<CableData>();
            working.CopyTo(asset);
            asset.TransformAll(Matrix4x4.Translate(-origin));

            CableMeshStats stats;
            Mesh mesh = CablePipeline.BuildMesh(asset, null, true, out stats);
            mesh.name = finalName;

            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.AddObjectToAsset(mesh, asset);
            asset.bakedMesh = mesh;
            EditorUtility.SetDirty(asset);
            // このケーブルのアセットだけを保存する（SaveAssets は無関係なアセットまで書き出す）
            AssetDatabase.SaveAssetIfDirty(asset);

            var go = new GameObject(finalName);
            go.transform.position = origin;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = CablePipeline.GetMaterials(working, mesh);
            ApplyStaticFlags(go, working.settings);
            Undo.RegisterCreatedObjectUndo(go, "Bake Cable");
            return go;
        }

        /// <summary>保存済みのアセットとメッシュを、今の形状で更新する（GameObject の位置は変えない）</summary>
        public static bool BakeUpdate(CableData working, CableData asset, GameObject go)
        {
            if (working == null || !working.HasShape || asset == null || go == null) return false;
            Mesh mesh = asset.bakedMesh;
            // アセットとメッシュは Undo に記録しない。すぐディスクへ保存するので Undo ではファイルが戻らず、
            // メッシュごとの記録は大きなシーンで Undo を重くするだけになる。戻すときは CableBackup の控えを使う

            working.CopyTo(asset);
            asset.TransformAll(go.transform.worldToLocalMatrix);

            CableMeshStats stats;
            Mesh built = CablePipeline.BuildMesh(asset, mesh, true, out stats);
            if (mesh == null)
            {
                built.name = asset.name;
                AssetDatabase.AddObjectToAsset(built, asset);
                asset.bakedMesh = built;
            }
            EditorUtility.SetDirty(asset.bakedMesh);
            EditorUtility.SetDirty(asset);
            // このケーブルのアセットだけを保存する（SaveAssets は無関係なアセットまで書き出す）
            AssetDatabase.SaveAssetIfDirty(asset);

            var filter = go.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != asset.bakedMesh)
            {
                Undo.RecordObject(filter, "Update Cable");
                filter.sharedMesh = asset.bakedMesh;
            }
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                // 端子の有無でマテリアルの数が変わるので、並びごと入れ替える
                Material[] materials = CablePipeline.GetMaterials(working, asset.bakedMesh);
                if (!SameMaterials(renderer.sharedMaterials, materials))
                {
                    Undo.RecordObject(renderer, "Update Cable");
                    renderer.sharedMaterials = materials;
                }
            }
            ApplyStaticFlags(go, working.settings);
            return true;
        }

        private static bool SameMaterials(Material[] a, Material[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        /// <summary>GameObject が Bake したケーブルなら、そのアセットを返す</summary>
        public static bool TryFindAsset(GameObject go, out CableData asset)
        {
            asset = null;
            if (go == null) return false;
            var filter = go.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return false;
            string path = AssetDatabase.GetAssetPath(filter.sharedMesh);
            if (string.IsNullOrEmpty(path)) return false;
            asset = AssetDatabase.LoadMainAssetAtPath(path) as CableData;
            return asset != null && asset.bakedMesh == filter.sharedMesh;
        }

        /// <summary>保存済みのアセットを、作業用のデータ（ワールド座標）へ読み込む</summary>
        public static void LoadToWorking(CableData asset, GameObject go, CableData working)
        {
            asset.CopyTo(working);
            working.TransformAll(go.transform.localToWorldMatrix);
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer != null && renderer.sharedMaterial != null) working.material = renderer.sharedMaterial;
        }

        /// <summary>ライトマップ用 UV を作ったときだけ、ライトマップに焼く対象にする</summary>
        private static void ApplyStaticFlags(GameObject go, CableSettings settings)
        {
            if (!settings.generateLightmapUv) return;
            StaticEditorFlags flags = GameObjectUtility.GetStaticEditorFlags(go);
            GameObjectUtility.SetStaticEditorFlags(go, flags | StaticEditorFlags.ContributeGI);
        }

        /// <summary>Assets 以下のフォルダを、なければ作る</summary>
        public static bool EnsureFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return false;
            folder = folder.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(folder)) return true;
            if (!folder.StartsWith("Assets")) return false;
            string[] parts = folder.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
            return AssetDatabase.IsValidFolder(folder);
        }
    }
}
#endif
