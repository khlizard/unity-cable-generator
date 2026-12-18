#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 同梱の小物（電源タップ、家庭用タップ、ケーブルリール）。差し込み口に「つなぐ先」の目印（Port_*）が付いたプレハブで、
    /// 置いてすぐケーブルをつなげる。シーンに残るのは Transform・MeshFilter・MeshRenderer だけ。
    /// </summary>
    public static class CableProps
    {
        public struct Entry
        {
            // ウィンドウのボタンに出す名前
            public string label;
            // Props フォルダの中のプレハブの名前（拡張子なし）
            public string prefab;
            public string tooltip;
        }

        public static readonly Entry[] ENTRIES =
        {
            new Entry { label = L.N("電源タップ"), prefab = "PowerStrip", tooltip = L.N("6 口の電源タップを置く。差し込み口（Port_Outlet1〜6）とコードの根元（Port_Cord）を、ケーブルのつなぐ先に使える") },
            new Entry { label = L.N("家庭用タップ"), prefab = "HomePowerStrip", tooltip = L.N("家庭用の黒い電源タップ（上面 5 口＋端 1 口）を置く。差し込み口（Port_Outlet1〜6）とコードの根元（Port_Cord）を、ケーブルのつなぐ先に使える") },
            new Entry { label = L.N("ケーブルリール"), prefab = "CableReel", tooltip = L.N("ケーブルリールを置く。差し込み口（Port_Outlet1〜4）とコードの先（Port_Cord）を、ケーブルのつなぐ先に使える") },
            new Entry { label = L.N("AC アダプター"), prefab = "AcAdapterBrick", tooltip = L.N("コードの途中に箱がある AC アダプターの、箱を置く。電源ケーブルを挿す口（Port_AC）と、DC のコードが出る所（Port_DC）を、ケーブルのつなぐ先に使える") },
        };

        public static string PrefabPath(Entry entry)
        {
            return CablePaths.PropFolder + "/" + entry.prefab + ".prefab";
        }

        /// <summary>
        /// 小物をシーンに置く。マテリアルは種類 kind のものにする（無ければ作る）。Undo で戻せる。
        /// プレハブが見つからなければ null。
        /// </summary>
        public static GameObject Place(Entry entry, Vector3 position, CableMaterialKind kind)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(entry));
            if (prefab == null) return null;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.transform.position = position;
            // ケーブルはつなぐ先を階層のパスで覚えるので、同じ名前の小物が並ばないようにする
            GameObjectUtility.EnsureUniqueNameForSibling(instance);
            ApplyKind(instance, kind);
            Undo.RegisterCreatedObjectUndo(instance, "Place Cable Prop");
            // ケーブルが小物の上に乗るよう、ケーブル用の Collider を付ける（EditorOnly なので、アップロードしたワールドには入らない。
            // プレハブそのものには入れない：前の版で置いた小物と、Project からドラッグした小物は変えない）
            CableProxyCollider.Add(instance, CableSettings.DEFAULT_COLLISION_MASK);
            return instance;
        }

        /// <summary>小物のマテリアルを、種類 kind のものへ差し替える（Undo には登録しない。置いた直後に使う）</summary>
        private static void ApplyKind(GameObject instance, CableMaterialKind kind)
        {
            kind = CableMaterialLibrary.Resolve(kind);
            if (kind == CableMaterialKind.Standard) return;
            foreach (MeshRenderer renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] materials = renderer.sharedMaterials;
                bool any = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null) continue;
                    Material next = CableMaterialLibrary.GetProp(materials[i].name, kind);
                    if (next == null || next == materials[i]) continue;
                    materials[i] = next;
                    any = true;
                }
                if (any) renderer.sharedMaterials = materials;
            }
        }

        /// <summary>シーンの中の、同梱の小物のマテリアルを使っているオブジェクトを集める（何も書き換えない）</summary>
        public static List<GameObject> FindInScene()
        {
            var found = new List<GameObject>();
            HashSet<Material> propMaterials = CableMaterialLibrary.LoadPropMaterials();
            if (propMaterials.Count == 0) return found;
            foreach (MeshRenderer renderer in Object.FindObjectsOfType<MeshRenderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null || !propMaterials.Contains(material)) continue;
                    found.Add(renderer.gameObject);
                    break;
                }
            }
            return found;
        }
    }
}
#endif
