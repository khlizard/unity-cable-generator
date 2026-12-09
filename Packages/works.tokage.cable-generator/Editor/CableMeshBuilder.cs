#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;

namespace TokageWorks
{
    /// <summary>ケーブルメッシュ生成のオプション。</summary>
    [Serializable]
    public struct CableMeshOptions
    {
        public float radius;            // ケーブル半径 (m)
        public int radialSegments;      // 円周の分割数（3 以上にクランプ）
        public float sampleSpacing;     // 中心線を再サンプルする間隔 (m)。0 以下なら再サンプルしない
        public float simplifyTolerance; // 間引きの許容ずれ (m)。0 以下なら間引かない
        public float maxBendAngle;      // 間引いたあと、1 か所で折れてよい角度（度）。0 以下なら角度では見ない
        public int capRings;            // 端のキャップ。0 = 平らな円盤、1 以上 = ドーム（リング数）
        public float capHeight;         // ドームの高さ（半径に対する比）
        public bool generateUv2;        // true なら UV2 を生成する
        public CableConnectorType startConnector;   // 始点側の端子
        public CableConnectorType endConnector;     // 終点側の端子
        public float connectorScale;                // 端子の倍率（0 以下は 1 とみなす）
        public float startConnectorRoll;            // 始点側の端子の、軸まわりの回転（度）
        public float endConnectorRoll;              // 終点側の端子の、軸まわりの回転（度）
        public Vector3 startInsertAxis;             // 始点側のL字の端子を、機材へ挿す向き。ゼロなら向き指定を使わない（L字以外では使わない）
        public Vector3 endInsertAxis;               // 終点側のL字の端子を、機材へ挿す向き。ゼロなら向き指定を使わない（L字以外では使わない）
        public CableConnectorDefinition startCustomConnector;   // 始点側が「登録した端子」のときの定義
        public CableConnectorDefinition endCustomConnector;     // 終点側が「登録した端子」のときの定義
        // カール（らせん）。coilRadius が 0 ならカールしない。radius は線の半径として使う
        public float coilRadius;             // 中心線から、らせんの線の中心までの距離 (m)
        public float coilPitch;              // 1 巻きで中心線に沿って進む長さ (m)
        public float coilStraightLength;     // 両端の、カールしない長さ (m)
        public int coilPointsPerTurn;        // 1 巻きの点の数
        public int coilRadialSegments;       // カールの線の、円周の分割数
        public bool coilNormalMap;           // 試作：らせんを形で作らず、太い管にしてノーマルマップで描く（カールの部分は最後のサブメッシュ）
        // 3 本並び。radius は 1 本の線の半径として使う。L字・登録した端子とカールでは使えない（そのときは 1 本のまま）
        public bool tripleCord;              // true なら、中心線のまわりに 3 本の線を平たく並べて描く（黄・白・赤の順）
        public float tripleSplitLength;      // 両端から、3 本に分かれる区間の長さ (m)
        public float tripleJackPitch;        // 端の 3 つの端子の間隔 (m)
        public bool tripleColorCords;        // true なら、線を黄・白・赤のサブメッシュに分ける（false なら線は 1 つのサブメッシュ）
    }

    /// <summary>生成したメッシュの統計情報。</summary>
    public struct CableMeshStats
    {
        public int vertexCount;
        public int triangleCount;
        public float length;    // メッシュにした中心線の長さ (m)。端子に隠れるぶんは含まない
        public int connectorCount;  // 付けた端子の数
    }

    /// <summary>中心線の点列から太さ一定のチューブメッシュを作る。</summary>
    public static class CableMeshBuilder
    {
        private const float MIN_RADIUS = 1e-5f;
        private const float DUPLICATE_DISTANCE = 1e-7f;
        private const float MIN_SPACING = 1e-4f;
        private const float MIN_ANGLE_SPACING = 0.001f;
        private const int MIN_RADIAL_SEGMENTS = 3;
        private const int MAX_CAP_RINGS = 64;

        // 作業用バッファ（GC 抑制のため使い回す。スレッドセーフではない）
        private static readonly List<Vector3> dedupBuffer = new List<Vector3>();
        private static readonly List<Vector3> denseBuffer = new List<Vector3>();
        private static readonly List<Vector3> centerBuffer = new List<Vector3>();
        private static readonly List<Vector3> simplifyTemp = new List<Vector3>();
        private static readonly List<bool> keepBuffer = new List<bool>();
        private static readonly List<float> turnBuffer = new List<float>();
        private static readonly List<int> stackBuffer = new List<int>();
        private static readonly List<Vector3> tangentFrames = new List<Vector3>();
        private static readonly List<Vector3> normalFrames = new List<Vector3>();
        private static readonly List<float> arcLengths = new List<float>();
        private static readonly List<Vector3> vertexBuffer = new List<Vector3>();
        private static readonly List<Vector3> normalBuffer = new List<Vector3>();
        private static readonly List<Vector4> tangentBuffer = new List<Vector4>();
        private static readonly List<Vector2> uvBuffer = new List<Vector2>();
        private static readonly List<int> triangleBuffer = new List<int>();
        private static readonly List<int> connectorTriangleBuffer = new List<int>();
        // 試作：カールを太い管で描くときの、カールの部分のサブメッシュと、輪ごとの頂点の始まり
        private static readonly List<int> coilTriangleBuffer = new List<int>();
        private static readonly List<int> ringMainBuffer = new List<int>();
        private static readonly List<int> ringCoilBuffer = new List<int>();
        private static readonly List<bool> ringInCoilBuffer = new List<bool>();
        // 登録した端子のサブメッシュ（マテリアルごとに 1 つ）
        private static readonly List<Material> customMaterialBuffer = new List<Material>();
        private static readonly List<List<int>> customTriangleBuffers = new List<List<int>>();
        private static readonly List<List<int>> customTargetBuffer = new List<List<int>>();
        // 端子を付けたあとに、ケーブルとして最低限残す長さ (m)
        private const float MIN_LENGTH_WITH_CONNECTORS = 0.01f;

        /// <summary>中心線を centripetal Catmull-Rom で再サンプルし、間引いた結果を返す。</summary>
        public static List<Vector3> BuildCenterline(Vector3[] points, int count, CableMeshOptions options)
        {
            FillCenterline(points, count, options, centerBuffer);
            return new List<Vector3>(centerBuffer);
        }

        /// <summary>
        /// 端子のサブメッシュの並びを求める。同梱の端子が 1 つでもあれば 2 つ目のサブメッシュ（hasBuiltin）、
        /// そのあとに、登録した端子のマテリアルごとに 1 つずつ（customMaterials。始点の定義 → 終点の定義の順で、同じものはまとめる）。
        /// メッシュを作る側と、マテリアルを並べる側（CablePipeline.GetMaterials）の両方が、これを使って並びをそろえる。
        /// </summary>
        public static void GetConnectorLayout(CableConnectorType start, CableConnectorDefinition startDefinition,
            CableConnectorType end, CableConnectorDefinition endDefinition, out bool hasBuiltin, List<Material> customMaterials)
        {
            customMaterials.Clear();
            start = CableConnectorBuilder.Resolve(start, startDefinition);
            end = CableConnectorBuilder.Resolve(end, endDefinition);
            hasBuiltin = (start != CableConnectorType.None && start != CableConnectorType.Custom) ||
                         (end != CableConnectorType.None && end != CableConnectorType.Custom);
            if (start == CableConnectorType.Custom) AddCustomMaterials(startDefinition, customMaterials);
            if (end == CableConnectorType.Custom) AddCustomMaterials(endDefinition, customMaterials);
        }

        private static void AddCustomMaterials(CableConnectorDefinition definition, List<Material> customMaterials)
        {
            int count = definition.mesh.subMeshCount;
            for (int i = 0; i < count; i++)
            {
                Material material = definition.MaterialAt(i);
                if (IndexOfMaterial(customMaterials, material) < 0) customMaterials.Add(material);
            }
        }

        // マテリアルが空の所（null）も 1 つの枠として数える
        private static int IndexOfMaterial(List<Material> materials, Material material)
        {
            for (int i = 0; i < materials.Count; i++)
            {
                if (materials[i] == material) return i;
            }
            return -1;
        }

