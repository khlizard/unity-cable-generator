#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 前の版で保存したケーブル（Fixtures/v1.0.0、Fixtures/v1.1.0）が、今のコードでもそのまま読めることを確かめる。
    /// 読んだ中身と、保存してある形から作り直したメッシュの指紋を、記録（Golden/characterization.txt）と比べる。
    ///
    /// CableSettings や CableControlPoint に項目を足すと、中身の指紋は全部変わる。そのときは、
    /// 足した項目のほかに差が無いことを確かめてから、CABLE_GOLDEN_RECORD=1 で記録し直す。
    /// </summary>
    public class CableFixtureTests
    {
        private const string TEMP_FOLDER = "Assets/__CableGeneratorTestTemp";
        private const string PREFIX = CableCharacterizationTests.FIXTURE_PREFIX;

        private static string FixturesFolder => CableGolden.TestsFolder + "/Fixtures";

        [OneTimeTearDown]
        public void WriteGolden()
        {
            CableGolden.Flush();
            if (AssetDatabase.IsValidFolder(TEMP_FOLDER)) AssetDatabase.DeleteAsset(TEMP_FOLDER);
        }

        /// <summary>fixture のケーブル（「v1.0.0/A00_Type」の形）</summary>
        public static IEnumerable<string> Cables()
        {
            string root = FixturesFolder;
            var found = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(CableData), new[] { root }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                // Fixtures/<版>/Cables/<名前>.asset
                string[] parts = path.Substring(root.Length + 1).Split('/');
                if (parts.Length != 3 || parts[1] != "Cables") continue;
                found.Add(parts[0] + "/" + Path.GetFileNameWithoutExtension(parts[2]));
            }
            found.Sort(StringComparer.Ordinal);
            return found;
        }

        private static string PathOf(string key)
        {
            string[] parts = key.Split('/');
            return FixturesFolder + "/" + parts[0] + "/Cables/" + parts[1] + ".asset";
        }

        private static CableData Load(string key)
        {
            var asset = AssetDatabase.LoadAssetAtPath<CableData>(PathOf(key));
            Assert.IsNotNull(asset, "読めない: " + PathOf(key));
            return asset;
        }

        [Test]
        public void Fixtures_AreAllThere()
        {
            int old = 0, current = 0;
            foreach (string key in Cables())
            {
                if (key.StartsWith("v1.0.0/")) old++;
                if (key.StartsWith("v1.1.0/")) current++;
            }
            Assert.AreEqual(30, old, "v1.0.0 の fixture の本数");
            Assert.AreEqual(30, current, "v1.1.0 の fixture の本数");
            if (CableGolden.Recording) return;
            var keys = new HashSet<string>();
            foreach (string key in Cables()) keys.Add(PREFIX + key);
            foreach (string key in CableGolden.Keys())
            {
                if (key.StartsWith(PREFIX)) Assert.IsTrue(keys.Contains(key), "記録にあるが、fixture に無い: " + key);
            }
        }

        // 読んだ中身が、保存したときのままであること。保存してある形から今のコードで作ったメッシュが、変わっていないこと
        [TestCaseSource(nameof(Cables))]
        public void SavedCable_ReadsTheSameData_AndBuildsTheSameMesh(string key)
        {
            CableData asset = Load(key);
            Assert.IsNotNull(asset.bakedMesh, "保存したメッシュがある");
            Assert.IsTrue(asset.HasShape, "形がある");
            var text = new StringBuilder();
            text.Append("cp=").Append(asset.controlPoints.Count);
            text.Append(" n=").Append(asset.positions.Length);
            text.Append(" data=").Append(CableGolden.Hash(DataText(asset)));
            text.Append(" saved=").Append(asset.bakedMesh.vertexCount).Append('/').Append(asset.bakedMesh.subMeshCount);

            // 保存してある形から、今のコードでメッシュを作り直す（保存したケーブルを開いて、そのまま上書き保存したときのメッシュ）
            var copy = ScriptableObject.CreateInstance<CableData>();
            copy.hideFlags = HideFlags.DontSave;
            Mesh mesh = null;
            try
            {
                asset.CopyTo(copy);
                CableMeshStats stats;
                mesh = CablePipeline.BuildMesh(copy, null, false, out stats);
                text.Append(" rebuilt: t=").Append(stats.triangleCount).Append(' ').Append(CableGolden.MeshFingerprint(mesh));
            }
            finally
            {
                if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh);
                UnityEngine.Object.DestroyImmediate(copy);
            }
            CableGolden.Check(PREFIX + key, text.ToString());
        }

        // 作業用の写し（CopyTo）で、項目が欠けないこと
        [TestCaseSource(nameof(Cables))]
        public void SavedCable_CopyTo_KeepsEverything(string key)
        {
            CableData asset = Load(key);
            var copy = ScriptableObject.CreateInstance<CableData>();
            copy.hideFlags = HideFlags.DontSave;
            try
            {
                asset.CopyTo(copy);
                Assert.AreEqual(DataText(asset), DataText(copy));
                Assert.AreSame(asset.material, copy.material);
                Assert.AreSame(asset.connectorMaterial, copy.connectorMaterial);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(copy);
            }
        }

        // 今のコードで保存し直しても（項目が足された形で書き直されても）、中身が変わらないこと
        [TestCaseSource(nameof(Cables))]
        public void SavedCable_ResavedByCurrentCode_KeepsTheData(string key)
        {
            CableData asset = Load(key);
            string before = DataText(asset);
            Assert.IsTrue(CableAssetBaker.EnsureFolder(TEMP_FOLDER));
            string path = TEMP_FOLDER + "/Resaved_" + key.Replace('/', '_') + ".asset";
            try
            {
                Assert.IsTrue(AssetDatabase.CopyAsset(PathOf(key), path), "写せない: " + key);
                AssetDatabase.ForceReserializeAssets(new[] { path });
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var resaved = AssetDatabase.LoadAssetAtPath<CableData>(path);
                Assert.IsNotNull(resaved);
                Assert.AreEqual(before, DataText(resaved));
                Assert.IsNotNull(resaved.bakedMesh, "メッシュも一緒に写る");
                Assert.AreEqual(asset.bakedMesh.vertexCount, resaved.bakedMesh.vertexCount);
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
            }
        }

        // CopyTo が、CableData の全部の項目を写すこと（項目を足して、CopyTo に足し忘れると落ちる）
        [Test]
        public void CopyTo_CopiesEveryField()
        {
            var source = ScriptableObject.CreateInstance<CableData>();
            var copy = ScriptableObject.CreateInstance<CableData>();
            var untouched = ScriptableObject.CreateInstance<CableData>();
            source.hideFlags = copy.hideFlags = untouched.hideFlags = HideFlags.DontSave;
            Mesh mesh = new Mesh { hideFlags = HideFlags.DontSave };
            Material material = new Material(Shader.Find("Standard")) { hideFlags = HideFlags.DontSave };
            try
            {
                foreach (FieldInfo field in typeof(CableData).GetFields(BindingFlags.Instance | BindingFlags.Public))
                {
                    field.SetValue(source, NonDefault(field, mesh, material));
                }
                source.CopyTo(copy);
                foreach (FieldInfo field in typeof(CableData).GetFields(BindingFlags.Instance | BindingFlags.Public))
                {
                    // 保存したメッシュは、写さない決まり（保存のときに作り直す）
                    if (field.Name == nameof(CableData.bakedMesh)) continue;
                    string wanted = Describe(field.GetValue(source));
                    Assert.AreNotEqual(Describe(field.GetValue(untouched)), wanted, field.Name + "：テストが既定と違う値を入れていない");
                    Assert.AreEqual(wanted, Describe(field.GetValue(copy)), field.Name + "：CopyTo が写していない");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(copy);
                UnityEngine.Object.DestroyImmediate(untouched);
                UnityEngine.Object.DestroyImmediate(mesh);
                UnityEngine.Object.DestroyImmediate(material);
            }
        }

        /// <summary>項目に入れる、既定と違う値。知らない型の項目が足されたら、ここに足す</summary>
        private static object NonDefault(FieldInfo field, Mesh mesh, Material material)
        {
            Type type = field.FieldType;
            if (type == typeof(bool)) return true;
            if (type == typeof(float)) return 0.4321f;
            if (type == typeof(string)) return "x/" + field.Name;
            if (type == typeof(Material)) return material;
            if (type == typeof(Mesh)) return mesh;
            if (type == typeof(Vector3[])) return new[] { new Vector3(1f, 2f, 3f), new Vector3(4f, 5f, 6f) };
            if (type == typeof(bool[])) return new[] { true, false, true };
            if (type == typeof(CableSettings)) return new CableSettings { cableLength = 7.77f, seed = 4242, color = CableColor.Blue };
            if (type == typeof(List<CableControlPoint>))
            {
                return new List<CableControlPoint>
                {
                    new CableControlPoint { position = new Vector3(1f, 0f, 0f), pinned = true },
                    new CableControlPoint { position = new Vector3(2f, 0f, 1f), fastener = CableFastenerType.Clip, surfaceNormal = Vector3.up },
                };
            }
            Assert.Fail(field.Name + "：このテストが知らない型（" + type.Name + "）。NonDefault と Describe に足す");
            return null;
        }

        private static string Describe(object value)
        {
            if (value == null) return "null";
            if (value is UnityEngine.Object) return "object:" + ((UnityEngine.Object)value).GetInstanceID();
            if (value is Vector3[]) return "v3:" + ((Vector3[])value).Length + ":" + CableGolden.Hash((Vector3[])value, 1e5f);
            if (value is bool[]) return "bools:" + string.Join(",", Array.ConvertAll((bool[])value, b => b ? "1" : "0"));
            if (value is CableSettings) return JsonUtility.ToJson(value);
            if (value is List<CableControlPoint>)
            {
                var text = new StringBuilder();
                foreach (CableControlPoint cp in (List<CableControlPoint>)value) text.Append(JsonUtility.ToJson(cp)).Append('|');
                return text.ToString();
            }
            return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
        }

        private static readonly Regex INSTANCE_ID = new Regex("\"instanceID\":-?\\d+");

        /// <summary>
        /// 保存される中身を文字にしたもの（メッシュとマテリアルは入れない。マテリアルはツールが作るもので、fixture を開く所によって有ったり無かったりする）。
        /// 登録した端子は、参照の番号ではなく名前で入れる
        /// </summary>
        private static string DataText(CableData data)
        {
            var text = new StringBuilder();
            text.Append(INSTANCE_ID.Replace(JsonUtility.ToJson(data.settings), "\"instanceID\":0")).Append('\n');
            text.Append("custom=").Append(NameOf(data.settings.startCustomConnector)).Append('/').Append(NameOf(data.settings.endCustomConnector)).Append('\n');
            foreach (CableControlPoint cp in data.controlPoints) text.Append(JsonUtility.ToJson(cp)).Append('\n');
            text.Append("initial=").Append(data.initialPositions == null ? "null" : data.initialPositions.Length + ":" + CableGolden.Hash(data.initialPositions, 1e5f)).Append('\n');
            text.Append("positions=").Append(data.positions == null ? "null" : data.positions.Length + ":" + CableGolden.Hash(data.positions, 1e5f)).Append('\n');
            text.Append("anchor=").Append(Bits(data.anchorPinned)).Append('\n');
            text.Append("user=").Append(Bits(data.userPinned)).Append('\n');
            text.Append("from=").Append(data.fromPath).Append('\n');
            text.Append("to=").Append(data.toPath).Append('\n');
            text.Append("autoRouted=").Append(data.autoRouted).Append('\n');
            text.Append("route=").Append(data.routeJson).Append('\n');
            text.Append("autoLength=").Append(data.autoLength).Append('\n');
            text.Append("slack=").Append(data.lengthSlack.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
            text.Append("edited=").Append(data.shapeEdited).Append('\n');
            return text.ToString();
        }

        private static string NameOf(UnityEngine.Object o)
        {
            return o != null ? o.name : "-";
        }

        private static string Bits(bool[] values)
        {
            if (values == null) return "null";
            var text = new StringBuilder(values.Length);
            foreach (bool b in values) text.Append(b ? '1' : '0');
            return text.ToString();
        }
    }
}
#endif
