#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>自分で登録した端子の定義（CableConnectorDefinition）を、探すことと作ること</summary>
    public static class CableCustomConnectors
    {
        /// <summary>プロジェクトにある端子の定義（名前の順）</summary>
        public static List<CableConnectorDefinition> FindAll()
        {
            var found = new List<CableConnectorDefinition>();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(CableConnectorDefinition)))
            {
                var definition = AssetDatabase.LoadAssetAtPath<CableConnectorDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (definition != null) found.Add(definition);
            }
            found.Sort((a, b) => string.CompareOrdinal(a.Label, b.Label));
            return found;
        }

        /// <summary>端子の定義を path に作る（フォルダが無ければ作り、同じ名前があれば重ならない名前にする）</summary>
        public static CableConnectorDefinition Create(string path)
        {
            string folder = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            if (!CableAssetBaker.EnsureFolder(folder)) return null;
            var definition = ScriptableObject.CreateInstance<CableConnectorDefinition>();
            AssetDatabase.CreateAsset(definition, AssetDatabase.GenerateUniqueAssetPath(path));
            AssetDatabase.SaveAssets();
            return definition;
        }

        /// <summary>端子の定義を、はじめの場所（Assets/CableGenerator/CustomConnectors）に作る。保存先を聞かないのは、ケーブルの保存と同じ</summary>
        public static CableConnectorDefinition Create()
        {
            return Create(CablePaths.CustomConnectorFolder + "/CableConnector.asset");
        }
    }
}
#endif