        /// <summary>メッシュを作る。reuse が null でなければ Clear() して使い回す。</summary>
        public static Mesh Build(Vector3[] points, int count, CableMeshOptions options, Mesh reuse, out CableMeshStats stats)
        {
            stats = new CableMeshStats();

            Mesh mesh = reuse;
            if (mesh == null)
            {
                mesh = new Mesh();
                mesh.name = "Cable";
            }
            else
            {
                mesh.Clear();
            }

            float radius = Mathf.Max(options.radius, MIN_RADIUS);
            bool coil = options.coilRadius > MIN_RADIUS && options.coilPitch > MIN_SPACING;
            // 試作：らせんを形で作らず、カールの部分だけ外径の太さの管にして、ノーマルマップでらせんを描く
            bool coilTube = coil && options.coilNormalMap;
            if (coilTube) coil = false;
            int radial = Mathf.Max(coil && options.coilRadialSegments > 0 ? options.coilRadialSegments : options.radialSegments, MIN_RADIAL_SEGMENTS);
            if (coilTube) radial = Mathf.Max(radial, COIL_TUBE_RADIAL_SEGMENTS);
            int capRings = Mathf.Clamp(options.capRings, 0, MAX_CAP_RINGS);
            float capHeight = Mathf.Max(options.capHeight, 0f);

            if (coil)
            {
                // らせんの土台になる中心線は、間引かずになめらかに取る（間引いた折れ目で、らせんが折れて見えないように）
                options.simplifyTolerance = 0f;
                float spacing = Mathf.Max(options.coilPitch * 2f, MIN_SPACING);
                options.sampleSpacing = options.sampleSpacing > 0f ? Mathf.Min(options.sampleSpacing, spacing) : spacing;
            }
            FillCenterline(points, count, options, centerBuffer);
            int n = centerBuffer.Count;
            if (n < 2)
            {
                return mesh;
            }
            if (options.tripleCord && !coil && !coilTube && TripleSupported(options))
            {
                return BuildTriple(mesh, options, radius, radial, capRings, capHeight, out stats);
            }

            // 端子を付ける端は、端子に隠れるぶんだけ中心線を切り詰める。端点（切る前の端）は端子の向きと位置に使う
            // 「登録した端子」で定義が使えない端は、端子なしとして扱う
            CableConnectorType startConnector = CableConnectorBuilder.Resolve(options.startConnector, options.startCustomConnector);
            CableConnectorType endConnector = CableConnectorBuilder.Resolve(options.endConnector, options.endCustomConnector);
            float connectorScale = options.connectorScale > 0f ? options.connectorScale : 1f;
            Vector3 startPoint = centerBuffer[0];
            Vector3 endPoint = centerBuffer[n - 1];
            // L字の端子は、角の位置と、頭の向き・回転をここで決める
            bool startL = false, endL = false;
            Vector3 startCorner = Vector3.zero, startAxis = Vector3.zero, endCorner = Vector3.zero, endAxis = Vector3.zero;
            float startRoll = options.startConnectorRoll, endRoll = options.endConnectorRoll;
            float startTrim = CableConnectorBuilder.GetTrimLength(startConnector, options.startCustomConnector, connectorScale, radius);
            float endTrim = CableConnectorBuilder.GetTrimLength(endConnector, options.endCustomConnector, connectorScale, radius);
            if (startTrim + endTrim > 0f)
            {
                float fullLength = 0f;
                for (int i = 1; i < n; i++) fullLength += Vector3.Distance(centerBuffer[i], centerBuffer[i - 1]);
                if (fullLength < startTrim + endTrim + MIN_LENGTH_WITH_CONNECTORS)
                {
                    // 端子より短いケーブルには付けない
                    startConnector = CableConnectorType.None;
                    endConnector = CableConnectorType.None;
                }
                else
                {
                    if (startConnector != CableConnectorType.None)
                    {
                        startL = CableConnectorBuilder.IsLShaped(startConnector);
                        if (startL)
                        {
                            TrimLShaped(centerBuffer, startConnector, connectorScale, radius, startPoint, options.startInsertAxis,
                                options.startConnectorRoll, startTrim, out startCorner, out startAxis, out startRoll);
                        }
                        else
                        {
                            TrimStart(centerBuffer, startTrim);
                        }
                    }
                    if (endConnector != CableConnectorType.None)
                    {
                        centerBuffer.Reverse();
                        endL = CableConnectorBuilder.IsLShaped(endConnector);
                        if (endL)
                        {
                            TrimLShaped(centerBuffer, endConnector, connectorScale, radius, endPoint, options.endInsertAxis,
                                options.endConnectorRoll, endTrim, out endCorner, out endAxis, out endRoll);
                        }
                        else
                        {
                            TrimStart(centerBuffer, endTrim);
                        }
                        centerBuffer.Reverse();
                    }
                    n = centerBuffer.Count;
                }
            }

            if (coil)
            {
                // 端子を付けたあとの中心線を、らせんに置き換える。両端の点は変わらないので、端子の付け方はそのまま
                ComputeFrames(centerBuffer);
                BuildCoil(centerBuffer, options);
                n = centerBuffer.Count;
            }
            float coilStart = 0f, coilEnd = 0f;
            bool coilTubeActive = coilTube && PrepareCoilTube(centerBuffer, options, out coilStart, out coilEnd);
            n = centerBuffer.Count;

            ComputeFrames(centerBuffer);

            vertexBuffer.Clear();
            normalBuffer.Clear();
            tangentBuffer.Clear();
            uvBuffer.Clear();
            triangleBuffer.Clear();
            connectorTriangleBuffer.Clear();
            coilTriangleBuffer.Clear();
            ringMainBuffer.Clear();
            ringCoilBuffer.Clear();
            ringInCoilBuffer.Clear();
            // 端子のサブメッシュの並び（短すぎて端子を外したあとの種類で決める）
            bool hasBuiltin;
            GetConnectorLayout(startConnector, options.startCustomConnector, endConnector, options.endCustomConnector,
                out hasBuiltin, customMaterialBuffer);
            while (customTriangleBuffers.Count < customMaterialBuffer.Count) customTriangleBuffers.Add(new List<int>());
            for (int i = 0; i < customTriangleBuffers.Count; i++) customTriangleBuffers[i].Clear();

            int ringVerts = radial + 1;

            // 弧長
            arcLengths.Clear();
            arcLengths.Add(0f);
            for (int i = 1; i < n; i++)
            {
                arcLengths.Add(arcLengths[i - 1] + Vector3.Distance(centerBuffer[i], centerBuffer[i - 1]));
            }
            float totalLength = arcLengths[n - 1];
            float vScale = 1f / (2f * Mathf.PI * radius);

            // 側面
            for (int i = 0; i < n; i++)
            {
                Vector3 c = centerBuffer[i];
                Vector3 t = tangentFrames[i];
                Vector3 nrm = normalFrames[i];
                Vector3 bin = Vector3.Cross(t, nrm);
                float s = arcLengths[i];
                float v = s * vScale;
                float ringRadius = radius;
                float slope = 0f;
                bool inCoil = false;
                if (coilTubeActive)
                {
                    inCoil = s >= coilStart - COIL_TUBE_EPSILON && s <= coilEnd + COIL_TUBE_EPSILON;
                    ringRadius = CoilTubeRadius(s, radius, options, coilStart, coilEnd);
                    // 太さが変わる所では、面の向きを軸の方へ傾ける
                    const float h = 1e-4f;
                    slope = (CoilTubeRadius(s + h, radius, options, coilStart, coilEnd) - CoilTubeRadius(s - h, radius, options, coilStart, coilEnd)) / (2f * h);
                    // 境目の輪は、カールでない側（v が長さ）とカールの側（v が巻き数）の 2 つを作る
                    bool boundary = Mathf.Abs(s - coilStart) <= COIL_TUBE_EPSILON || Mathf.Abs(s - coilEnd) <= COIL_TUBE_EPSILON;
                    ringMainBuffer.Add(vertexBuffer.Count);
                    if (boundary || !inCoil) AddRing(c, t, nrm, bin, ringRadius, slope, radial, v);
                    ringCoilBuffer.Add(vertexBuffer.Count);
                    if (inCoil) AddRing(c, t, nrm, bin, ringRadius, slope, radial, (s - coilStart) / options.coilPitch);
                    if (!boundary)
                    {
                        // 片方しか作っていないので、どちらも同じ輪を指す
                        if (inCoil) ringMainBuffer[i] = ringCoilBuffer[i];
                        else ringCoilBuffer[i] = ringMainBuffer[i];
                    }
                    ringInCoilBuffer.Add(inCoil);
                    continue;
                }
                AddRing(c, t, nrm, bin, ringRadius, slope, radial, v);
            }
            for (int i = 0; i < n - 1; i++)
            {
                bool coilSegment = coilTubeActive && ringInCoilBuffer[i] && ringInCoilBuffer[i + 1];
                int row0 = !coilTubeActive ? i * ringVerts : coilSegment ? ringCoilBuffer[i] : ringMainBuffer[i];
                int row1 = !coilTubeActive ? (i + 1) * ringVerts : coilSegment ? ringCoilBuffer[i + 1] : ringMainBuffer[i + 1];
                List<int> target = coilSegment ? coilTriangleBuffer : triangleBuffer;
                for (int k = 0; k < radial; k++)
                {
                    int a = row0 + k;
                    int b = a + 1;
                    int c = row1 + k;
                    int d = c + 1;
                    target.Add(a);
                    target.Add(b);
                    target.Add(c);
                    target.Add(b);
                    target.Add(d);
                    target.Add(c);
                }
            }

            // キャップ（始点は接線の逆向き、終点は接線の向きへ張り出す）
            // 端子を付ける端はキャップの代わりに端子を置く。端子は切った位置から元の端点へ向け、つばの面を端点に合わせる
            if (startConnector == CableConnectorType.None)
            {
                AddCap(centerBuffer[0], -tangentFrames[0], normalFrames[0], radius, radial, capRings, capHeight, true);
            }
            else if (startL)
            {
                CableConnectorBuilder.Append(startConnector, vertexBuffer, normalBuffer, tangentBuffer, uvBuffer, connectorTriangleBuffer,
                    startCorner, startAxis, radius, connectorScale, startRoll);
                stats.connectorCount++;
            }
            else
            {
                AddConnector(startConnector, options.startCustomConnector, centerBuffer[0], startPoint, -tangentFrames[0], radius,
                    connectorScale, options.startConnectorRoll);
                stats.connectorCount++;
            }
            if (endConnector == CableConnectorType.None)
            {
                AddCap(centerBuffer[n - 1], tangentFrames[n - 1], normalFrames[n - 1], radius, radial, capRings, capHeight, false);
            }
            else if (endL)
            {
                CableConnectorBuilder.Append(endConnector, vertexBuffer, normalBuffer, tangentBuffer, uvBuffer, connectorTriangleBuffer,
                    endCorner, endAxis, radius, connectorScale, endRoll);
                stats.connectorCount++;
            }
            else
            {
                AddConnector(endConnector, options.endCustomConnector, centerBuffer[n - 1], endPoint, tangentFrames[n - 1], radius,
                    connectorScale, options.endConnectorRoll);
                stats.connectorCount++;
            }

            // メッシュへ反映
            int vertexCount = vertexBuffer.Count;
            mesh.indexFormat = vertexCount > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertexBuffer);
            mesh.SetNormals(normalBuffer);
            mesh.SetTangents(tangentBuffer);
            mesh.SetUVs(0, uvBuffer);
            // 同梱の端子は 2 つ目のサブメッシュ（マテリアルを分ける）。登録した端子は、そのあとにマテリアルごとに 1 つずつ。
            // 端子がなければサブメッシュは 1 つのまま
            int builtinCount = hasBuiltin ? 1 : 0;
            // 試作のカールの管は、いちばん最後のサブメッシュ
            bool hasCoilSubmesh = coilTriangleBuffer.Count > 0;
            mesh.subMeshCount = 1 + builtinCount + customMaterialBuffer.Count + (hasCoilSubmesh ? 1 : 0);
            mesh.SetTriangles(triangleBuffer, 0);
            if (hasBuiltin) mesh.SetTriangles(connectorTriangleBuffer, 1);
            int customTriangleCount = 0;
            for (int i = 0; i < customMaterialBuffer.Count; i++)
            {
                mesh.SetTriangles(customTriangleBuffers[i], 1 + builtinCount + i);
                customTriangleCount += customTriangleBuffers[i].Count;
            }
            if (hasCoilSubmesh) mesh.SetTriangles(coilTriangleBuffer, mesh.subMeshCount - 1);
            mesh.RecalculateBounds();

