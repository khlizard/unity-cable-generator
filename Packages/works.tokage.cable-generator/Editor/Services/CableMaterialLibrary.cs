#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>ケーブルと端子に使うマテリアルの種類（シェーダーの違い）</summary>
    public enum CableMaterialKind
    {
        // プロジェクトにあるシェーダーで決める（Mochie → Light Volumes → Standard の順）
        Auto = 0,
        Standard = 1,
        LightVolumes = 2,
        Mochie = 3,
    }

    /// <summary>
    /// 種類ごとのマテリアル（ケーブル、端子、同梱の小物）を用意する。Standard は同梱のもの、ほかは同梱のものの値を写して作る。
    /// VRC Light Volumes や Mochie には依存せず、シェーダーを名前で探すだけ。無ければ Standard に戻る。
    /// </summary>
    public static class CableMaterialLibrary
    {
        public const string LIGHT_VOLUMES_SHADER = "Light Volume Samples/Light Volume PBR";
        public const string MOCHIE_SHADER = "Mochie/Standard";

        // プロジェクトごとに覚える（UserSettings。ファイルは増えない）
        private const string SETTING_KEY = "TokageWorks.CableGenerator.MaterialKind";

        /// <summary>同梱の小物（電源タップ、家庭用タップ、ケーブルリール）が使うマテリアルの名前</summary>
        public static readonly string[] PROP_MATERIAL_NAMES =
        {
            "PowerStrip_Body", "PowerStrip_Plastic", "PowerStrip_Hole", "PowerStrip_Accent", "PowerStrip_Insert",
            "CableProps_Paint", "CableProps_Metal", "CableProps_Rubber",
        };

        private static readonly CableMaterialKind[] CONCRETE_KINDS =
        {
            CableMaterialKind.Standard, CableMaterialKind.LightVolumes, CableMaterialKind.Mochie,
        };

        /// <summary>ウィンドウで選んだ種類（既定は自動）</summary>
        public static CableMaterialKind Selected
        {
            get
            {
                string value = EditorUserSettings.GetConfigValue(SETTING_KEY);
                CableMaterialKind kind;
                return !string.IsNullOrEmpty(value) && Enum.TryParse(value, out kind) ? kind : CableMaterialKind.Auto;
            }
            set { EditorUserSettings.SetConfigValue(SETTING_KEY, value.ToString()); }
        }

        /// <summary>いま新しいケーブルに使う種類（自動や、シェーダーの無い種類を、実際に使える種類に直したもの）</summary>
        public static CableMaterialKind Current => Resolve(Selected);

        public static string Label(CableMaterialKind kind)
        {
            switch (kind)
            {
                case CableMaterialKind.Auto: return L.T("自動");
                case CableMaterialKind.LightVolumes: return "Light Volumes";
                case CableMaterialKind.Mochie: return "Mochie Standard";
                default: return "Standard";
            }
        }

        /// <summary>その種類のシェーダーがプロジェクトにあるか</summary>
        public static bool IsAvailable(CableMaterialKind kind)
        {
            switch (kind)
            {
                case CableMaterialKind.LightVolumes: return Shader.Find(LIGHT_VOLUMES_SHADER) != null;
                case CableMaterialKind.Mochie: return Shader.Find(MOCHIE_SHADER) != null;
                default: return true;
            }
        }

        public static CableMaterialKind Resolve(CableMaterialKind kind)
        {
            if (kind == CableMaterialKind.Auto)
            {
                if (IsAvailable(CableMaterialKind.Mochie)) return CableMaterialKind.Mochie;
                if (IsAvailable(CableMaterialKind.LightVolumes)) return CableMaterialKind.LightVolumes;
                return CableMaterialKind.Standard;
            }
            return IsAvailable(kind) ? kind : CableMaterialKind.Standard;
        }

        /// <summary>ケーブル本体のマテリアル（黒）。無ければ作る</summary>
        public static Material GetCable(CableMaterialKind kind)
        {
            return GetCable(kind, CableColor.Black);
        }

        /// <summary>ケーブル本体のマテリアル（色 color）。無ければ作る</summary>
        public static Material GetCable(CableMaterialKind kind, CableColor color)
        {
            kind = Resolve(kind);
            Material standard = CableAssetBaker.GetStandardMaterial(color);
            if (kind == CableMaterialKind.Standard || standard == null) return standard;
            return GetVariant(standard, CablePaths.VariantMaterialFolder, CablePaths.CableMaterialName(color), kind);
        }

        /// <summary>端子のマテリアル（胴は黒）。無ければ作る</summary>
        public static Material GetConnector(CableMaterialKind kind, CableConnectorColor color)
        {
            return GetConnector(kind, color, CableColor.Black);
        }

        /// <summary>端子のマテリアル（色の輪 ring、胴 body）。無ければ作る</summary>
        public static Material GetConnector(CableMaterialKind kind, CableConnectorColor ring, CableColor body)
        {
            kind = Resolve(kind);
            Material standard = CableConnectorTextures.GetStandardMaterial(ring, body);
            if (kind == CableMaterialKind.Standard || standard == null) return standard;
            return GetVariant(standard, CablePaths.VariantConnectorFolder, CableConnectorTextures.BaseName(ring, body), kind);
        }

        /// <summary>
        /// ツールのケーブルのマテリアルなら、同じ種類（シェーダー）で色 color のものを返す。material が空なら、ウィンドウで選んだ種類のもの。
        /// 利用者が付けた独自のマテリアルなら、そのまま返す
        /// </summary>
        public static Material ResolveCable(Material material, CableColor color)
        {
            if (material == null) return GetCable(Selected, color);
            Identity id;
            if (!TryIdentify(material, out id) || id.role != Role.Cable) return material;
            return id.color == color ? material : GetCable(id.kind, color);
        }

        /// <summary>端子のマテリアル版の <see cref="ResolveCable"/></summary>
        public static Material ResolveConnector(Material material, CableConnectorColor ring, CableColor body)
        {
            if (material == null) return GetConnector(Selected, ring, body);
            Identity id;
            if (!TryIdentify(material, out id) || id.role != Role.Connector) return material;
            return id.ring == ring && id.color == body ? material : GetConnector(id.kind, ring, body);
        }

        /// <summary>利用者が付けた独自のマテリアルか（空や、ツールのマテリアルなら false）</summary>
        public static bool IsCustomMaterial(Material material)
        {
            return material != null && !IsToolMaterial(material);
        }

        /// <summary>同梱の小物のマテリアル。Standard は同梱のもの、ほかは無ければ作る。名前が違えば null</summary>
        public static Material GetProp(string name, CableMaterialKind kind)
        {
            kind = Resolve(kind);
            Material standard = LoadProp(CableMaterialKind.Standard, name);
            if (kind == CableMaterialKind.Standard || standard == null) return standard;
            return GetVariant(standard, CablePaths.VariantPropFolder, name, kind);
        }

        private static string VariantPath(string folder, string baseName, CableMaterialKind kind)
        {
            return folder + "/" + baseName + "_" + kind + ".mat";
        }

        private static Material GetVariant(Material standard, string folder, string baseName, CableMaterialKind kind)
        {
            string path = VariantPath(folder, baseName, kind);
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            Shader shader = Shader.Find(kind == CableMaterialKind.Mochie ? MOCHIE_SHADER : LIGHT_VOLUMES_SHADER);
            if (shader == null) return standard;
            if (!CableAssetBaker.EnsureFolder(folder)) return standard;
            var material = new Material(shader);
            material.name = baseName + "_" + kind;
            if (kind == CableMaterialKind.Mochie) CopyToMochie(standard, material);
            else CopyToLightVolumes(standard, material);
            AssetDatabase.CreateAsset(material, path);
            // SaveAssets は使わない（無関係なアセットまで書き出してしまう）
            AssetDatabase.SaveAssetIfDirty(material);
            // 保存で読み込み直されることがあるので、アセットとして読み直したものを返す
            var saved = AssetDatabase.LoadAssetAtPath<Material>(path);
            return saved != null ? saved : material;
        }

        // ---- Standard の値を写す ----

        private static Texture Tex(Material m, string name) { return m.HasProperty(name) ? m.GetTexture(name) : null; }
        private static float Num(Material m, string name, float fallback) { return m.HasProperty(name) ? m.GetFloat(name) : fallback; }

        /// <summary>VRC Light Volumes の見本シェーダー（Light Volume PBR）へ写す</summary>
        private static void CopyToLightVolumes(Material src, Material dst)
        {
            dst.SetColor("_Color", src.GetColor("_Color"));
            dst.SetTexture("_MainTex", Tex(src, "_MainTex"));
            dst.SetTexture("_BumpMap", Tex(src, "_BumpMap"));
            dst.SetFloat("_BumpScale", Num(src, "_BumpScale", 1f));
            Texture map = Tex(src, "_MetallicGlossMap");
            if (map != null)
            {
                // マップの R が金属、A が滑らかさ。倍率は Standard の _GlossMapScale に当たる
                dst.SetTexture("_MetallicGlossMap", map);
                dst.SetFloat("_Metallic", 1f);
                dst.SetFloat("_Glossiness", Num(src, "_GlossMapScale", 1f));
            }
            else
            {
                // このシェーダーは金属の値を 2 乗するので、平方根で渡して Standard と同じにする
                dst.SetFloat("_Metallic", Mathf.Sqrt(Mathf.Clamp01(Num(src, "_Metallic", 0f))));
                dst.SetFloat("_Glossiness", Num(src, "_Glossiness", 0.5f));
            }
            // このシェーダーはマップの G を AO として読む。同梱のマップの G は空（黒）なので、AO を切る
            dst.SetFloat("_OcclusionStrength", 0f);
            dst.SetFloat("_Speculars", 1f);
            dst.EnableKeyword("_SPECULARS_ON");
            if (IsEmissive(src))
            {
                dst.SetTexture("_EmissionMap", Tex(src, "_EmissionMap"));
                dst.SetColor("_EmissionColor", src.GetColor("_EmissionColor"));
            }
        }

        /// <summary>Mochie Standard へ写す</summary>
        private static void CopyToMochie(Material src, Material dst)
        {
            dst.SetColor("_Color", src.GetColor("_Color"));
            dst.SetTexture("_MainTex", Tex(src, "_MainTex"));
            Texture normal = Tex(src, "_BumpMap");
            dst.SetTexture("_NormalMap", normal);
            dst.SetFloat("_NormalStrength", Mathf.Clamp01(Num(src, "_BumpScale", 1f)));
            Texture map = Tex(src, "_MetallicGlossMap");
            if (map != null)
            {
                // まとめたマップとして読む：R が金属、A が滑らかさ。G は空なので AO は使わない
                dst.SetInt("_PrimaryWorkflow", 1);
                dst.SetTexture("_PackedMap", map);
                dst.SetInt("_MetallicChannel", 0);
                dst.SetInt("_RoughnessChannel", 3);
                dst.SetFloat("_PackedMetallicStrength", 1f);
                dst.SetFloat("_PackedRoughnessStrength", Num(src, "_GlossMapScale", 1f));
                dst.SetFloat("_PackedOcclusionStrength", 0f);
                // 値を滑らかさとして読ませる（シェーダーの中で粗さに直る）
                dst.SetInt("_SmoothnessToggle", 1);
                dst.EnableKeyword("_WORKFLOW_PACKED_ON");
            }
            else
            {
                dst.SetFloat("_MetallicStrength", Mathf.Clamp01(Num(src, "_Metallic", 0f)));
                dst.SetFloat("_RoughnessStrength", 1f - Mathf.Clamp01(Num(src, "_Glossiness", 0.5f)));
            }
            dst.SetInt("_ReflectionsToggle", 1);
            dst.SetInt("_SpecularHighlightsToggle", 1);
            dst.SetInt("_LightVolumesToggle", 1);
            dst.SetInt("_LightVolumeSpecularity", 1);
            // Mochie のキーワードは、本来はインスペクターが付ける。スクリプトから作るので、ここで付ける
            dst.EnableKeyword("_REFLECTIONS_ON");
            dst.EnableKeyword("_SPECULAR_HIGHLIGHTS_ON");
            if (normal != null) dst.EnableKeyword("_NORMALMAP_ON");
            if (IsEmissive(src))
            {
                dst.SetFloat("_EmissionStrength", 1f);
                dst.SetTexture("_EmissionMap", Tex(src, "_EmissionMap"));
                dst.SetColor("_EmissionColor", src.GetColor("_EmissionColor"));
                dst.EnableKeyword("_EMISSION_ON");
            }
        }

        /// <summary>Standard のマテリアルが光っているか（スイッチやランプ）。ケーブルと端子は光らない</summary>
        private static bool IsEmissive(Material src)
        {
            return src.IsKeywordEnabled("_EMISSION") && src.HasProperty("_EmissionColor") && src.GetColor("_EmissionColor").maxColorComponent > 0f;
        }

        // ---- 保存済みのケーブルの切り替え ----

        /// <summary>
        /// ツールが用意したマテリアル（どの種類でも）なら、同じ役目で種類が target のものを返す。
        /// 利用者が付けた独自のマテリアルなら null。作らずに調べるので、まだ作っていない種類のものは見つからない。
        /// </summary>
        private static Material Counterpart(Material material, CableMaterialKind target)
        {
            Identity id;
            if (!TryIdentify(material, out id)) return null;
            switch (id.role)
            {
                case Role.Cable: return GetCable(target, id.color);
                case Role.Connector: return GetConnector(target, id.ring, id.color);
                default: return GetProp(id.prop, target);
            }
        }

        /// <summary>ツールが用意したマテリアル（どの種類でも）か。利用者が付けた独自のマテリアルなら false</summary>
        public static bool IsToolMaterial(Material material)
        {
            Identity id;
            return TryIdentify(material, out id);
        }

        // ---- ツールのマテリアルを見分ける ----

        private enum Role { Cable, Connector, Prop }

        private struct Identity
        {
            public Role role;
            public CableMaterialKind kind;
            public CableColor color;          // ケーブルの色、端子の胴の色
            public CableConnectorColor ring;  // 端子の色の輪
            public string prop;               // 小物のマテリアルの名前
        }

        /// <summary>
        /// ツールのマテリアルなら、その役目・種類・色を返す。名前（CableRubber_White_Mochie など）から候補を読み、
        /// そのパスにあるアセットと同じものかを確かめる（名前だけ同じ独自のマテリアルは、ツールのものとみなさない）
        /// </summary>
        private static bool TryIdentify(Material material, out Identity id)
        {
            id = default(Identity);
            if (material == null) return false;
            string name = material.name;
            id.kind = CableMaterialKind.Standard;
            foreach (CableMaterialKind kind in CONCRETE_KINDS)
            {
                if (kind == CableMaterialKind.Standard) continue;
                string suffix = "_" + kind;
                if (name.EndsWith(suffix, StringComparison.Ordinal))
                {
                    id.kind = kind;
                    name = name.Substring(0, name.Length - suffix.Length);
                    break;
                }
            }

            foreach (CableColor color in Enum.GetValues(typeof(CableColor)))
            {
                if (name != CablePaths.CableMaterialName(color)) continue;
                id.role = Role.Cable;
                id.color = color;
                return material == LoadCable(id.kind, color);
            }
            foreach (CableConnectorColor ring in Enum.GetValues(typeof(CableConnectorColor)))
            {
                foreach (CableColor body in Enum.GetValues(typeof(CableColor)))
                {
                    if (name != CableConnectorTextures.BaseName(ring, body)) continue;
                    id.role = Role.Connector;
                    id.ring = ring;
                    id.color = body;
                    return material == LoadConnector(id.kind, ring, body);
                }
            }
            foreach (string prop in PROP_MATERIAL_NAMES)
            {
                if (name != prop) continue;
                id.role = Role.Prop;
                id.prop = prop;
                return material == LoadProp(id.kind, prop);
            }
            return false;
        }

        /// <summary>同梱の小物のマテリアルを、いま在る種類のぶんだけ集める（作らない）。シーンの中の小物を探すのに使う</summary>
        public static HashSet<Material> LoadPropMaterials()
        {
            var set = new HashSet<Material>();
            foreach (CableMaterialKind kind in CONCRETE_KINDS)
            {
                foreach (string name in PROP_MATERIAL_NAMES)
                {
                    Material material = LoadProp(kind, name);
                    if (material != null) set.Add(material);
                }
            }
            return set;
        }

        private static Material LoadProp(CableMaterialKind kind, string name)
        {
            string path = kind == CableMaterialKind.Standard
                ? CablePaths.PropMaterialFolder + "/" + name + ".mat"
                : VariantPath(CablePaths.VariantPropFolder, name, kind);
            return AssetDatabase.LoadAssetAtPath<Material>(path);
        }

        private static Material LoadCable(CableMaterialKind kind, CableColor color)
        {
            if (kind != CableMaterialKind.Standard)
            {
                return AssetDatabase.LoadAssetAtPath<Material>(VariantPath(CablePaths.VariantMaterialFolder, CablePaths.CableMaterialName(color), kind));
            }
            return CableAssetBaker.LoadStandardMaterial(color);
        }

        private static Material LoadConnector(CableMaterialKind kind, CableConnectorColor ring, CableColor body)
        {
            if (kind != CableMaterialKind.Standard)
            {
                return AssetDatabase.LoadAssetAtPath<Material>(VariantPath(CablePaths.VariantConnectorFolder, CableConnectorTextures.BaseName(ring, body), kind));
            }
            return CableConnectorTextures.LoadStandardMaterial(ring, body);
        }

        /// <summary>種類が target と違う、ツールのマテリアルを使っているケーブルや小物を数える（何も書き換えない）</summary>
        public static int CountSwitchable(IEnumerable<GameObject> cables, CableMaterialKind target)
        {
            target = Resolve(target);
            int count = 0;
            foreach (GameObject cable in cables)
            {
                if (NeedsSwitch(cable, target)) count++;
            }
            return count;
        }

        private static bool NeedsSwitch(GameObject cable, CableMaterialKind target)
        {
            var renderer = cable != null ? cable.GetComponent<MeshRenderer>() : null;
            if (renderer == null) return false;
            foreach (Material material in renderer.sharedMaterials)
            {
                Identity id;
                if (TryIdentify(material, out id) && id.kind != target) return true;
            }
            return false;
        }

        /// <summary>
        /// ツールのマテリアルを使っているケーブルや小物を、種類 target のマテリアルへ差し替える。
        /// 独自のマテリアルを付けたものは触らない。MeshRenderer は Undo で戻せる。
        /// </summary>
        public static string SwitchCables(IEnumerable<GameObject> cables, CableMaterialKind target)
        {
            target = Resolve(target);
            var log = new StringBuilder();
            int changed = 0;
            foreach (GameObject cable in cables)
            {
                if (!NeedsSwitch(cable, target)) continue;
                var renderer = cable.GetComponent<MeshRenderer>();
                Material[] materials = renderer.sharedMaterials;
                bool any = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material next = Counterpart(materials[i], target);
                    if (next == null || next == materials[i]) continue;
                    materials[i] = next;
                    any = true;
                }
                if (!any) continue;
                Undo.RecordObject(renderer, "Switch Cable Material");
                renderer.sharedMaterials = materials;
                // ケーブルのアセットが覚えているマテリアルも合わせる（次に編集したときに戻らないように）
                CableData asset;
                if (CableAssetBaker.TryFindAsset(cable, out asset))
                {
                    Material cableNext = Counterpart(asset.material, target);
                    Material connectorNext = Counterpart(asset.connectorMaterial, target);
                    if ((cableNext != null && cableNext != asset.material) || (connectorNext != null && connectorNext != asset.connectorMaterial))
                    {
                        Undo.RecordObject(asset, "Switch Cable Material");
                        if (cableNext != null) asset.material = cableNext;
                        if (connectorNext != null) asset.connectorMaterial = connectorNext;
                        EditorUtility.SetDirty(asset);
                        AssetDatabase.SaveAssetIfDirty(asset);
                    }
                }
                changed++;
            }
            log.Append(L.F("マテリアルを {0} に切り替えました（{1} 個）", Label(target), changed));
            return log.ToString();
        }
    }
}
#endif
