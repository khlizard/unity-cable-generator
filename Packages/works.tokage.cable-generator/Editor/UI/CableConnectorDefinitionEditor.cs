#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 登録した端子（CableConnectorDefinition）のインスペクター。
    /// 数値が合っているかを目で確かめられるように、メッシュにケーブル・機材の面・上の向きを重ねたプレビューを出す。
    /// </summary>
    [CustomEditor(typeof(CableConnectorDefinition))]
    public class CableConnectorDefinitionEditor : Editor
    {
        private const float PREVIEW_HEIGHT = 260f;
        private static readonly Color CABLE_COLOR = new Color(0.25f, 0.25f, 0.27f, 1f);
        private static readonly Color FACE_COLOR = new Color(0.3f, 0.6f, 1f, 0.3f);
        private static readonly Color UP_COLOR = new Color(0.3f, 0.85f, 0.35f, 1f);
        private static readonly Color BACKGROUND = new Color(0.16f, 0.16f, 0.17f, 1f);

        private PreviewRenderUtility preview;
        private Material cableMaterial;
        private Material faceMaterial;
        private Material upMaterial;
        private Material fallbackMaterial;
        private Mesh cylinder;
        private Mesh quad;
        private Mesh cube;
        private Vector2 orbit = new Vector2(-50f, 20f);

        private void OnDisable()
        {
            if (preview != null)
            {
                preview.Cleanup();
                preview = null;
            }
            DestroyImmediate(cableMaterial);
            DestroyImmediate(faceMaterial);
            DestroyImmediate(upMaterial);
            DestroyImmediate(fallbackMaterial);
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            Field("displayName", L.T("名前"));
            Field("mesh", L.T("メッシュ"));
            Field("materials", L.T("マテリアル"));
            Field("meshScale", L.T("メッシュの大きさの倍率"));
            Field("forwardAxis", L.T("機材へ向かう向き"));
            Field("upAxis", L.T("上になる向き"));
            Field("cableEntry", L.T("ケーブルが入る位置"));
            Field("seatLength", L.T("差し込みの長さ (mm)"));
            Field("maxCableDiameter", L.T("通せるケーブルの太さ (mm)"));
            serializedObject.ApplyModifiedProperties();
            var definition = (CableConnectorDefinition)target;

            EditorGUILayout.Space();
            DrawNotes(definition);
            if (!definition.IsUsable) return;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField(L.T("プレビュー"), EditorStyles.boldLabel);
            Rect rect = GUILayoutUtility.GetRect(200f, PREVIEW_HEIGHT, GUILayout.ExpandWidth(true));
            HandleDrag(rect);
            if (Event.current.type == EventType.Repaint) GUI.DrawTexture(rect, RenderPreview(rect, definition), ScaleMode.StretchToFill, false);
            EditorGUILayout.LabelField(L.T("灰色の棒：ケーブル　　青い板：機材の面（ここより先は機材の中）　　緑の棒：上"), EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField(L.T("ドラッグで回せます。ケーブルが端子の入口に入り、青い板が機材に当たる位置に来るように数値を合わせます。"), EditorStyles.wordWrappedMiniLabel);
        }

        private void Field(string path, string label)
        {
            SerializedProperty property = serializedObject.FindProperty(path);
            if (property != null) EditorGUILayout.PropertyField(property, new GUIContent(label, L.T(property.tooltip)), true);
        }

        private static void DrawNotes(CableConnectorDefinition definition)
        {
            if (definition.mesh == null)
            {
                EditorGUILayout.HelpBox(L.T("メッシュを入れてください。入れるまで、この端子は付きません。"), MessageType.Info);
                return;
            }
            if (!definition.IsUsable)
            {
                EditorGUILayout.HelpBox(L.T("このメッシュには頂点がありません。"), MessageType.Warning);
                return;
            }
            Mesh mesh = definition.mesh;
            int materialCount = definition.materials != null ? definition.materials.Length : 0;
            if (materialCount < mesh.subMeshCount)
            {
                EditorGUILayout.HelpBox(L.F("メッシュのサブメッシュは {0} つ、マテリアルは {1} つです。足りない所は、同梱の端子のマテリアルになります。", mesh.subMeshCount, materialCount), MessageType.Info);
            }
            else if (materialCount > mesh.subMeshCount)
            {
                EditorGUILayout.HelpBox(L.F("メッシュのサブメッシュは {0} つ、マテリアルは {1} つです。余ったマテリアルは使いません。", mesh.subMeshCount, materialCount), MessageType.Info);
            }
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                if (mesh.GetTopology(i) != MeshTopology.Triangles)
                {
                    EditorGUILayout.HelpBox(L.F("サブメッシュ {0} は三角形ではないので、合成されません。", i), MessageType.Warning);
                }
            }
            if (definition.AxesConflict)
            {
                EditorGUILayout.HelpBox(L.T("「機材へ向かう向き」と「上になる向き」に同じ軸が選ばれています。上になる向きを別の軸にしてください（今は、仮の向きで表示しています）。"), MessageType.Warning);
            }
            if (definition.seatLength <= 0f)
            {
                EditorGUILayout.HelpBox(L.T("差し込みの長さが 0 です。ケーブルの端点に、端子の入口が来ます。"), MessageType.Info);
            }

            // 大きさ。モデルの単位が合っていないと、ここで桁の違いに気づける
            Bounds bounds = LocalBounds(definition);
            Vector3 mm = bounds.size * 1000f;
            EditorGUILayout.LabelField(L.T("この設定での大きさ"), L.F("幅 {0:0.#} × 高さ {1:0.#} × 長さ {2:0.#} mm", mm.x, mm.y, mm.z));
            if (mm.z > 500f || mm.z < 2f)
            {
                EditorGUILayout.HelpBox(L.T("端子にしては大きさが極端です。「メッシュの大きさの倍率」を確かめてください（cm で作ったモデルなら 0.01）。"), MessageType.Warning);
            }
        }

        /// <summary>メッシュの座標を、端子の座標（原点 = ケーブルが入る点、+Z = 機材へ向かう向き、+Y = 上、単位 m）へ移す行列</summary>
        private static Matrix4x4 ToConnectorSpace(CableConnectorDefinition definition)
        {
            Vector3 forward = definition.Forward;
            Vector3 up = definition.Up;
            Vector3 right = Vector3.Cross(up, forward);
            var rotation = Matrix4x4.identity;
            rotation.SetRow(0, new Vector4(right.x, right.y, right.z, 0f));
            rotation.SetRow(1, new Vector4(up.x, up.y, up.z, 0f));
            rotation.SetRow(2, new Vector4(forward.x, forward.y, forward.z, 0f));
            float scale = Mathf.Max(definition.meshScale, 1e-6f);
            return Matrix4x4.Scale(Vector3.one * scale) * rotation * Matrix4x4.Translate(-definition.cableEntry);
        }

        private static Bounds LocalBounds(CableConnectorDefinition definition)
        {
            Matrix4x4 matrix = ToConnectorSpace(definition);
            Bounds source = definition.mesh.bounds;
            var bounds = new Bounds(matrix.MultiplyPoint3x4(source.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? source.min.x : source.max.x, (i & 2) == 0 ? source.min.y : source.max.y,
                    (i & 4) == 0 ? source.min.z : source.max.z);
                bounds.Encapsulate(matrix.MultiplyPoint3x4(corner));
            }
            return bounds;
        }

        private void HandleDrag(Rect rect)
        {
            int id = GUIUtility.GetControlID(FocusType.Passive);
            Event e = Event.current;
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (rect.Contains(e.mousePosition) && e.button == 0)
                    {
                        GUIUtility.hotControl = id;
                        e.Use();
                    }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id)
                    {
                        orbit.x += e.delta.x * 0.6f;
                        orbit.y = Mathf.Clamp(orbit.y + e.delta.y * 0.6f, -89f, 89f);
                        e.Use();
                        Repaint();
                    }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id)
                    {
                        GUIUtility.hotControl = 0;
                        e.Use();
                    }
                    break;
            }
        }

        private void EnsureResources()
        {
            if (preview == null)
            {
                preview = new PreviewRenderUtility();
                preview.camera.nearClipPlane = 0.001f;
                preview.camera.farClipPlane = 50f;
                preview.camera.fieldOfView = 30f;
                preview.camera.clearFlags = CameraClearFlags.SolidColor;
                preview.camera.backgroundColor = BACKGROUND;
                preview.lights[0].intensity = 1.3f;
                preview.lights[0].transform.rotation = Quaternion.Euler(40f, 40f, 0f);
                preview.lights[1].intensity = 0.8f;
                preview.ambientColor = new Color(0.45f, 0.45f, 0.45f, 1f);
            }
            if (cableMaterial == null) cableMaterial = ColorMaterial("Unlit/Color", CABLE_COLOR);
            if (upMaterial == null) upMaterial = ColorMaterial("Unlit/Color", UP_COLOR);
            if (faceMaterial == null) faceMaterial = ColorMaterial("Sprites/Default", FACE_COLOR);
            if (fallbackMaterial == null)
            {
                fallbackMaterial = new Material(Shader.Find("Standard")) { hideFlags = HideFlags.HideAndDontSave };
                fallbackMaterial.color = new Color(0.7f, 0.7f, 0.72f, 1f);
            }
            if (cylinder == null) cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            if (quad == null) quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            if (cube == null) cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        }

        private static Material ColorMaterial(string shaderName, Color color)
        {
            var material = new Material(Shader.Find(shaderName)) { hideFlags = HideFlags.HideAndDontSave };
            material.color = color;
            return material;
        }

        /// <summary>プレビューを描いて、その絵を返す（絵は次に描くまで有効）</summary>
        private Texture RenderPreview(Rect rect, CableConnectorDefinition definition)
        {
            EnsureResources();
            Matrix4x4 matrix = ToConnectorSpace(definition);
            Bounds bounds = LocalBounds(definition);
            float seat = definition.SeatLengthMeters;
            float cableDiameter = definition.maxCableDiameter > 0f ? definition.maxCableDiameter * 0.001f : 0.006f;
            float cableLength = Mathf.Max(bounds.size.z * 0.8f, 0.02f);
            float cross = Mathf.Max(bounds.size.x, bounds.size.y, cableDiameter);

            // 写す範囲：端子、後ろへ伸びるケーブル、機材の面
            var view = bounds;
            view.Encapsulate(new Vector3(0f, 0f, -cableLength));
            view.Encapsulate(new Vector3(0f, 0f, seat));
            float radius = Mathf.Max(view.extents.magnitude, 0.01f);

            preview.BeginPreview(rect, GUIStyle.none);
            Camera camera = preview.camera;
            Quaternion rotation = Quaternion.Euler(orbit.y, orbit.x, 0f);
            float distance = radius / Mathf.Sin(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.1f;
            camera.transform.rotation = rotation;
            camera.transform.position = view.center - rotation * Vector3.forward * distance;
            camera.nearClipPlane = Mathf.Max(distance - radius * 2f, 0.001f);
            camera.farClipPlane = distance + radius * 2f;

            // 端子
            Mesh mesh = definition.mesh;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                Material material = definition.MaterialAt(i);
                preview.DrawMesh(mesh, matrix, material != null ? material : fallbackMaterial, i);
            }
            // ケーブル（入口から後ろへ）。Unity の円柱は Y 向きで高さ 2、直径 1
            preview.DrawMesh(cylinder, Matrix4x4.TRS(new Vector3(0f, 0f, -cableLength * 0.5f), Quaternion.Euler(90f, 0f, 0f),
                new Vector3(cableDiameter, cableLength * 0.5f, cableDiameter)), cableMaterial, 0);
            // 上の向き
            float upLength = cross * 0.6f;
            float upThickness = Mathf.Max(cross * 0.04f, 0.0004f);
            preview.DrawMesh(cube, Matrix4x4.TRS(new Vector3(0f, bounds.max.y + upLength * 0.5f, bounds.center.z), Quaternion.identity,
                new Vector3(upThickness, upLength, upThickness)), upMaterial, 0);
            // 機材の面
            float faceSize = cross * 2.4f;
            preview.DrawMesh(quad, Matrix4x4.TRS(new Vector3(bounds.center.x, bounds.center.y, seat), Quaternion.identity,
                new Vector3(faceSize, faceSize, 1f)), faceMaterial, 0);

            camera.Render();
            return preview.EndPreview();
        }
    }
}
#endif