            if (options.generateUv2)
            {
                Unwrapping.GenerateSecondaryUVSet(mesh);
            }

            stats.vertexCount = vertexCount;
            stats.triangleCount = (triangleBuffer.Count + connectorTriangleBuffer.Count + customTriangleCount + coilTriangleBuffer.Count) / 3;
            stats.length = totalLength;
            return mesh;
        }

        // ---------------------------------------------------------------
        // 3 本並び
        // ---------------------------------------------------------------

        /// <summary>端から端子の手前（まっすぐな部分）に足す余白 (m)</summary>
        private const float TRIPLE_HOLD_MARGIN = 0.01f;
        private static readonly List<float> tripleAngleBuffer = new List<float>();
        private static readonly List<Vector3> tripleDirBuffer = new List<Vector3>();
        private static readonly List<float> tripleSpacingBuffer = new List<float>();
        private static readonly List<Vector3> tripleTempBuffer = new List<Vector3>();
        private static readonly List<Vector3> tripleCordBuffer = new List<Vector3>();
        private static readonly List<int>[] tripleCordTriangles = { new List<int>(), new List<int>(), new List<int>() };
        private static readonly List<int>[] tripleConnectorTriangles = { new List<int>(), new List<int>(), new List<int>() };

        /// <summary>
        /// 3 本並びのサブメッシュの並び。線は、色分けするなら黄・白・赤の 3 つ、しなければ 1 つ。
        /// 端子があれば、そのあとに黄・白・赤の 3 つ（両端の同じ色の端子をまとめる）。
        /// メッシュを作る側と、マテリアルを並べる側（CablePipeline.GetMaterials）の両方が、これを使って並びをそろえる。
        /// </summary>
        public static void GetTripleLayout(bool colorCords, bool hasConnector, out int cordSubmeshes, out int connectorSubmeshes)
        {
            cordSubmeshes = colorCords ? 3 : 1;
            connectorSubmeshes = hasConnector ? 3 : 0;
        }

        // 3 本並びにできる端子か（L字・登録した端子は、1 本のまま）
        private static bool TripleSupported(CableMeshOptions options)
        {
            CableConnectorType start = CableConnectorBuilder.Resolve(options.startConnector, options.startCustomConnector);
            CableConnectorType end = CableConnectorBuilder.Resolve(options.endConnector, options.endCustomConnector);
            return start != CableConnectorType.Custom && end != CableConnectorType.Custom &&
                   !CableConnectorBuilder.IsLShaped(start) && !CableConnectorBuilder.IsLShaped(end);
        }

