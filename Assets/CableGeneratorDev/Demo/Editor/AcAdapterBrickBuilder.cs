#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 同梱の小物「AC アダプター」（途中に箱がある形の、箱）のメッシュとプレハブを作り直す道具。
    /// ほかの小物は Blender で作った fbx だが、この箱は単純な形なので、ここでメッシュを組み立てて .asset に保存する。
    /// 形を変えたら、バッチモードで回す：
    ///   Unity.exe -batchmode -quit -projectPath . -executeMethod TokageWorks.AcAdapterBrickBuilder.Build
    /// メッシュとプレハブは同じファイルに上書きするので、guid（置いてあるシーンからの参照）は変わらない。
    /// </summary>
    public static class AcAdapterBrickBuilder
    {
        public const string NAME = "AcAdapterBrick";
        // 箱（m）。原点は底の面の中心。長い向きが X。-X の端に AC の入口（IEC C14 の形の穴）、+X の端から DC のコードが出る
        public const float LENGTH = 0.110f;
        public const float WIDTH = 0.050f;
        public const float HEIGHT = 0.030f;
        public const float BUSH_LENGTH = 0.014f;
        private const float EDGE = 0.005f;
        private const float CHAMFER = 0.003f;

        // 小物のパレット（Props/Textures/PropsPalette.png。16 px の升目）の色の位置
        private static readonly Vector2 UV_BODY = Cell(1, 0);
        private static readonly Vector2 UV_BUSH = Cell(0, 0);
        private static readonly Vector2 UV_HOLE = Cell(3, 2);
        private static readonly Vector2 UV_PIN = Cell(0, 2);
        private static readonly Vector2 UV_LED = Cell(3, 1);
        private static readonly Vector2 UV_LABEL = Cell(4, 0);

        private static Vector2 Cell(int column, int rowFromBottom)
        {
            return new Vector2((column * 16 + 8) / 128f, (rowFromBottom * 16 + 8) / 128f);
        }

        public static void Build()
        {
            string folder = CablePaths.PropFolder;
            string meshPath = folder + "/" + NAME + ".asset";
            string prefabPath = folder + "/" + NAME + ".prefab";

            Mesh built = BuildMesh();
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null)
            {
                AssetDatabase.CreateAsset(built, meshPath);
                mesh = built;
            }
            else
            {
                EditorUtility.CopySerialized(built, mesh);
                mesh.name = NAME;
                EditorUtility.SetDirty(mesh);
                Object.DestroyImmediate(built);
            }

            var material = AssetDatabase.LoadAssetAtPath<Material>(folder + "/Materials/CableProps_Paint.mat");
            var root = new GameObject(NAME, typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                root.GetComponent<MeshFilter>().sharedMesh = mesh;
                root.GetComponent<MeshRenderer>().sharedMaterial = material;
                // つなぐ先：+Z がケーブルの出ていく向き、+Y が上
                AddPort(root.transform, "Port_AC [IEC C13]", new Vector3(-LENGTH * 0.5f, HEIGHT * 0.5f, 0f), Vector3.left);
                AddPort(root.transform, "Port_DC", new Vector3(LENGTH * 0.5f + BUSH_LENGTH, HEIGHT * 0.5f, 0f), Vector3.right);
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("AcAdapterBrickBuilder: " + meshPath + "（頂点 " + mesh.vertexCount + "、三角形 " + mesh.triangles.Length / 3 + "）と " + prefabPath + " を作りました");
        }

        private static void AddPort(Transform parent, string name, Vector3 position, Vector3 outward)
        {
            var port = new GameObject(name).transform;
            port.SetParent(parent, false);
            port.localPosition = position;
            port.localRotation = Quaternion.LookRotation(outward, Vector3.up);
        }

        public static Mesh BuildMesh()
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            float half = LENGTH * 0.5f;
            Vector3 center = new Vector3(0f, HEIGHT * 0.5f, 0f);

            // 箱：角を丸めた断面（Y-Z）を X へ伸ばし、両端を少しすぼめてふさぐ
            List<Vector2> profile = RoundedRect(WIDTH * 0.5f, HEIGHT * 0.5f, EDGE, 4);
            float inset = 1f - CHAMFER / (HEIGHT * 0.5f);
            Loft(vertices, uvs, triangles, profile, center, new[] { -half, -half + CHAMFER, half - CHAMFER, half }, new[] { inset, 1f, 1f, inset }, UV_BODY);
            Cap(vertices, uvs, triangles, profile, center, -half, inset, false, UV_BODY);
            Cap(vertices, uvs, triangles, profile, center, half, inset, true, UV_BODY);

            // AC の入口（-X の面）：黒いくぼみに見える板と、中の 3 本のピン
            const float FACE = 0.0003f;
            List<Vector2> inlet = RoundedRect(0.0125f, 0.0085f, 0.002f, 2);
            Cap(vertices, uvs, triangles, inlet, center, -half - FACE, 1f, false, UV_HOLE);
            List<Vector2> pin = RoundedRect(0.0018f, 0.0008f, 0.0003f, 1);
            foreach (Vector2 offset in new[] { new Vector2(-0.007f, -0.002f), new Vector2(0f, 0.002f), new Vector2(0.007f, -0.002f) })
            {
                Cap(vertices, uvs, triangles, pin, center + new Vector3(0f, offset.y, offset.x), -half - FACE * 2f, 1f, false, UV_PIN);
            }

            // DC のコードが出るブッシュ（+X の面）：先へ細くなる段つきの筒
            List<Vector2> circle = Circle(12);
            Loft(vertices, uvs, triangles, circle, center,
                new[] { half, half + 0.004f, half + 0.004f, half + 0.009f, half + 0.009f, half + BUSH_LENGTH },
                new[] { 0.0052f, 0.0052f, 0.0044f, 0.0044f, 0.0036f, 0.0030f }, UV_BUSH);
            Cap(vertices, uvs, triangles, circle, center, half + BUSH_LENGTH, 0.0030f, true, UV_BUSH);

            // 上の面：通電のランプと、銘板
            Quad(vertices, uvs, triangles, new Vector3(half - 0.016f, HEIGHT + FACE, 0f), new Vector3(0.0025f, 0f, 0f), new Vector3(0f, 0f, 0.0012f), UV_LED);
            Quad(vertices, uvs, triangles, new Vector3(-0.012f, HEIGHT + FACE, 0f), new Vector3(0.030f, 0f, 0f), new Vector3(0f, 0f, 0.014f), UV_LABEL);

            var mesh = new Mesh { name = NAME };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>断面（x が Z、y が Y）。正面（+X）から見て反時計回り</summary>
        private static List<Vector2> RoundedRect(float halfWidth, float halfHeight, float radius, int cornerSegments)
        {
            var points = new List<Vector2>();
            Vector2[] centers =
            {
                new Vector2(halfWidth - radius, halfHeight - radius), new Vector2(-halfWidth + radius, halfHeight - radius),
                new Vector2(-halfWidth + radius, -halfHeight + radius), new Vector2(halfWidth - radius, -halfHeight + radius),
            };
            for (int c = 0; c < 4; c++)
            {
                for (int i = 0; i <= cornerSegments; i++)
                {
                    float angle = (c * 90f + 90f * i / cornerSegments) * Mathf.Deg2Rad;
                    points.Add(centers[c] + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
                }
            }
            return points;
        }

        private static List<Vector2> Circle(int segments)
        {
            var points = new List<Vector2>();
            for (int i = 0; i < segments; i++)
            {
                float angle = 2f * Mathf.PI * i / segments;
                points.Add(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)));
            }
            return points;
        }

        private static Vector3 Place(Vector3 center, float x, Vector2 point, float scale)
        {
            // 断面の x を -Z に置くと、+X から見て反時計回りになる
            return new Vector3(x, center.y + point.y * scale, center.z - point.x * scale);
        }

        /// <summary>断面を、x の並びと倍率の並びでつないだ側面。x と倍率が同じ隣どうし（段）は、頂点を分けて角を立てる</summary>
        private static void Loft(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles, List<Vector2> profile, Vector3 center,
            float[] xs, float[] scales, Vector2 uv)
        {
            int n = profile.Count;
            for (int ring = 0; ring + 1 < xs.Length; ring++)
            {
                int start = vertices.Count;
                for (int side = 0; side < 2; side++)
                {
                    for (int i = 0; i < n; i++)
                    {
                        vertices.Add(Place(center, xs[ring + side], profile[i], scales[ring + side]));
                        uvs.Add(uv);
                    }
                }
                for (int i = 0; i < n; i++)
                {
                    int a = start + i, b = start + (i + 1) % n, c = a + n, d = b + n;
                    triangles.Add(a); triangles.Add(c); triangles.Add(b);
                    triangles.Add(b); triangles.Add(c); triangles.Add(d);
                }
            }
        }

        /// <summary>断面でふさぐ面。front なら +X を向く</summary>
        private static void Cap(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles, List<Vector2> profile, Vector3 center,
            float x, float scale, bool front, Vector2 uv)
        {
            int start = vertices.Count;
            vertices.Add(new Vector3(x, center.y, center.z));
            uvs.Add(uv);
            int n = profile.Count;
            for (int i = 0; i < n; i++)
            {
                vertices.Add(Place(center, x, profile[i], scale));
                uvs.Add(uv);
            }
            for (int i = 0; i < n; i++)
            {
                int a = start + 1 + i, b = start + 1 + (i + 1) % n;
                if (front) { triangles.Add(start); triangles.Add(a); triangles.Add(b); }
                else { triangles.Add(start); triangles.Add(b); triangles.Add(a); }
            }
        }

        /// <summary>上を向いた四角（中心と、X・Z の半分の辺）</summary>
        private static void Quad(List<Vector3> vertices, List<Vector2> uvs, List<int> triangles, Vector3 center, Vector3 halfX, Vector3 halfZ, Vector2 uv)
        {
            int start = vertices.Count;
            vertices.Add(center - halfX - halfZ);
            vertices.Add(center - halfX + halfZ);
            vertices.Add(center + halfX + halfZ);
            vertices.Add(center + halfX - halfZ);
            for (int i = 0; i < 4; i++) uvs.Add(uv);
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
        }
    }
}
#endif
