#if UNITY_EDITOR
using System.IO;
using UnityEditor;

namespace TokageWorks
{
    /// <summary>
    /// ツールが使うフォルダの場所。ツールのフォルダをどこへ置いても動くよう、asmdef の場所から求める。
    /// </summary>
    public static class CablePaths
    {
        // ツールが作るもの（保存したケーブル、マテリアル、テクスチャ）は、すべて Assets/CableGenerator の下に置く。
        // ツールのフォルダの外にするのは、配布物に利用者のケーブルが混ざらないようにするため。
        // Bake したケーブルの既定の保存先（FALLBACK_WRITABLE_ROOT + "/Cables"）
        public const string DEFAULT_BAKE_FOLDER = "Assets/CableGenerator/Cables";
        // 1.0.0 の既定の保存先。ウィンドウを開いたときに、ここのケーブルを DEFAULT_BAKE_FOLDER へ移す（CableLegacyFolder）
        public const string LEGACY_BAKE_FOLDER = "Assets/GeneratedCables";

        private const string ASMDEF_NAME = "TokageWorks.CableGenerator.Editor";
        // asmdef が見つからないときの場所（パッケージとして入れたときの場所）
        private const string FALLBACK_ROOT = "Packages/works.tokage.cable-generator";
        // ツールが Packages の中にあって書き込めないときに、作ったマテリアルなどを置く場所
        private const string FALLBACK_WRITABLE_ROOT = "Assets/CableGenerator";

        private static string cachedRoot;

        /// <summary>ツールのフォルダ（Editor フォルダの親）</summary>
        public static string Root
        {
            get
            {
                if (!string.IsNullOrEmpty(cachedRoot) && AssetDatabase.IsValidFolder(cachedRoot)) return cachedRoot;
                cachedRoot = FindRoot();
                return cachedRoot;
            }
        }

        /// <summary>マテリアルやテクスチャを作って置ける場所。ツールが Assets の中にあれば Root と同じ</summary>
        public static string WritableRoot => Root.StartsWith("Assets/") ? Root : FALLBACK_WRITABLE_ROOT;

        // Standard 以外の種類（Light Volumes、Mochie）のマテリアルを作って置く場所。
        // ツールのフォルダの中には置かない（配布物に、利用者のプロジェクトにしか無いシェーダーのマテリアルが混ざらないようにする）
        public static string VariantMaterialFolder => FALLBACK_WRITABLE_ROOT + "/Materials";
        public static string VariantConnectorFolder => FALLBACK_WRITABLE_ROOT + "/Connectors";

        public static string DefaultMaterialPath => Root + "/Materials/CableRubber_Black.mat";
        public static string GeneratedMaterialPath => WritableRoot + "/Materials/CableRubber_Black.mat";

        /// <summary>色ごとのケーブルのマテリアルの名前（黒は前の版と同じ CableRubber_Black）</summary>
        public static string CableMaterialName(CableColor color) => "CableRubber_" + color;
        public static string BundledCableMaterialPath(CableColor color) => Root + "/Materials/" + CableMaterialName(color) + ".mat";
        public static string GeneratedCableMaterialPath(CableColor color) => WritableRoot + "/Materials/" + CableMaterialName(color) + ".mat";
        public static string ConnectorFolder => Root + "/Connectors";
        public static string GeneratedConnectorFolder => WritableRoot + "/Connectors";
        // 自分で登録した端子の定義（CableConnectorDefinition）を作る、はじめの場所。ツールのフォルダの外に置く（更新で消えないように）
        public static string CustomConnectorFolder => FALLBACK_WRITABLE_ROOT + "/CustomConnectors";

        // 同梱の小物（電源タップ、ケーブルリール）。プレハブと Standard のマテリアルはツールのフォルダの中、
        // ほかの種類のマテリアルはケーブルと同じく外に作る
        public static string PropFolder => Root + "/Props";
        public static string PropMaterialFolder => Root + "/Props/Materials";
        public static string VariantPropFolder => FALLBACK_WRITABLE_ROOT + "/Props";

        private static string FindRoot()
        {
            foreach (string guid in AssetDatabase.FindAssets(ASMDEF_NAME + " t:asmdef"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) != ASMDEF_NAME) continue;
                // <Root>/Editor/<asmdef>
                string editorFolder = Path.GetDirectoryName(path);
                string root = Path.GetDirectoryName(editorFolder);
                if (!string.IsNullOrEmpty(root)) return root.Replace('\\', '/');
            }
            return FALLBACK_ROOT;
        }
    }
}
#endif