        /// <summary>
        /// 中心線をそのまま使い、そのまわりに 3 本の線（黄・白・赤）を平たく並べたメッシュを作る。
        /// 真ん中は線どうしが触れ、両端の端子の近くで 3 つの端子の間隔まで開く。
        /// </summary>
        private static Mesh BuildTriple(Mesh mesh, CableMeshOptions options, float radius, int radial, int capRings, float capHeight, out CableMeshStats stats)
        {
            stats = new CableMeshStats();
            int n = centerBuffer.Count;
            CableConnectorType startConnector = CableConnectorBuilder.Resolve(options.startConnector, options.startCustomConnector);
            CableConnectorType endConnector = CableConnectorBuilder.Resolve(options.endConnector, options.endCustomConnector);
            float connectorScale = options.connectorScale > 0f ? options.connectorScale : 1f;
            float startTrim = CableConnectorBuilder.GetTrimLength(startConnector, options.startCustomConnector, connectorScale, radius);
            float endTrim = CableConnectorBuilder.GetTrimLength(endConnector, options.endCustomConnector, connectorScale, radius);
            Vector3 startPoint = centerBuffer[0];
            Vector3 endPoint = centerBuffer[n - 1];

            // 弧長（切る前の中心線）
            arcLengths.Clear();
            arcLengths.Add(0f);
            for (int i = 1; i < n; i++) arcLengths.Add(arcLengths[i - 1] + Vector3.Distance(centerBuffer[i], centerBuffer[i - 1]));
            float length = arcLengths[n - 1];
            if (startTrim + endTrim > 0f && length < startTrim + endTrim + MIN_LENGTH_WITH_CONNECTORS)
            {
                // 端子より短いケーブルには付けない
                startConnector = CableConnectorType.None;
                endConnector = CableConnectorType.None;
                startTrim = 0f;
                endTrim = 0f;
            }
            bool hasStart = startConnector != CableConnectorType.None;
            bool hasEnd = endConnector != CableConnectorType.None;

            ComputeFrames(centerBuffer);

            // 端子の軸（切った所から端点へ向かう向き）と、端子を並べる向き
            float pitch = Mathf.Max(options.tripleJackPitch, MIN_SPACING);
            Vector3 startRow = Vector3.zero, endRow = Vector3.zero;
            if (hasStart)
            {
                tripleTempBuffer.Clear();
                tripleTempBuffer.AddRange(centerBuffer);
                TrimStart(tripleTempBuffer, startTrim);
                Vector3 axis = SafeNormalize(startPoint - tripleTempBuffer[0], -tangentFrames[0]);
                // 始点は端子の軸がケーブルの進む向きと逆なので、並びの向きも逆にして、まっすぐなケーブルでねじれないようにする
                startRow = -CableConnectorBuilder.TripleRowDirection(axis, options.startConnectorRoll);
            }
            if (hasEnd)
            {
                tripleTempBuffer.Clear();
                tripleTempBuffer.AddRange(centerBuffer);
                tripleTempBuffer.Reverse();
                TrimStart(tripleTempBuffer, endTrim);
                Vector3 axis = SafeNormalize(endPoint - tripleTempBuffer[0], tangentFrames[n - 1]);
                endRow = CableConnectorBuilder.TripleRowDirection(axis, options.endConnectorRoll);
            }

            // 端子の手前のまっすぐな長さ（hold）と、3 本へ分かれる長さ（split）。短いときは、同じ割合で縮める
            float holdStart = hasStart ? startTrim + TRIPLE_HOLD_MARGIN : 0f;
            float splitStart = hasStart ? Mathf.Max(options.tripleSplitLength, 0f) : 0f;
            float holdEnd = hasEnd ? endTrim + TRIPLE_HOLD_MARGIN : 0f;
            float splitEnd = hasEnd ? Mathf.Max(options.tripleSplitLength, 0f) : 0f;
            float regions = holdStart + splitStart + holdEnd + splitEnd;
            if (regions > length && regions > 1e-9f)
            {
                float shrink = length / regions;
                holdStart *= shrink; splitStart *= shrink; holdEnd *= shrink; splitEnd *= shrink;
            }

            // 真ん中の、線を並べる向き。接線に直交する面の中の角度（nrm を 0、bin を 90 度）で持ち、
            // 前の点から 2π の差を詰めて、急に反転しないようにする
            tripleAngleBuffer.Clear();
            float previousAngle = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 t = tangentFrames[i];
                Vector3 nrm = normalFrames[i];
                Vector3 bin = Vector3.Cross(t, nrm);
                float vertical = Mathf.Abs(t.y);
                float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((vertical - 0.75f) / 0.15f));
                float angle;
                if (i == 0 && blend >= 1f)
                {
                    angle = 0.5f * Mathf.PI;
                }
                else if (blend >= 1f)
                {
                    // ほぼ鉛直：運んできた枠のまま（角度を変えない）
                    angle = previousAngle;
                }
                else
                {
                    Vector3 w = SafeNormalize(Vector3.Cross(Vector3.up, t), nrm);
                    angle = Mathf.Atan2(Vector3.Dot(w, bin), Vector3.Dot(w, nrm));
                    if (i > 0)
                    {
                        angle += 2f * Mathf.PI * Mathf.Round((previousAngle - angle) / (2f * Mathf.PI));
                        if (blend > 0f) angle = Mathf.Lerp(angle, previousAngle, blend);
                    }
                }
                tripleAngleBuffer.Add(angle);
                previousAngle = angle;
            }

            // 端の角度。真ん中の向きに近い側（回転が 180 度以内）を選ぶ
            float angleStart = 0f, angleEnd = 0f;
            if (hasStart)
            {
                int target = IndexAtLength(holdStart + splitStart, false);
                angleStart = NearestAngle(RowAngle(startRow, 0), tripleAngleBuffer[target]);
            }
            if (hasEnd)
            {
                int target = IndexAtLength(length - (holdEnd + splitEnd), true);
                angleEnd = NearestAngle(RowAngle(endRow, n - 1), tripleAngleBuffer[target]);
            }

            // 点ごとの並べる向きと、中心からの間隔
            tripleDirBuffer.Clear();
            tripleSpacingBuffer.Clear();
            float trunkSpacing = radius * 2f;
            for (int i = 0; i < n; i++)
            {
                float s = arcLengths[i];
                float angle = tripleAngleBuffer[i];
                float spacing = trunkSpacing;
                float dStart = s;
                float dEnd = length - s;
                if (hasStart && dStart < holdStart + splitStart)
                {
                    float u = dStart <= holdStart ? 0f : Mathf.SmoothStep(0f, 1f, (dStart - holdStart) / Mathf.Max(splitStart, 1e-6f));
                    angle = Mathf.Lerp(angleStart, angle, u);
                    spacing = Mathf.Lerp(pitch, trunkSpacing, u);
                }
                else if (hasEnd && dEnd < holdEnd + splitEnd)
                {
                    float u = dEnd <= holdEnd ? 0f : Mathf.SmoothStep(0f, 1f, (dEnd - holdEnd) / Mathf.Max(splitEnd, 1e-6f));
                    angle = Mathf.Lerp(angleEnd, angle, u);
                    spacing = Mathf.Lerp(pitch, trunkSpacing, u);
                }
                tripleDirBuffer.Add(Mathf.Cos(angle) * normalFrames[i] + Mathf.Sin(angle) * Vector3.Cross(tangentFrames[i], normalFrames[i]));
                tripleSpacingBuffer.Add(spacing);
            }

            // 3 本を順に作る（o = -1, 0, +1 が黄・白・赤）
            vertexBuffer.Clear();
            normalBuffer.Clear();
            tangentBuffer.Clear();
            uvBuffer.Clear();
            for (int k = 0; k < 3; k++)
            {
                tripleCordTriangles[k].Clear();
                tripleConnectorTriangles[k].Clear();
            }
            int ringVerts = radial + 1;
            float vScale = 1f / (2f * Mathf.PI * radius);
            int plugs = 0;
            float centerLength = 0f;
            for (int k = 0; k < 3; k++)
            {
                float o = k - 1;
                tripleCordBuffer.Clear();
                for (int i = 0; i < n; i++) tripleCordBuffer.Add(centerBuffer[i] + o * tripleSpacingBuffer[i] * tripleDirBuffer[i]);
                Vector3 cordStart = tripleCordBuffer[0];
                Vector3 cordEnd = tripleCordBuffer[n - 1];
                if (hasStart) TrimStart(tripleCordBuffer, startTrim);
                if (hasEnd)
                {
                    tripleCordBuffer.Reverse();
                    TrimStart(tripleCordBuffer, endTrim);
                    tripleCordBuffer.Reverse();
                }
                int m = tripleCordBuffer.Count;
                ComputeFrames(tripleCordBuffer);

                triangleBuffer.Clear();
                int baseIndex = vertexBuffer.Count;
                float walked = 0f;
                for (int i = 0; i < m; i++)
                {
                    if (i > 0) walked += Vector3.Distance(tripleCordBuffer[i], tripleCordBuffer[i - 1]);
                    Vector3 t = tangentFrames[i];
                    Vector3 nrm = normalFrames[i];
                    AddRing(tripleCordBuffer[i], t, nrm, Vector3.Cross(t, nrm), radius, 0f, radial, walked * vScale);
                }
                if (k == 1) centerLength = walked;
                for (int i = 0; i < m - 1; i++)
                {
                    int row0 = baseIndex + i * ringVerts;
                    int row1 = row0 + ringVerts;
                    for (int j = 0; j < radial; j++)
                    {
                        int a = row0 + j;
                        int b = a + 1;
                        int c = row1 + j;
                        int d = c + 1;
                        triangleBuffer.Add(a);
                        triangleBuffer.Add(b);
                        triangleBuffer.Add(c);
                        triangleBuffer.Add(b);
                        triangleBuffer.Add(d);
                        triangleBuffer.Add(c);
                    }
                }

                // 端：端子を付ける端は、切った所から線の端点へ向けて端子を置く。付けない端はキャップ
                if (!hasStart)
                {
                    AddCap(tripleCordBuffer[0], -tangentFrames[0], normalFrames[0], radius, radial, capRings, capHeight, true);
                }
                else
                {
                    AppendTriplePlug(startConnector, tripleCordBuffer[0], cordStart, -tangentFrames[0], radius, connectorScale,
                        options.startConnectorRoll, tripleConnectorTriangles[k]);
                    plugs++;
                }
                if (!hasEnd)
                {
                    AddCap(tripleCordBuffer[m - 1], tangentFrames[m - 1], normalFrames[m - 1], radius, radial, capRings, capHeight, false);
                }
                else
                {
                    AppendTriplePlug(endConnector, tripleCordBuffer[m - 1], cordEnd, tangentFrames[m - 1], radius, connectorScale,
                        options.endConnectorRoll, tripleConnectorTriangles[k]);
                    plugs++;
                }
                tripleCordTriangles[options.tripleColorCords ? k : 0].AddRange(triangleBuffer);
            }
            triangleBuffer.Clear();

            // メッシュへ反映
            int cordSubmeshes, connectorSubmeshes;
            GetTripleLayout(options.tripleColorCords, hasStart || hasEnd, out cordSubmeshes, out connectorSubmeshes);
            int vertexCount = vertexBuffer.Count;
            mesh.indexFormat = vertexCount > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertexBuffer);
            mesh.SetNormals(normalBuffer);
            mesh.SetTangents(tangentBuffer);
            mesh.SetUVs(0, uvBuffer);
            mesh.subMeshCount = cordSubmeshes + connectorSubmeshes;
            int triangleIndexCount = 0;
            for (int i = 0; i < cordSubmeshes; i++)
            {
                mesh.SetTriangles(tripleCordTriangles[i], i);
                triangleIndexCount += tripleCordTriangles[i].Count;
            }
            for (int i = 0; i < connectorSubmeshes; i++)
            {
                mesh.SetTriangles(tripleConnectorTriangles[i], cordSubmeshes + i);
                triangleIndexCount += tripleConnectorTriangles[i].Count;
            }
            mesh.RecalculateBounds();
            if (options.generateUv2)
            {
                Unwrapping.GenerateSecondaryUVSet(mesh);
            }
            stats.vertexCount = vertexCount;
            stats.triangleCount = triangleIndexCount / 3;
            stats.length = centerLength;
            stats.connectorCount = plugs;
            return mesh;
        }

        /// <summary>3 本並びの端子を 1 つ付ける。cut は切ったあとの線の端、endpoint は切る前の線の端点</summary>
        private static void AppendTriplePlug(CableConnectorType type, Vector3 cut, Vector3 endpoint, Vector3 fallbackAxis,
            float radius, float scale, float roll, List<int> triangles)
        {
            Vector3 axis = SafeNormalize(endpoint - cut, fallbackAxis);
            Vector3 origin = endpoint - axis * CableConnectorBuilder.GetSeatLength(type, scale, radius);
            CableConnectorBuilder.Append(type, vertexBuffer, normalBuffer, tangentBuffer, uvBuffer, triangles, origin, axis, radius, scale, roll);
        }

        // 切る前の中心線で、弧長 s に最も近い点の番号（fromEnd が true なら、s 以下でいちばん後ろ。false なら s 以上でいちばん前）
        private static int IndexAtLength(float s, bool fromEnd)
        {
            int n = arcLengths.Count;
            if (fromEnd)
            {
                for (int i = n - 1; i >= 0; i--) if (arcLengths[i] <= s) return i;
                return 0;
            }
            for (int i = 0; i < n; i++) if (arcLengths[i] >= s) return i;
            return n - 1;
        }

        // 端子を並べる向き row を、点 index の枠（nrm・bin）での角度にする
        private static float RowAngle(Vector3 row, int index)
        {
            Vector3 t = tangentFrames[index];
            Vector3 nrm = normalFrames[index];
            Vector3 bin = Vector3.Cross(t, nrm);
            Vector3 projected = row - t * Vector3.Dot(row, t);
            if (projected.sqrMagnitude < 1e-12f) return 0f;
            return Mathf.Atan2(Vector3.Dot(projected, bin), Vector3.Dot(projected, nrm));
        }

        // angle と 2π の差だけ違う角度のうち、reference にいちばん近いもの
        private static float NearestAngle(float angle, float reference)
        {
            return angle + 2f * Mathf.PI * Mathf.Round((reference - angle) / (2f * Mathf.PI));
        }

        // ---------------------------------------------------------------
        // カール
        // ---------------------------------------------------------------

        private const int MAX_COIL_POINTS = 60000;
        private static readonly List<Vector3> coilBuffer = new List<Vector3>();

        /// <summary>
        /// 中心線（pts）を、そのまわりにらせんを巻いた点列に置き換える。tangentFrames と normalFrames は pts のもの。
        /// 両端の coilStraightLength はまっすぐ（半径 0）のまま残し、そこから 2 巻きかけて半径を広げる。両端の点は変わらない。
        /// 短すぎて 4 巻き取れないときは、何もしない
        /// </summary>
        private static void BuildCoil(List<Vector3> pts, CableMeshOptions options)
        {
            int n = pts.Count;
            if (n < 2) return;
            arcLengths.Clear();
            arcLengths.Add(0f);
            for (int i = 1; i < n; i++) arcLengths.Add(arcLengths[i - 1] + Vector3.Distance(pts[i], pts[i - 1]));
            float total = arcLengths[n - 1];
            float pitch = options.coilPitch;
            // 短いコードでは、まっすぐな部分を片側で全長の 15% までにする（らせんが真ん中の一部だけにならないように）
            float straight = Mathf.Clamp(options.coilStraightLength, 0f, total * 0.15f);
            float s0 = straight;
            float s1 = total - straight;
            if (s1 - s0 < pitch * 4f) return;

            int perTurn = Mathf.Clamp(options.coilPointsPerTurn, 3, 64);
            // 点が多すぎると頂点の上限を超えるので抑える（線 3 mm・ピッチ 6 mm・1 巻き 6 点なら 60 m ぶん）
            int steps = Mathf.Clamp(Mathf.CeilToInt((s1 - s0) / pitch * perTurn), 1, MAX_COIL_POINTS);
            coilBuffer.Clear();

            // 始めのまっすぐな部分は、土台の点をそのまま使う
            int index = 0;
            while (index < n && arcLengths[index] < s0) coilBuffer.Add(pts[index++]);

            int seg = 0;
            for (int k = 0; k <= steps; k++)
            {
                float s = Mathf.Lerp(s0, s1, (float)k / steps);
                while (seg < n - 2 && arcLengths[seg + 1] < s) seg++;
                float length = arcLengths[seg + 1] - arcLengths[seg];
                float f = length > 1e-9f ? Mathf.Clamp01((s - arcLengths[seg]) / length) : 0f;
                Vector3 c = Vector3.Lerp(pts[seg], pts[seg + 1], f);
                Vector3 t = Vector3.Lerp(tangentFrames[seg], tangentFrames[seg + 1], f).normalized;
                Vector3 nrm = Vector3.Lerp(normalFrames[seg], normalFrames[seg + 1], f);
                nrm = (nrm - t * Vector3.Dot(nrm, t)).normalized;
                Vector3 bin = Vector3.Cross(t, nrm);
                // 端から 2 巻きのあいだに、半径を 0 から広げる
                float edge = Mathf.Min(s - s0, s1 - s) / (pitch * 2f);
                float r = options.coilRadius * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge));
                float phase = 2f * Mathf.PI * (s - s0) / pitch;
                Vector3 p = c + r * (Mathf.Cos(phase) * nrm + Mathf.Sin(phase) * bin);
                if (coilBuffer.Count == 0 || (p - coilBuffer[coilBuffer.Count - 1]).sqrMagnitude > DUPLICATE_DISTANCE * DUPLICATE_DISTANCE)
                {
                    coilBuffer.Add(p);
                }
            }

            // 終わりのまっすぐな部分
            while (index < n && arcLengths[index] <= s1) index++;
            for (; index < n; index++)
            {
                if ((pts[index] - coilBuffer[coilBuffer.Count - 1]).sqrMagnitude > DUPLICATE_DISTANCE * DUPLICATE_DISTANCE) coilBuffer.Add(pts[index]);
            }
            pts.Clear();
            pts.AddRange(coilBuffer);
        }

        // ---------------------------------------------------------------
        // 試作：カールを太い管＋ノーマルマップで描く
        // ---------------------------------------------------------------

        // 太い管の円周の分割数（輪郭が角ばらないように）
        private const int COIL_TUBE_RADIAL_SEGMENTS = 10;
        // 境目の 2 巻きに足す輪の数（片側）
        private const int COIL_TUBE_EDGE_RINGS = 8;
        private const float COIL_TUBE_EPSILON = 1e-5f;
        private static readonly List<float> insertBuffer = new List<float>();

        /// <summary>
        /// カールの範囲（BuildCoil と同じ決め方）を求め、太さが変わる境目に輪を足す。短すぎてカールにしないときは false
        /// </summary>
        private static bool PrepareCoilTube(List<Vector3> pts, CableMeshOptions options, out float s0, out float s1)
        {
            s0 = s1 = 0f;
            int n = pts.Count;
            if (n < 2) return false;
            float total = 0f;
            for (int i = 1; i < n; i++) total += Vector3.Distance(pts[i], pts[i - 1]);
            float pitch = options.coilPitch;
            float straight = Mathf.Clamp(options.coilStraightLength, 0f, total * 0.15f);
            s0 = straight;
            s1 = total - straight;
            if (s1 - s0 < pitch * 4f) return false;

            insertBuffer.Clear();
            float edge = pitch * 2f;
            for (int j = 0; j <= COIL_TUBE_EDGE_RINGS; j++)
            {
                float f = (float)j / COIL_TUBE_EDGE_RINGS;
                insertBuffer.Add(s0 + edge * f);
            }
            for (int j = COIL_TUBE_EDGE_RINGS; j >= 0; j--)
            {
                float f = (float)j / COIL_TUBE_EDGE_RINGS;
                insertBuffer.Add(s1 - edge * f);
            }
            InsertAtArcLengths(pts, insertBuffer);
            return true;
        }

        /// <summary>中心線の、弧長 positions（小さい順）の所に点を足す。近くに点があれば足さない</summary>
        private static void InsertAtArcLengths(List<Vector3> pts, List<float> positions)
        {
            coilBuffer.Clear();
            coilBuffer.Add(pts[0]);
            float walked = 0f;
            int next = 0;
            for (int i = 1; i < pts.Count; i++)
            {
                Vector3 a = pts[i - 1];
                Vector3 b = pts[i];
                float length = Vector3.Distance(a, b);
                while (next < positions.Count && positions[next] < walked + length - COIL_TUBE_EPSILON)
                {
                    float s = positions[next++];
                    if (s > walked + COIL_TUBE_EPSILON && length > 1e-9f)
                    {
                        coilBuffer.Add(Vector3.Lerp(a, b, (s - walked) / length));
                    }
                }
                coilBuffer.Add(b);
                walked += length;
            }
            pts.Clear();
            pts.AddRange(coilBuffer);
        }

        /// <summary>弧長 s の所の管の半径。まっすぐな所は線の半径、カールの所は外径の半径。境目の 2 巻きでなめらかに変える</summary>
        private static float CoilTubeRadius(float s, float wireRadius, CableMeshOptions options, float s0, float s1)
        {
            if (s <= s0 || s >= s1) return wireRadius;
            float edge = Mathf.Min(s - s0, s1 - s) / (options.coilPitch * 2f);
            return wireRadius + options.coilRadius * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge));
        }

        /// <summary>中心 c のまわりに 1 本の輪の頂点を足す。slope は軸に沿った半径の変わり方（面の向きを傾ける）</summary>
        private static void AddRing(Vector3 c, Vector3 t, Vector3 nrm, Vector3 bin, float ringRadius, float slope, int radial, float v)
        {
            for (int k = 0; k <= radial; k++)
            {
                float a = 2f * Mathf.PI * k / radial;
                float ca = Mathf.Cos(a);
                float sa = Mathf.Sin(a);
                Vector3 rad = ca * nrm + sa * bin;
                Vector3 circ = -sa * nrm + ca * bin;
                vertexBuffer.Add(c + ringRadius * rad);
                normalBuffer.Add(slope != 0f ? (rad - slope * t).normalized : rad);
                tangentBuffer.Add(new Vector4(circ.x, circ.y, circ.z, 1f));
                uvBuffer.Add(new Vector2((float)k / radial, v));
            }
        }

        // ---------------------------------------------------------------
        // 端子
        // ---------------------------------------------------------------

        /// <summary>
        /// 中心線の先頭から length ぶんを切り落とす（最後の 1 区間は必ず残す）
        /// </summary>
        private static void TrimStart(List<Vector3> pts, float length)
        {
            float walked = 0f;
            int index = 0;
            while (index < pts.Count - 2)
            {
                float step = Vector3.Distance(pts[index], pts[index + 1]);
                if (walked + step >= length) break;
                walked += step;
                index++;
            }
            float segment = Vector3.Distance(pts[index], pts[index + 1]);
            float t = segment > 1e-9f ? Mathf.Clamp01((length - walked) / segment) : 0f;
            // 切った点が次の点と重ならないよう、区間の手前で止める
            t = Mathf.Min(t, 0.95f);
            Vector3 cut = Vector3.Lerp(pts[index], pts[index + 1], t);
            if (index > 0) pts.RemoveRange(0, index);
            pts[0] = cut;
        }

        /// <summary>
        /// L字の端子の端を切り詰める。pts[0] が端点（先頭が端になるよう、終点側は反転して渡す）。
        /// insertAxis（機材へ挿す向き）があれば、角から出る向きの線の上でケーブルを切る。
        /// なければ（床に寝かせた端）、弧の長さ trim で切り、頭が水平になるよう向きと回転を決める。
        /// corner は端子の角、axis は頭の向き、rollOut は端子に渡す回転（度）
        /// </summary>
        private static void TrimLShaped(List<Vector3> pts, CableConnectorType type, float scale, float radius, Vector3 endpoint,
            Vector3 insertAxis, float roll, float trim, out Vector3 corner, out Vector3 axis, out float rollOut)
        {
            // 切る前の、端から外へ向かう接線
            Vector3 outward = pts.Count >= 2 ? SafeNormalize(pts[0] - pts[1], Vector3.right) : Vector3.right;
            if (insertAxis.sqrMagnitude > 1e-8f)
            {
                Vector3 a = insertAxis.normalized;
                Vector3 c = endpoint - a * CableConnectorBuilder.GetSeatLength(type, scale, radius);
                Vector3 exit = CableConnectorBuilder.LExitDirection(a, roll);
                if (TrimAlongExitLine(pts, c, exit, trim))
                {
                    corner = c;
                    axis = a;
                    rollOut = roll;
                    return;
                }
            }
            TrimStart(pts, trim);
            corner = endpoint;
            Vector3 cableDirection = SafeNormalize(pts[0] - corner, -outward);
            axis = CableConnectorBuilder.LLyingAxis(cableDirection, roll);
            rollOut = CableConnectorBuilder.ComputeRoll(axis, cableDirection);
        }

        /// <summary>
        /// 端（pts[0]）から進み、角 corner から exit の向きへ trim だけ離れた点（exit の向きの成分がはじめて trim に届く所）で切る。
        /// その点が新しい端になる。届かなければ何も変えずに false
        /// </summary>
        private static bool TrimAlongExitLine(List<Vector3> pts, Vector3 corner, Vector3 exit, float trim)
        {
            int count = pts.Count;
            float previous = Vector3.Dot(pts[0] - corner, exit);
            for (int i = 0; i + 1 < count; i++)
            {
                float next = Vector3.Dot(pts[i + 1] - corner, exit);
                if (previous < trim && next >= trim)
                {
                    if (i > 0) pts.RemoveRange(0, i);
                    pts[0] = corner + exit * trim;
                    // 次の点とほぼ同じ位置なら、重ならないよう次の点を外す（最後の 1 区間は残す）
                    if (pts.Count > 2 && (pts[1] - pts[0]).sqrMagnitude < 1e-10f) pts.RemoveAt(1);
                    return true;
                }
                previous = next;
            }
            return false;
        }

        /// <summary>
        /// 端子を追加する。cut は切り詰めたあとのケーブルの端、endpoint は切る前の端点、fallbackAxis は端から外へ向かう接線。
        /// </summary>
        private static void AddConnector(CableConnectorType type, CableConnectorDefinition definition, Vector3 cut, Vector3 endpoint,
            Vector3 fallbackAxis, float radius, float scale, float roll)
        {
            Vector3 axis = SafeNormalize(endpoint - cut, fallbackAxis);
            Vector3 origin = endpoint - axis * CableConnectorBuilder.GetSeatLength(type, definition, scale, radius);
            if (type == CableConnectorType.Custom)
            {
                // 定義のサブメッシュごとに、マテリアルが同じサブメッシュへ振り分ける
                customTargetBuffer.Clear();
                int count = definition.mesh.subMeshCount;
                for (int i = 0; i < count; i++)
                {
                    customTargetBuffer.Add(customTriangleBuffers[IndexOfMaterial(customMaterialBuffer, definition.MaterialAt(i))]);
                }
                CableConnectorBuilder.AppendCustom(definition, vertexBuffer, normalBuffer, tangentBuffer, uvBuffer, customTargetBuffer,
                    origin, axis, radius, scale, roll);
                return;
            }
            CableConnectorBuilder.Append(type, vertexBuffer, normalBuffer, tangentBuffer, uvBuffer, connectorTriangleBuffer,
                origin, axis, radius, scale, roll);
        }

        // ---------------------------------------------------------------
        // キャップ
        // ---------------------------------------------------------------

        /// <summary>
        /// 端のキャップを追加する。dir は端から外へ向かう方向。
        /// capRings == 0 は平らな円盤、1 以上は半楕円体のドーム。
        /// </summary>
        private static void AddCap(Vector3 center, Vector3 dir, Vector3 nrm, float radius, int radial, int capRings, float capHeight, bool isStart)
        {
            int ringVerts = radial + 1;
            float height = Mathf.Max(radius * capHeight, 1e-6f);
            bool flat = capRings == 0;

            // dir に直交する基底（nrm は接線に直交しているのでそのまま使える）
            Vector3 axisU = nrm;
            Vector3 axisV = Vector3.Cross(dir, nrm);
            float wSign = isStart ? -1f : 1f;

            int baseIndex = vertexBuffer.Count;
            int ringTotal = capRings + 1; // 底のリング + ドームのリング
            for (int j = 0; j < ringTotal; j++)
            {
                float phi = flat ? 0f : (Mathf.PI * 0.5f) * j / (capRings + 1);
                float cp = Mathf.Cos(phi);
                float sp = Mathf.Sin(phi);
                for (int k = 0; k <= radial; k++)
                {
                    float a = 2f * Mathf.PI * k / radial;
                    float ca = Mathf.Cos(a);
                    float sa = Mathf.Sin(a);
                    Vector3 rad = ca * axisU + sa * axisV;
                    Vector3 pos = center + radius * cp * rad + height * sp * dir;
                    Vector3 normal;
                    if (flat)
                    {
                        normal = dir;
                    }
                    else
                    {
                        normal = (cp / radius) * rad + (sp / height) * dir;
                        normal = SafeNormalize(normal, dir);
                    }
                    vertexBuffer.Add(pos);
                    normalBuffer.Add(normal);
                    tangentBuffer.Add(MakeCapTangent(normal, axisU, axisV, wSign));
                    uvBuffer.Add(new Vector2(0.5f + 0.5f * cp * ca, 0.5f + 0.5f * cp * sa));
                }
            }

            // 扇の中心（ドームの頂点、または円盤の中心）
            int apex = vertexBuffer.Count;
            vertexBuffer.Add(center + (flat ? 0f : height) * dir);
            normalBuffer.Add(dir);
            tangentBuffer.Add(MakeCapTangent(dir, axisU, axisV, wSign));
            uvBuffer.Add(new Vector2(0.5f, 0.5f));

            // リング間の帯（始点側は dir と axisV の両方が反転しているので、巻き順は終点側と同じでよい）
            for (int j = 0; j < ringTotal - 1; j++)
            {
                for (int k = 0; k < radial; k++)
                {
                    int a = baseIndex + j * ringVerts + k;
                    int b = a + 1;
                    int c = a + ringVerts;
                    int d = c + 1;
                    triangleBuffer.Add(a);
                    triangleBuffer.Add(b);
                    triangleBuffer.Add(c);
                    triangleBuffer.Add(b);
                    triangleBuffer.Add(d);
                    triangleBuffer.Add(c);
                }
            }

            // 最後のリングから中心への扇
            int lastRing = baseIndex + (ringTotal - 1) * ringVerts;
            for (int k = 0; k < radial; k++)
            {
                int a = lastRing + k;
                int b = a + 1;
                triangleBuffer.Add(a);
                triangleBuffer.Add(b);
                triangleBuffer.Add(apex);
            }
        }

        private static Vector4 MakeCapTangent(Vector3 normal, Vector3 axisU, Vector3 axisV, float wSign)
        {
            Vector3 t = axisU - normal * Vector3.Dot(axisU, normal);
            if (t.sqrMagnitude < 1e-8f)
            {
                t = axisV - normal * Vector3.Dot(axisV, normal);
            }
            t = SafeNormalize(t, axisU);
            return new Vector4(t.x, t.y, t.z, wSign);
        }

        // ---------------------------------------------------------------
        // フレーム（Parallel Transport）
        // ---------------------------------------------------------------

        private static void ComputeFrames(List<Vector3> pts)
        {
            int n = pts.Count;
            tangentFrames.Clear();
            normalFrames.Clear();

            // 接線（中央差分、端は片側差分）
            Vector3 prev = Vector3.forward;
            for (int i = 0; i < n; i++)
            {
                Vector3 d;
                if (i == 0)
                {
                    d = pts[1] - pts[0];
                }
                else if (i == n - 1)
                {
                    d = pts[n - 1] - pts[n - 2];
                }
                else
                {
                    d = pts[i + 1] - pts[i - 1];
                    if (d.sqrMagnitude < 1e-12f)
                    {
                        d = pts[i + 1] - pts[i];
                    }
                }
                Vector3 t = SafeNormalize(d, prev);
                tangentFrames.Add(t);
                prev = t;
            }

            // 最初の法線：ワールド上方向を接線に直交する成分へ射影
            Vector3 t0 = tangentFrames[0];
            Vector3 n0;
            if (Mathf.Abs(Vector3.Dot(t0, Vector3.up)) > 0.999f)
            {
                n0 = Vector3.right;
            }
            else
            {
                n0 = Vector3.up;
            }
            n0 = n0 - t0 * Vector3.Dot(n0, t0);
            n0 = SafeNormalize(n0, AnyPerpendicular(t0));
            normalFrames.Add(n0);

            // 以降は回転で運ぶ
            for (int i = 1; i < n; i++)
            {
                Vector3 pt = tangentFrames[i - 1];
                Vector3 t = tangentFrames[i];
                Vector3 nrm = Quaternion.FromToRotation(pt, t) * normalFrames[i - 1];
                nrm = nrm - t * Vector3.Dot(nrm, t);
                nrm = SafeNormalize(nrm, AnyPerpendicular(t));
                normalFrames.Add(nrm);
            }
        }

        private static Vector3 AnyPerpendicular(Vector3 t)
        {
            Vector3 axis = Mathf.Abs(t.y) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 p = axis - t * Vector3.Dot(axis, t);
            return p.sqrMagnitude < 1e-12f ? Vector3.right : p.normalized;
        }

        private static Vector3 SafeNormalize(Vector3 v, Vector3 fallback)
        {
            float sq = v.sqrMagnitude;
            if (sq < 1e-14f || float.IsNaN(sq) || float.IsInfinity(sq))
            {
                return fallback;
            }
            return v / Mathf.Sqrt(sq);
        }

        // ---------------------------------------------------------------
        // 中心線（再サンプル + 間引き）
        // ---------------------------------------------------------------

        private static void FillCenterline(Vector3[] points, int count, CableMeshOptions options, List<Vector3> result)
        {
            result.Clear();
            if (points == null)
            {
                return;
            }
            count = Mathf.Min(count, points.Length);

            // 重複点の除去
            dedupBuffer.Clear();
            for (int i = 0; i < count; i++)
            {
                Vector3 p = points[i];
                if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z))
                {
                    continue;
                }
                if (dedupBuffer.Count == 0 ||
                    Vector3.Distance(dedupBuffer[dedupBuffer.Count - 1], p) >= DUPLICATE_DISTANCE)
                {
                    dedupBuffer.Add(p);
                }
            }
            if (dedupBuffer.Count < 2)
            {
                return;
            }

            bool limitAngle = options.simplifyTolerance > 0f && options.maxBendAngle > 0f;
            if (options.sampleSpacing <= 0f)
            {
                result.AddRange(dedupBuffer);
            }
            else
            {
                Resample(dedupBuffer, EffectiveSampleSpacing(options), result);
            }

            if (options.simplifyTolerance > 0f && result.Count > 2)
            {
                Simplify(result, options.simplifyTolerance, limitAngle ? options.maxBendAngle * Mathf.Deg2Rad : 0f);
            }
        }

        /// <summary>
        /// 実際に中心線を取り直す間隔 (m)。角度で間引くときは、細いケーブルのきつい曲がりも拾えるよう、
        /// 半径より粗くは取らない（余分な点はあとで間引かれる）。
        /// </summary>
        public static float EffectiveSampleSpacing(CableMeshOptions options)
        {
            float spacing = options.sampleSpacing;
            bool limitAngle = options.simplifyTolerance > 0f && options.maxBendAngle > 0f;
            if (limitAngle) spacing = Mathf.Min(spacing, Mathf.Max(options.radius, MIN_ANGLE_SPACING));
            return Mathf.Max(spacing, MIN_SPACING);
        }

        /// <summary>centripetal Catmull-Rom で補間し、弧長がほぼ spacing おきになるよう点を打つ。</summary>
        private static void Resample(List<Vector3> src, float spacing, List<Vector3> result)
        {
            int n = src.Count;

            // 補間曲線を細かい折れ線にする
            denseBuffer.Clear();
            denseBuffer.Add(src[0]);
            for (int i = 0; i < n - 1; i++)
            {
                Vector3 p1 = src[i];
                Vector3 p2 = src[i + 1];
                Vector3 p0 = i > 0 ? src[i - 1] : 2f * src[0] - src[1];
                Vector3 p3 = i + 2 < n ? src[i + 2] : 2f * src[n - 1] - src[n - 2];

                float t0 = 0f;
                float t1 = t0 + Mathf.Sqrt(Vector3.Distance(p0, p1));
                float t2 = t1 + Mathf.Sqrt(Vector3.Distance(p1, p2));
                float t3 = t2 + Mathf.Sqrt(Vector3.Distance(p2, p3));

                float chord = Vector3.Distance(p1, p2);
                int steps = Mathf.Clamp(Mathf.CeilToInt(chord / spacing * 8f), 4, 512);
                for (int s = 1; s <= steps; s++)
                {
                    if (s == steps)
                    {
                        denseBuffer.Add(p2);
                    }
                    else
                    {
                        float t = Mathf.Lerp(t1, t2, (float)s / steps);
                        denseBuffer.Add(EvaluateCatmullRom(p0, p1, p2, p3, t0, t1, t2, t3, t));
                    }
                }
            }

            // 弧長で等間隔に打ち直す
            result.Add(denseBuffer[0]);
            float cum = 0f;
            float next = spacing;
            for (int j = 1; j < denseBuffer.Count; j++)
            {
                Vector3 a = denseBuffer[j - 1];
                Vector3 b = denseBuffer[j];
                float segLen = Vector3.Distance(a, b);
                if (segLen <= 0f)
                {
                    continue;
                }
                while (cum + segLen >= next)
                {
                    float u = (next - cum) / segLen;
                    result.Add(Vector3.Lerp(a, b, u));
                    next += spacing;
                }
                cum += segLen;
            }

            // 終点は入力と厳密に一致させる（直前の点が近すぎるなら置き換える）
            Vector3 last = src[n - 1];
            if (result.Count > 1 && Vector3.Distance(result[result.Count - 1], last) < spacing * 0.1f)
            {
                result[result.Count - 1] = last;
            }
            else
            {
                result.Add(last);
            }
        }

        private static Vector3 EvaluateCatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3,
            float t0, float t1, float t2, float t3, float t)
        {
            Vector3 a1 = (t1 - t) / (t1 - t0) * p0 + (t - t0) / (t1 - t0) * p1;
            Vector3 a2 = (t2 - t) / (t2 - t1) * p1 + (t - t1) / (t2 - t1) * p2;
            Vector3 a3 = (t3 - t) / (t3 - t2) * p2 + (t - t2) / (t3 - t2) * p3;
            Vector3 b1 = (t2 - t) / (t2 - t0) * a1 + (t - t0) / (t2 - t0) * a2;
            Vector3 b2 = (t3 - t) / (t3 - t1) * a2 + (t - t1) / (t3 - t1) * a3;
            return (t2 - t) / (t2 - t1) * b1 + (t - t1) / (t2 - t1) * b2;
        }

        /// <summary>
        /// Douglas-Peucker（スタック版）。始点と終点は必ず残す。
        /// maxAngle（ラジアン）が正なら、残した点の間で向きが maxAngle より大きく変わる所も分ける。
        /// ずれだけで間引くと、きつい曲がりほど 1 か所の折れが大きくなって角張って見えるため。
        /// </summary>
        private static void Simplify(List<Vector3> pts, float tolerance, float maxAngle)
        {
            int n = pts.Count;
            // turnBuffer[i] = 点 1〜i での向きの変化の合計
            turnBuffer.Clear();
            turnBuffer.Add(0f);
            if (maxAngle > 0f)
            {
                float total = 0f;
                for (int i = 1; i < n - 1; i++)
                {
                    total += Vector3.Angle(pts[i] - pts[i - 1], pts[i + 1] - pts[i]) * Mathf.Deg2Rad;
                    turnBuffer.Add(total);
                }
            }
            keepBuffer.Clear();
            for (int i = 0; i < n; i++)
            {
                keepBuffer.Add(false);
            }
            keepBuffer[0] = true;
            keepBuffer[n - 1] = true;

            stackBuffer.Clear();
            stackBuffer.Add(0);
            stackBuffer.Add(n - 1);
            while (stackBuffer.Count > 0)
            {
                int end = stackBuffer[stackBuffer.Count - 1];
                int start = stackBuffer[stackBuffer.Count - 2];
                stackBuffer.RemoveRange(stackBuffer.Count - 2, 2);

                float maxDist = -1f;
                int maxIndex = -1;
                for (int i = start + 1; i < end; i++)
                {
                    float d = DistancePointSegment(pts[i], pts[start], pts[end]);
                    if (d > maxDist)
                    {
                        maxDist = d;
                        maxIndex = i;
                    }
                }
                if (maxIndex < 0) continue;
                bool split = maxDist > tolerance;
                if (!split && maxAngle > 0f)
                {
                    // 区間の中での向きの変化が大きいなら、変化を半分ずつに分ける点で切る
                    float turn = turnBuffer[end - 1] - turnBuffer[start];
                    if (turn > maxAngle)
                    {
                        split = true;
                        float half = turnBuffer[start] + turn * 0.5f;
                        maxIndex = start + 1;
                        while (maxIndex < end - 1 && turnBuffer[maxIndex] < half) maxIndex++;
                    }
                }
                if (split)
                {
                    keepBuffer[maxIndex] = true;
                    stackBuffer.Add(start);
                    stackBuffer.Add(maxIndex);
                    stackBuffer.Add(maxIndex);
                    stackBuffer.Add(end);
                }
            }

            simplifyTemp.Clear();
            for (int i = 0; i < n; i++)
            {
                if (keepBuffer[i])
                {
                    simplifyTemp.Add(pts[i]);
                }
            }
            pts.Clear();
            pts.AddRange(simplifyTemp);
        }

        private static float DistancePointSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float sq = ab.sqrMagnitude;
            if (sq < 1e-14f)
            {
                return Vector3.Distance(p, a);
            }
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / sq);
            return Vector3.Distance(p, a + ab * t);
        }
    }
}
#endif
