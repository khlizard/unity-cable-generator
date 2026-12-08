#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 登録した端子（CableConnectorDefinition）の EditMode テスト。
    /// 端子のメッシュには、テストの中で作った箱を使う。
    /// </summary>
    public class CableCustomConnectorTests
    {
        private const string TEMP_FOLDER = "Assets/__CableGeneratorTestTemp";

        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < created.Count; i++)
            {
                // アセットにしたものは、フォルダごと消すので壊さない
                if (created[i] != null && !AssetDatabase.Contains(created[i])) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
            if (AssetDatabase.IsValidFolder(TEMP_FOLDER)) AssetDatabase.DeleteAsset(TEMP_FOLDER);
        }

        /// <summary>
        /// 箱のメッシュ。サブメッシュは 2 つ（0 = ±Z の面、1 = 残りの面）。UV と接線は入れない（無いメッシュも受け付けることを確かめる）
        /// </summary>
        private Mesh CreateBox(Vector3 min, Vector3 max)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var ends = new List<int>();
            var sides = new List<int>();
            Vector3 center = (min + max) * 0.5f;
            Vector3 half = (max - min) * 0.5f;
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
            for (int axis = 0; axis < 3; axis++)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    // 面の向き n に対して Cross(u, v) = n になる 2 軸
                    Vector3 n = axes[axis] * sign;
                    Vector3 u = axes[(axis + 1) % 3];
                    Vector3 v = axes[(axis + 2) % 3];
                    if (sign < 0) { Vector3 swap = u; u = v; v = swap; }
                    Vector3 c = center + Vector3.Scale(n, half);
                    Vector3 hu = Vector3.Scale(u, half);
                    Vector3 hv = Vector3.Scale(v, half);
                    int b = vertices.Count;
                    vertices.Add(c - hu - hv);
                    vertices.Add(c + hu - hv);
                    vertices.Add(c + hu + hv);
                    vertices.Add(c - hu + hv);
                    for (int i = 0; i < 4; i++) normals.Add(n);
                    List<int> target = axis == 2 ? ends : sides;
                    target.Add(b); target.Add(b + 1); target.Add(b + 2);
                    target.Add(b); target.Add(b + 2); target.Add(b + 3);
                }
            }
            var mesh = new Mesh { name = "TestConnectorBox" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(ends, 0);
            mesh.SetTriangles(sides, 1);
            mesh.RecalculateBounds();
            created.Add(mesh);
            return mesh;
        }

        private Material CreateMaterial(string name)
        {
            var material = new Material(Shader.Find("Standard")) { name = name };
            created.Add(material);
            return material;
        }

        /// <summary>+Z へ 50mm 伸びる箱（幅 12mm、高さ 8mm）。差し込みは 30mm、通せる太さは 8mm</summary>
        private CableConnectorDefinition CreateDefinition(params Material[] materials)
        {
            var definition = ScriptableObject.CreateInstance<CableConnectorDefinition>();
            definition.name = "TestConnector";
            definition.mesh = CreateBox(new Vector3(-0.006f, -0.004f, 0f), new Vector3(0.006f, 0.004f, 0.05f));
            definition.materials = materials;
            definition.seatLength = 30f;
            definition.maxCableDiameter = 8f;
            created.Add(definition);
            return definition;
        }

        private static CableMeshOptions Options(CableConnectorType start, CableConnectorDefinition startDefinition,
            CableConnectorType end, CableConnectorDefinition endDefinition)
        {
            return new CableMeshOptions
            {
                radius = 0.0025f, radialSegments = 8, sampleSpacing = 0f, simplifyTolerance = 0f, capRings = 0,
                startConnector = start, endConnector = end, connectorScale = 1f,
                startCustomConnector = startDefinition, endCustomConnector = endDefinition,
            };
        }

        private Mesh BuildStraight(CableMeshOptions options, out CableMeshStats stats)
        {
            var points = new[] { Vector3.zero, new Vector3(0.5f, 0, 0), new Vector3(1f, 0, 0) };
            Mesh mesh = CableMeshBuilder.Build(points, points.Length, options, null, out stats);
            created.Add(mesh);
            return mesh;
        }

        /// <summary>サブメッシュ first から last まで（last を省くと最後まで）が使う頂点の範囲</summary>
        private static Bounds SubMeshBounds(Mesh mesh, int first, int last = -1)
        {
            Vector3[] vertices = mesh.vertices;
            bool any = false;
            var bounds = new Bounds();
            if (last < 0) last = mesh.subMeshCount - 1;
            for (int sub = first; sub <= last; sub++)
            {
                int[] triangles = mesh.GetTriangles(sub);
                for (int i = 0; i < triangles.Length; i++)
                {
                    Vector3 p = vertices[triangles[i]];
                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
                    else bounds.Encapsulate(p);
                }
            }
            Assert.IsTrue(any, "端子の頂点がありません");
            return bounds;
        }

        [Test]
        public void Custom_OneEnd_IsMergedPerMaterial_AndSeatsOnEndpoint()
        {
            Material m1 = CreateMaterial("M1");
            Material m2 = CreateMaterial("M2");
            CableConnectorDefinition definition = CreateDefinition(m1, m2);
            CableMeshStats stats;
            Mesh mesh = BuildStraight(Options(CableConnectorType.None, null, CableConnectorType.Custom, definition), out stats);

            // ケーブル、端子の 1 つ目のマテリアル、2 つ目のマテリアル
            Assert.AreEqual(3, mesh.subMeshCount);
            Assert.AreEqual(1, stats.connectorCount);
            Assert.AreEqual(12, mesh.GetTriangles(1).Length);
            Assert.AreEqual(24, mesh.GetTriangles(2).Length);
            Assert.AreEqual(mesh.vertexCount, mesh.uv.Length);
            Assert.AreEqual(mesh.vertexCount, mesh.tangents.Length);

            // ケーブルは、端子に隠れるぶん（差し込み 30mm − 3mm）だけ短くなる
            Assert.AreEqual(1f - 0.027f, stats.length, 1e-4f);

            // 端点（x = 1）が機材の面。箱は 50mm なので、30mm 手前から 20mm 先まで
            Bounds bounds = SubMeshBounds(mesh, 1);
            Assert.AreEqual(0.97f, bounds.min.x, 1e-4f);
            Assert.AreEqual(1.02f, bounds.max.x, 1e-4f);

            var layout = new List<Material>();
            bool hasBuiltin;
            CableMeshBuilder.GetConnectorLayout(CableConnectorType.None, null, CableConnectorType.Custom, definition, out hasBuiltin, layout);
            Assert.IsFalse(hasBuiltin);
            Assert.AreEqual(2, layout.Count);
            Assert.AreSame(m1, layout[0]);
            Assert.AreSame(m2, layout[1]);
        }

        [Test]
        public void Custom_BothEnds_SameDefinition_SharesSubMeshes()
        {
            CableConnectorDefinition definition = CreateDefinition(CreateMaterial("M1"), CreateMaterial("M2"));
            CableMeshStats stats;
            Mesh mesh = BuildStraight(Options(CableConnectorType.Custom, definition, CableConnectorType.Custom, definition), out stats);
            Assert.AreEqual(3, mesh.subMeshCount);
            Assert.AreEqual(2, stats.connectorCount);
            Assert.AreEqual(24, mesh.GetTriangles(1).Length);
            Assert.AreEqual(48, mesh.GetTriangles(2).Length);
            Bounds bounds = SubMeshBounds(mesh, 1);
            Assert.AreEqual(-0.02f, bounds.min.x, 1e-4f);
            Assert.AreEqual(1.02f, bounds.max.x, 1e-4f);
        }

        [Test]
        public void Custom_SameMaterialOnEverySubMesh_BecomesOneSubMesh()
        {
            Material m1 = CreateMaterial("M1");
            CableConnectorDefinition definition = CreateDefinition(m1, m1);
            CableMeshStats stats;
            Mesh mesh = BuildStraight(Options(CableConnectorType.Custom, definition, CableConnectorType.None, null), out stats);
            Assert.AreEqual(2, mesh.subMeshCount);
            Assert.AreEqual(36, mesh.GetTriangles(1).Length);
        }

        [Test]
        public void Custom_MixedWithBundled_BundledComesFirst()
        {
            Material m1 = CreateMaterial("M1");
            Material m2 = CreateMaterial("M2");
            CableConnectorDefinition definition = CreateDefinition(m1, m2);
            CableMeshStats stats;
            Mesh mesh = BuildStraight(Options(CableConnectorType.Custom, definition, CableConnectorType.Rca, null), out stats);
            Assert.AreEqual(4, mesh.subMeshCount);
            Assert.AreEqual(2, stats.connectorCount);
            // 2 つ目は同梱の端子（終点側）、3 つ目からが登録した端子（始点側）
            Assert.That(SubMeshBounds(mesh, 1, 1).min.x, Is.GreaterThan(0.9f));
            Assert.That(mesh.GetTriangles(1).Length, Is.GreaterThan(300));
            Assert.AreEqual(12, mesh.GetTriangles(2).Length);
            Assert.AreEqual(24, mesh.GetTriangles(3).Length);
            Assert.That(SubMeshBounds(mesh, 2).max.x, Is.LessThan(0.1f));
        }

        [Test]
        public void Custom_AxisSettings_TurnTheMeshWithoutMirroring()
        {
            // +X が機材へ向かう向き、+Z が上のモデル。上側（+Z）にだけ 10mm 出ている
            CableConnectorDefinition definition = CreateDefinition(CreateMaterial("M1"), CreateMaterial("M2"));
            definition.mesh = CreateBox(new Vector3(0.01f, -0.002f, 0f), new Vector3(0.06f, 0.002f, 0.01f));
            definition.forwardAxis = CableConnectorAxis.PlusX;
            definition.upAxis = CableConnectorAxis.PlusZ;
            definition.cableEntry = new Vector3(0.01f, 0f, 0f);
            CableMeshStats stats;
            Mesh mesh = BuildStraight(Options(CableConnectorType.None, null, CableConnectorType.Custom, definition), out stats);

            Vector3 axis = Vector3.right;
            Vector3 up = CableConnectorBuilder.RollBaseUp(axis);
            Vector3 right = Vector3.Cross(up, axis);
            Vector3 endpoint = new Vector3(1f, 0, 0);
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            float minUp = float.MaxValue, maxUp = float.MinValue, minRight = float.MaxValue, maxRight = float.MinValue;
            float minAxis = float.MaxValue, maxAxis = float.MinValue;
            Vector3 boxCenter = endpoint + axis * (0.025f - 0.03f) + up * 0.005f;
            for (int sub = 1; sub < mesh.subMeshCount; sub++)
            {
                int[] triangles = mesh.GetTriangles(sub);
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    Vector3 a = vertices[triangles[i]];
                    Vector3 b = vertices[triangles[i + 1]];
                    Vector3 c = vertices[triangles[i + 2]];
                    // 裏返っていない：面は箱の外を向き、頂点の法線も同じ側
                    Vector3 face = Vector3.Cross(b - a, c - a);
                    Assert.That(Vector3.Dot(face, (a + b + c) / 3f - boxCenter), Is.GreaterThan(0f));
                    Assert.That(Vector3.Dot(face, normals[triangles[i]]), Is.GreaterThan(0f));
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 d = vertices[triangles[i + k]] - endpoint;
                        minUp = Mathf.Min(minUp, Vector3.Dot(d, up)); maxUp = Mathf.Max(maxUp, Vector3.Dot(d, up));
                        minRight = Mathf.Min(minRight, Vector3.Dot(d, right)); maxRight = Mathf.Max(maxRight, Vector3.Dot(d, right));
                        minAxis = Mathf.Min(minAxis, Vector3.Dot(d, axis)); maxAxis = Mathf.Max(maxAxis, Vector3.Dot(d, axis));
                    }
                }
            }
            Assert.AreEqual(0f, minUp, 1e-4f);
            Assert.AreEqual(0.01f, maxUp, 1e-4f);
            Assert.AreEqual(-0.002f, minRight, 1e-4f);
            Assert.AreEqual(0.002f, maxRight, 1e-4f);
            Assert.AreEqual(-0.03f, minAxis, 1e-4f);
            Assert.AreEqual(0.02f, maxAxis, 1e-4f);
        }

        [Test]
        public void Custom_Roll_TurnsAroundTheAxis()
        {
            CableConnectorDefinition definition = CreateDefinition(CreateMaterial("M1"), CreateMaterial("M2"));
            CableMeshOptions options = Options(CableConnectorType.None, null, CableConnectorType.Custom, definition);
            CableMeshStats stats;
            Bounds flat = SubMeshBounds(BuildStraight(options, out stats), 1);
            options.endConnectorRoll = 90f;
            Bounds turned = SubMeshBounds(BuildStraight(options, out stats), 1);
            // 幅 12mm × 高さ 8mm の箱が、90 度で入れ替わる
            Vector3 up = CableConnectorBuilder.RollBaseUp(Vector3.right);
            Vector3 right = Vector3.Cross(up, Vector3.right);
            float flatUp = Mathf.Abs(Vector3.Dot(flat.size, up)), flatRight = Mathf.Abs(Vector3.Dot(flat.size, right));
            float turnedUp = Mathf.Abs(Vector3.Dot(turned.size, up)), turnedRight = Mathf.Abs(Vector3.Dot(turned.size, right));
            Assert.AreEqual(0.008f, flatUp, 1e-4f);
            Assert.AreEqual(0.012f, flatRight, 1e-4f);
            Assert.AreEqual(0.012f, turnedUp, 1e-4f);
            Assert.AreEqual(0.008f, turnedRight, 1e-4f);
        }

        [Test]
        public void Custom_ThickCable_ScalesUp_AndMeshScaleApplies()
        {
            CableConnectorDefinition definition = CreateDefinition(CreateMaterial("M1"), CreateMaterial("M2"));
            // 通せる太さ 8mm に対して 16mm のケーブル → 2 倍
            Assert.AreEqual(2f, CableConnectorBuilder.GetEffectiveScale(CableConnectorType.Custom, definition, 1f, 0.008f), 1e-5f);
            Assert.AreEqual(0.06f, CableConnectorBuilder.GetSeatLength(CableConnectorType.Custom, definition, 1f, 0.008f), 1e-5f);
            CableMeshOptions options = Options(CableConnectorType.None, null, CableConnectorType.Custom, definition);
            options.radius = 0.008f;
            CableMeshStats stats;
            Bounds bounds = SubMeshBounds(BuildStraight(options, out stats), 1);
            Assert.AreEqual(0.94f, bounds.min.x, 1e-4f);
            Assert.AreEqual(1.04f, bounds.max.x, 1e-4f);

            // 通せる太さが 0 なら、大きくしない
            definition.maxCableDiameter = 0f;
            Assert.AreEqual(1f, CableConnectorBuilder.GetEffectiveScale(CableConnectorType.Custom, definition, 1f, 0.008f), 1e-5f);

            // メッシュの倍率（cm のモデルを 0.01 倍、など）。差し込みの長さは mm のまま
            definition.maxCableDiameter = 8f;
            definition.mesh = CreateBox(new Vector3(-0.6f, -0.4f, 0f), new Vector3(0.6f, 0.4f, 5f));
            definition.meshScale = 0.01f;
            options.radius = 0.0025f;
            bounds = SubMeshBounds(BuildStraight(options, out stats), 1);
            Assert.AreEqual(0.97f, bounds.min.x, 1e-4f);
            Assert.AreEqual(1.02f, bounds.max.x, 1e-4f);
        }

        [Test]
        public void Custom_WithoutUsableDefinition_IsNoConnector()
        {
            CableMeshStats stats;
            Mesh mesh = BuildStraight(Options(CableConnectorType.Custom, null, CableConnectorType.Custom, null), out stats);
            Assert.AreEqual(1, mesh.subMeshCount);
            Assert.AreEqual(0, stats.connectorCount);
            Assert.AreEqual(1f, stats.length, 1e-4f);

            // メッシュの入っていない定義も同じ
            var empty = ScriptableObject.CreateInstance<CableConnectorDefinition>();
            created.Add(empty);
            mesh = BuildStraight(Options(CableConnectorType.Custom, empty, CableConnectorType.None, null), out stats);
            Assert.AreEqual(1, mesh.subMeshCount);

            var settings = new CableSettings { startConnector = CableConnectorType.Custom, startCustomConnector = empty };
            Assert.AreEqual(CableConnectorType.None, settings.ResolvedConnector(true));
            Assert.IsFalse(settings.HasConnector);
            Assert.AreEqual(0f, settings.ConnectorSeatLength(true));
        }

        [Test]
        public void Custom_Settings_PassDefinitionAndName()
        {
            CableConnectorDefinition definition = CreateDefinition(CreateMaterial("M1"), CreateMaterial("M2"));
            definition.displayName = "自作の端子";
            var settings = new CableSettings { endConnector = CableConnectorType.Custom, endCustomConnector = definition };
            Assert.IsTrue(settings.HasConnector);
            Assert.AreEqual(CableConnectorType.Custom, settings.ResolvedConnector(false));
            Assert.AreEqual("自作の端子", settings.ConnectorDisplayName(false));
            Assert.AreEqual(0.03f, settings.ConnectorSeatLength(false), 1e-5f);
            CableMeshOptions options = settings.ToMeshOptions();
            Assert.AreSame(definition, options.endCustomConnector);
            Assert.AreSame(definition, settings.Clone().endCustomConnector);
            // 名前を入れていなければ、アセットの名前
            definition.displayName = "";
            Assert.AreEqual("TestConnector", settings.ConnectorDisplayName(false));
        }

        [Test]
        public void Custom_EmptyMaterialSlot_UsesBundledConnectorMaterial()
        {
            Material m1 = CreateMaterial("M1");
            CableConnectorDefinition definition = CreateDefinition(m1);   // 2 つ目のサブメッシュはマテリアルなし
            var data = ScriptableObject.CreateInstance<CableData>();
            created.Add(data);
            data.settings.startConnector = CableConnectorType.Custom;
            data.settings.startCustomConnector = definition;
            CableMeshStats stats;
            Mesh mesh = BuildStraight(data.settings.ToMeshOptions(), out stats);
            Assert.AreEqual(3, mesh.subMeshCount);
            Material[] materials = CablePipeline.GetMaterials(data, mesh);
            Assert.AreEqual(3, materials.Length);
            Assert.AreSame(m1, materials[1]);
            Assert.IsNotNull(materials[2]);
            Assert.AreNotSame(materials[0], materials[2]);
        }

        [Test]
        public void Custom_Bake_Reload_Update_KeepsDefinitionAndMaterials()
        {
            if (!AssetDatabase.IsValidFolder(TEMP_FOLDER)) AssetDatabase.CreateFolder("Assets", "__CableGeneratorTestTemp");
            Material m1 = CreateMaterial("M1");
            Material m2 = CreateMaterial("M2");
            CableConnectorDefinition definition = CreateDefinition(m1, m2);
            AssetDatabase.CreateAsset(m1, TEMP_FOLDER + "/M1.mat");
            AssetDatabase.CreateAsset(m2, TEMP_FOLDER + "/M2.mat");
            AssetDatabase.CreateAsset(definition.mesh, TEMP_FOLDER + "/Box.asset");
            AssetDatabase.CreateAsset(definition, TEMP_FOLDER + "/TestConnector.asset");
            string definitionGuid = AssetDatabase.AssetPathToGUID(TEMP_FOLDER + "/TestConnector.asset");
            Assert.IsTrue(definition == CableConnectorDefinition.Load(definitionGuid));

            var data = ScriptableObject.CreateInstance<CableData>();
            created.Add(data);
            data.settings.cableLength = 1.5f;
            data.settings.seed = 5;
            data.settings.environmentCollision = false;
            data.settings.useFloorPlane = true;
            data.settings.floorHeight = 0f;
            data.settings.diameter = 0.005f;
            data.settings.startConnector = CableConnectorType.Custom;
            data.settings.startCustomConnector = definition;
            data.settings.endConnector = CableConnectorType.Rca;
            float r = data.settings.Radius;
            data.EnsureEndpoints(new Vector3(2, r, 3), new Vector3(3, r, 3));
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);

            GameObject go = null;
            try
            {
                CableData asset;
                go = CableAssetBaker.BakeNew(data, TEMP_FOLDER, "TestCustom", out asset);
                Assert.IsNotNull(go);
                var renderer = go.GetComponent<MeshRenderer>();
                var filter = go.GetComponent<MeshFilter>();
                // ケーブル、同梱の端子（RCA）、登録した端子のマテリアル 2 つ
                Assert.AreEqual(4, filter.sharedMesh.subMeshCount);
                Assert.AreEqual(4, renderer.sharedMaterials.Length);
                Assert.IsTrue(m1 == renderer.sharedMaterials[2], "3 つ目は M1");
                Assert.IsTrue(m2 == renderer.sharedMaterials[3], "4 つ目は M2");

                // 保存したファイルに、定義への参照が書かれている
                string text = File.ReadAllText(AssetDatabase.GetAssetPath(asset));
                StringAssert.Contains(definitionGuid, text);

                // 読み込み直しても定義が残り、同梱の端子を外すとマテリアルは 3 つになる
                var loaded = ScriptableObject.CreateInstance<CableData>();
                created.Add(loaded);
                CableAssetBaker.LoadToWorking(asset, go, loaded);
                Assert.AreEqual(CableConnectorType.Custom, loaded.settings.startConnector);
                Assert.IsTrue(definition == loaded.settings.startCustomConnector);
                loaded.settings.endConnector = CableConnectorType.None;
                Assert.IsTrue(CableAssetBaker.BakeUpdate(loaded, asset, go));
                Assert.AreEqual(3, filter.sharedMesh.subMeshCount);
                Assert.AreEqual(3, renderer.sharedMaterials.Length);
                Assert.IsTrue(m1 == renderer.sharedMaterials[1], "2 つ目は M1");
                Assert.IsTrue(m2 == renderer.sharedMaterials[2], "3 つ目は M2");

                // 定義を外すと、端子なしに戻る
                loaded.settings.startCustomConnector = null;
                Assert.IsTrue(CableAssetBaker.BakeUpdate(loaded, asset, go));
                Assert.AreEqual(1, filter.sharedMesh.subMeshCount);
                Assert.AreEqual(1, renderer.sharedMaterials.Length);
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Custom_Definition_AxesFallBackWhenSame()
        {
            var definition = ScriptableObject.CreateInstance<CableConnectorDefinition>();
            created.Add(definition);
            definition.forwardAxis = CableConnectorAxis.MinusY;
            definition.upAxis = CableConnectorAxis.PlusY;
            Assert.IsTrue(definition.AxesConflict);
            Assert.AreEqual(0f, Vector3.Dot(definition.Forward, definition.Up), 1e-6f);
            definition.upAxis = CableConnectorAxis.MinusZ;
            Assert.IsFalse(definition.AxesConflict);
            Assert.AreEqual(Vector3.back, definition.Up);
        }
    }
}
#endif
