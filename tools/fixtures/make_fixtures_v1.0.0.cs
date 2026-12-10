// v1.0.0 のコードで、互換確認用のシーンとケーブルを作る（一時的なスクリプト。fixture を作ったら作業ツリーごと消す）
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TokageWorks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class MakeFixtures
{
    const string ROOT = "Assets/CableGeneratorDev/Tests/Fixtures/v1.0.0";
    const string CABLES = ROOT + "/Cables";
    const string MATS = ROOT + "/Materials";
    const string SCENE = ROOT + "/Fixture_v1.0.0.unity";

    static readonly StringBuilder table = new StringBuilder();
    static Transform cablesRoot;

    public static void Run()
    {
        try
        {
            Build();
            Debug.Log("FIXTURE OK");
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError("FIXTURE FAIL " + e);
            EditorApplication.Exit(1);
        }
    }

    static void Build()
    {
        AssetDatabase.DeleteAsset(ROOT);
        CableMaterialLibrary.Selected = CableMaterialKind.Standard;
        CableAssetBaker.EnsureFolder(CABLES);
        CableAssetBaker.EnsureFolder(MATS);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        // ---------- 置き場 ----------
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Floor";
        floor.transform.position = new Vector3(0, -0.05f, 0);
        floor.transform.localScale = new Vector3(15, 0.1f, 11);

        var desk = GameObject.CreatePrimitive(PrimitiveType.Cube);
        desk.name = "Desk";
        desk.transform.position = new Vector3(-4f, 0.36f, 4f);
        desk.transform.localScale = new Vector3(1.4f, 0.72f, 0.7f);

        var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "Pole";
        pole.transform.position = new Vector3(3f, 0.6f, 4f);
        pole.transform.localScale = new Vector3(0.03f, 0.6f, 0.03f);

        // つなぐ先（+Z がケーブルの出ていく向き）
        var gear = new GameObject("Gear").transform;
        gear.position = new Vector3(-4f, 0.72f, 4f);
        var gearBody = GameObject.CreatePrimitive(PrimitiveType.Cube);
        gearBody.name = "Body";
        gearBody.transform.SetParent(gear, false);
        gearBody.transform.localPosition = new Vector3(0, 0.05f, 0);
        gearBody.transform.localScale = new Vector3(0.4f, 0.1f, 0.3f);
        Transform outA = Terminal(gear, "OutA", new Vector3(0.2f, 0.05f, 0.05f), Vector3.right);
        Terminal(gear, "OutB", new Vector3(0.2f, 0.05f, -0.05f), Vector3.right);
        var amp = new GameObject("Amp").transform;
        amp.position = new Vector3(-1.5f, 0f, 4.2f);
        Terminal(amp, "In", new Vector3(0f, 0.08f, 0f), Vector3.back);
        var wall = new GameObject("Wall").transform;
        wall.position = new Vector3(6.5f, 0f, 1.5f);
        Terminal(wall, "Socket", new Vector3(0f, 0.3f, 0f), Vector3.left);

        cablesRoot = new GameObject("Cables").transform;

        var redMat = MakeMaterial("FixtureCable_Red", new Color(0.7f, 0.1f, 0.1f));
        var blueMat = MakeMaterial("FixtureConnector_Blue", new Color(0.1f, 0.2f, 0.7f));

        table.AppendLine("| ケーブル | 何を確かめるか | 頂点 | 三角形の数 | サブメッシュ | 粒子 |");
        table.AppendLine("|---|---|---|---|---|---|");

        // ---------- A: 種類（TYPES）を 1 本ずつ ----------
        for (int i = 0; i < CablePresets.TYPES.Length; i++)
        {
            var p = CablePresets.TYPES[i];
            float x = -6.5f + i * 1.15f;
            var w = NewWorking(new Vector3(x, 0, -5f + 0.4f), new Vector3(x + 0.3f, 0, -2.6f));
            p.apply(w.settings);
            w.settings.cableLength = 3.2f;
            w.settings.seed = 1000 + i;
            StandEnds(w);
            Bake($"A{i:00}_Type", "種類: " + p.name, w);
        }

        // ---------- B: 置き方（STYLES）と設定の違い ----------
        for (int i = 0; i < CablePresets.STYLES.Length; i++)
        {
            var p = CablePresets.STYLES[i];
            float x = -6.5f + i * 1.6f;
            var w = NewWorking(new Vector3(x, 0, -2.0f), new Vector3(x + 0.5f, 0, 0.1f));
            CablePresets.TYPES[0].apply(w.settings);
            p.apply(w.settings);
            w.settings.cableLength = 4f;
            w.settings.seed = 2000 + i;
            LayEnds(w);
            Bake($"B{i}_Style", "置き方: " + p.name, w);
        }
        {
            var w = NewWorking(new Vector3(-1.5f, 0, -2.0f), new Vector3(-0.8f, 0, 0.1f));
            var s = w.settings;
            s.cableLength = 3.5f; s.diameter = 0.012f; s.seed = 777;
            s.generateLightmapUv = true; s.useFloorPlane = true; s.floorHeight = 0f;
            s.selfCollision = false; s.radialSegments = 6; s.capRings = 0; s.maxBendAngle = 15f;
            s.meanderStrength = 0.9f; s.loopAmount = 0.8f; s.gatherLoops = true; s.substeps = 4; s.maxSteps = 600;
            LayEnds(w);
            Bake("B3_Settings", "設定の違い（UV2、床の面、自己衝突 OFF、断面 6、キャップ 0 など）", w);
        }
        {
            var w = NewWorking(new Vector3(0.3f, 0, -2.0f), new Vector3(1.8f, 0, -0.2f));
            w.autoLength = true;
            w.lengthSlack = 0.35f;
            LayEnds(w);
            w.ApplyAutoLength();
            Bake("B4_AutoLength", "長さの自動（余り 35 %）", w);
        }
        {
            var w = NewWorking(new Vector3(2.6f, 0, -2.0f), new Vector3(3.6f, 0, 0.1f));
            w.settings.cableLength = 3f;
            w.settings.startConnector = CableConnectorType.Rca;
            w.settings.endConnector = CableConnectorType.Rca;
            w.material = redMat;
            w.connectorMaterial = blueMat;
            StandEnds(w);
            Bake("B5_CustomMaterials", "マテリアルを指定（線は赤、端子は青）", w);
        }

        // ---------- C: 端子 10 種類・色 4 色・回転・大きさ ----------
        var pairs = new[]
        {
            (CableConnectorType.Rca, CableConnectorType.UsbA),
            (CableConnectorType.UsbB, CableConnectorType.XlrMale),
            (CableConnectorType.XlrFemale, CableConnectorType.Phone),
            (CableConnectorType.AcPlug2P, CableConnectorType.AcPlug2PE),
            (CableConnectorType.IecC13, CableConnectorType.CType30A),
        };
        for (int i = 0; i < pairs.Length; i++)
        {
            float x = -6.5f + i * 1.5f;
            var w = NewWorking(new Vector3(x, 0, 0.8f), new Vector3(x + 0.4f, 0, 2.6f));
            var s = w.settings;
            s.cableLength = 3f;
            s.seed = 3000 + i;
            s.startConnector = pairs[i].Item1;
            s.endConnector = pairs[i].Item2;
            s.connectorColor = (CableConnectorColor)(i % 4);
            s.connectorScale = i == 4 ? 1.5f : 1f;
            s.startConnectorRoll = 30f * i;
            s.endConnectorRoll = -45f;
            StandEnds(w);
            Bake($"C{i}_Connectors", $"端子: {pairs[i].Item1} → {pairs[i].Item2}、色 {s.connectorColor}", w);
        }
        {
            var w = NewWorking(new Vector3(1.2f, 0, 0.8f), new Vector3(1.6f, 0, 2.6f));
            w.settings.cableLength = 3f;
            w.settings.startConnector = CableConnectorType.XlrFemale;
            w.settings.endConnector = CableConnectorType.None;
            w.settings.connectorColor = CableConnectorColor.Black;
            StandEnds(w);
            Bake("C5_OneEnd", "片側だけ端子", w);
        }

        // ---------- D: 経路・手で直した形・巻きつけ・つなぐ先 ----------
        {
            var w = NewWorking(new Vector3(-6.5f, 0, 3.0f), new Vector3(-5.2f, 0, 4.8f));
            w.settings.cableLength = 4.5f;
            LayEnds(w);
            w.controlPoints.Insert(1, new CableControlPoint { position = new Vector3(-6.3f, 0.004f, 4.5f), pinned = false });
            w.controlPoints.Insert(2, new CableControlPoint { position = new Vector3(-5.5f, 0.004f, 3.3f), pinned = true, useDirection = true, direction = Vector3.right });
            Bake("D0_Waypoints", "中間点（ガイドと固定点、向き指定）", w);
        }
        {
            var w = NewWorking(new Vector3(-2.8f, 0, 2.6f), new Vector3(-1.2f, 0, 3.2f));
            w.settings.cableLength = 2.5f;
            LayEnds(w);
            Bake("D1_EditedShape", "手で直した形（粒子の固定、shapeEdited）", w, d =>
            {
                int n = d.positions.Length;
                for (int k = n / 3; k < n / 3 + 3; k++) d.userPinned[k] = true;
                d.positions[n / 2] += new Vector3(0, 0.05f, 0);
                d.shapeEdited = true;
            });
        }
        {
            Vector3 a = new Vector3(2.2f, 0, 3.0f);
            var w = NewWorking(a, new Vector3(3.8f, 0, 5.0f));
            w.settings.cableLength = 4.5f;
            LayEnds(w);
            var wrap = CableWrap.Create(new Vector3(3f, 0.25f, 4f), new Vector3(3f, 0.85f, 4f), 0.015f, a);
            w.controlPoints.Insert(1, wrap);
            Bake("D2_Wrap", "巻きつけ（棒の半径 15mm）", w);
        }
        {
            // ウィンドウで「つなぐ先」を選んで作った形（autoRouted は false）
            var w = NewWorking(outA.position, new Vector3(-2.6f, 0, 3.0f));
            w.settings.cableLength = 2.2f;
            w.settings.startConnector = CableConnectorType.Rca;
            w.settings.endConnector = CableConnectorType.Rca;
            w.controlPoints[1].surfaceNormal = Vector3.up;
            w.controlPoints[1].surfacePoint = w.controlPoints[1].position;
            w.controlPoints[1].StandOnSurface(w.settings.Radius, true);
            CableAutoRouter.ApplyTerminal(w, true, outA);
            w.fromPath = CableAutoRouter.GetPath(outA);
            float before;
            CableAutoRouter.EnsureLengthForTerminals(w, out before);
            Bake("D3_WindowLink", "ウィンドウでつないだ形（fromPath だけ、autoRouted なし）", w);
        }
        // スクリプト（CableAutoRouter.Connect）で作った形
        Connect(new CableConnection
        {
            name = "D4_ScriptRoute",
            fromPath = "Gear/OutB",
            toPath = "Amp/In",
            preset = "RCA ケーブル",
            slack = 0.25f,
            seed = 4242,
            waypoints = new[] { new Vector3(-2.8f, 0.004f, 4.6f) },
            waypointPinned = new[] { false },
            connectorColor = "White",
        }, "スクリプトで作った形（routeJson、中間点 1 つ）");
        var strip = CableProps.Place(CableProps.ENTRIES[0], new Vector3(5f, 0f, 3.2f), CableMaterialKind.Standard);
        Transform port = strip.GetComponentsInChildren<Transform>(true).First(t => t.name == "Port_Cord");
        Connect(new CableConnection
        {
            name = "D5_PropToWall",
            fromPath = CableAutoRouter.GetPath(port),
            toPath = "Wall/Socket",
            preset = "延長コード",
            slack = 0.2f,
            seed = 5151,
        }, "同梱の電源タップから壁へ（プレハブのつなぐ先）");

        // ---------- 保存 ----------
        EditorSceneManager.SaveScene(scene, SCENE);
        AssetDatabase.SaveAssets();

        var sb = new StringBuilder();
        sb.AppendLine("# Fixture v1.0.0");
        sb.AppendLine();
        sb.AppendLine("公開版 1.0.0（タグ `v1.0.0`、コミット 291a598）のコードで作ったシーンとケーブル。互換の確認に使う。中身は手で直さない。");
        sb.AppendLine();
        sb.AppendLine("- `Fixture_v1.0.0.unity`：シーン。ケーブルは `Cables` の下。つなぐ先（`Gear`、`Amp`、`Wall`、電源タップ）もある。");
        sb.AppendLine("- `Cables/*.asset`：`CableData`。メッシュはサブアセット（1.0.0 が作った結果）。");
        sb.AppendLine("- `Materials/`：B5 で指定したマテリアル。");
        sb.AppendLine($"- 作った日：{DateTime.Now:yyyy-MM-dd}。作り方：v1.0.0 の作業ツリーで一時的なスクリプトを `-executeMethod` で実行した。");
        sb.AppendLine();
        sb.Append(table);
        File.WriteAllText(ROOT + "/README.md", sb.ToString(), new UTF8Encoding(false));
        AssetDatabase.ImportAsset(ROOT + "/README.md");

        // 撮影（シーンは保存済みなので、カメラを動かしても保存しない）
        Shoot();

        // ツールが Assets/CableGenerator に作ったものを記録
        if (AssetDatabase.IsValidFolder("Assets/CableGenerator"))
        {
            foreach (string guid in AssetDatabase.FindAssets("", new[] { "Assets/CableGenerator" }))
                Debug.Log("GENERATED " + AssetDatabase.GUIDToAssetPath(guid));
        }
    }

    static Transform Terminal(Transform parent, string name, Vector3 local, Vector3 forward)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = local;
        t.rotation = Quaternion.LookRotation(forward, Vector3.up);
        return t;
    }

    static Material MakeMaterial(string name, Color color)
    {
        var m = new Material(Shader.Find("Standard")) { name = name };
        m.SetColor("_Color", color);
        AssetDatabase.CreateAsset(m, $"{MATS}/{name}.mat");
        return m;
    }

    static CableData NewWorking(Vector3 a, Vector3 b)
    {
        var w = ScriptableObject.CreateInstance<CableData>();
        w.settings = new CableSettings();
        w.EnsureEndpoints(a, b);
        foreach (var cp in w.controlPoints)
        {
            cp.surfaceNormal = Vector3.up;
            cp.surfacePoint = cp.position;
        }
        return w;
    }

    static void StandEnds(CableData w)
    {
        var s = w.settings;
        w.controlPoints[0].StandOnSurface(s.Radius, s.startConnector != CableConnectorType.None);
        w.controlPoints[w.controlPoints.Count - 1].StandOnSurface(s.Radius, s.endConnector != CableConnectorType.None);
        float before;
        CableAutoRouter.EnsureLengthForTerminals(w, out before);
    }

    static void LayEnds(CableData w)
    {
        foreach (var cp in w.controlPoints) cp.LayOnSurface(w.settings.Radius);
    }

    static void Bake(string name, string note, CableData w, Action<CableData> after = null)
    {
        string msg;
        if (!CablePipeline.Generate(w, out msg)) throw new Exception(name + ": " + msg);
        CablePipeline.SimulateBlocking(w);
        after?.Invoke(w);
        CableData asset;
        GameObject go = CableAssetBaker.BakeNew(w, CABLES, name, out asset);
        Object.DestroyImmediate(w);
        if (go == null) throw new Exception(name + ": BakeNew failed");
        go.transform.SetParent(cablesRoot, true);
        Record(asset, note);
    }

    static void Connect(CableConnection c, string note)
    {
        string msg;
        GameObject go = CableAutoRouter.Connect(c, CABLES, cablesRoot, out msg);
        if (go == null) throw new Exception(c.name + ": " + msg);
        if (!string.IsNullOrEmpty(msg)) Debug.Log("CONNECT NOTE " + c.name + ": " + msg);
        var asset = AssetDatabase.LoadAssetAtPath<CableData>($"{CABLES}/{c.name}.asset");
        Record(asset, note);
    }

    static void Record(CableData asset, string note)
    {
        Mesh m = asset.bakedMesh;
        table.AppendLine($"| {asset.name} | {note} | {m.vertexCount} | {m.triangles.Length / 3} | {m.subMeshCount} | {asset.positions.Length} |");
    }

    static void Shoot()
    {
        var camGo = new GameObject("FixtureShotCamera");
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.82f, 0.84f, 0.87f);
        cam.fieldOfView = 40f;
        string dir = Environment.GetEnvironmentVariable("FIXTURE_SHOT_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        Render(cam, new Vector3(0, 13f, -6.5f), new Vector3(0, 0, 0.2f), 1600, 1000, Path.Combine(dir, "fixture_v1.0.0_overview.png"));
        Render(cam, new Vector3(-6.5f, 3.2f, -0.5f), new Vector3(-4f, 0.3f, 1.8f), 1400, 900, Path.Combine(dir, "fixture_v1.0.0_connectors.png"));
        Render(cam, new Vector3(0.5f, 3.5f, 0.6f), new Vector3(1f, 0.3f, 4.0f), 1400, 900, Path.Combine(dir, "fixture_v1.0.0_links.png"));
        Object.DestroyImmediate(camGo);
    }

    static void Render(Camera cam, Vector3 pos, Vector3 target, int w, int h, string path)
    {
        cam.transform.position = pos;
        cam.transform.LookAt(target);
        var rt = new RenderTexture(w, h, 24) { antiAliasing = 8 };
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
    }
}
