// v1.1.0 のコードで、互換確認用のシーンとケーブルを作る（一時的なスクリプト）。
// 使い方：タグ v1.1.0 の作業ツリー（の写し）の Assets/Editor にこのファイルを置き、
//   Unity.exe -batchmode -projectPath <写し> -executeMethod MakeFixtures110.Run -logFile <log>
// を実行する。できた Assets/CableGeneratorDev/Tests/Fixtures/v1.1.0 を、リポジトリへ写す。
// 1.0.0 の fixture（make_fixtures_v1.0.0.cs）にあるものは作らない。1.1.0 で足した機能だけを入れる。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TokageWorks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class MakeFixtures110
{
    const string ROOT = "Assets/CableGeneratorDev/Tests/Fixtures/v1.1.0";
    const string CABLES = ROOT + "/Cables";
    const string MATS = ROOT + "/Materials";
    const string CONNECTORS = ROOT + "/Connectors";
    const string SCENE = ROOT + "/Fixture_v1.1.0.unity";
    // 1.0.0 にあった種類の数（TYPES の先頭 12 個）。それより後ろが 1.1.0 で足した種類
    const int OLD_TYPE_COUNT = 12;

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
        CableAssetBaker.EnsureFolder(CONNECTORS);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        // ---------- 置き場 ----------
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Floor";
        floor.transform.position = new Vector3(0, -0.05f, 0);
        floor.transform.localScale = new Vector3(24, 0.1f, 14);

        // 壁（x = 6 の面が手前）
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = "Wall";
        wall.transform.position = new Vector3(6.05f, 1f, 4f);
        wall.transform.localScale = new Vector3(0.1f, 2f, 4f);

        // つなぐ先（+Z がケーブルの出ていく向き）。機材 Mixer に、タグ付きの差し込み口を作る
        var mixer = GameObject.CreatePrimitive(PrimitiveType.Cube);
        mixer.name = "Mixer";
        mixer.transform.position = new Vector3(-4f, 0.05f, 4f);
        mixer.transform.localScale = new Vector3(0.4f, 0.1f, 0.3f);
        Transform phonePort = CablePort.Create(mixer.transform, new Vector3(-3.8f, 0.05f, 4.05f), Vector3.right, CableConnectorType.Phone);
        Transform rcaPort = CablePort.Create(mixer.transform, new Vector3(-3.8f, 0.05f, 3.95f), Vector3.right, CableConnectorType.Rca);
        var amp = new GameObject("Amp").transform;
        amp.position = new Vector3(-1.5f, 0f, 4.2f);
        Transform ampIn = CablePort.Create(amp, new Vector3(-1.5f, 0.08f, 4.2f), Vector3.back, CableConnectorType.Rca);

        cablesRoot = new GameObject("Cables").transform;

        table.AppendLine("| ケーブル | 何を確かめるか | 頂点 | 三角形の数 | サブメッシュ | 粒子 |");
        table.AppendLine("|---|---|---|---|---|---|");

        // ---------- N: 1.1.0 で足した種類を 1 本ずつ ----------
        for (int i = OLD_TYPE_COUNT; i < CablePresets.TYPES.Length; i++)
        {
            var p = CablePresets.TYPES[i];
            float x = -10f + (i - OLD_TYPE_COUNT) * 1.15f;
            var w = NewWorking(new Vector3(x, 0, -5f + 0.4f), new Vector3(x + 0.3f, 0, -2.9f));
            p.Apply(w.settings);
            w.settings.seed = 1100 + i;
            w.autoLength = true;
            w.lengthSlack = 0.25f;
            StandEnds(w);
            w.ApplyAutoLength();
            Bake($"N{i:00}_Type", "種類: " + p.name, w);
        }

        // ---------- K: ケーブルの色 7 色（端子つき） ----------
        foreach (CableColor color in Enum.GetValues(typeof(CableColor)))
        {
            float x = -10f + (int)color * 1.2f;
            var w = NewWorking(new Vector3(x, 0, -2.0f), new Vector3(x + 0.4f, 0, -0.4f));
            CablePresets.Find("フォーンケーブル").Apply(w.settings);
            w.settings.color = color;
            w.settings.seed = 2100 + (int)color;
            w.settings.cableLength = 2.4f;
            StandEnds(w);
            Bake($"K{(int)color}_Color", "ケーブルの色: " + color, w);
        }

        // ---------- F: 留める・束ねる ----------
        CableData floorRun;
        {
            // 床をまっすぐテープで留める
            var w = NewWorking(new Vector3(-10f, 0, 1f), new Vector3(-7f, 0, 1.2f));
            w.settings.seed = 3101;
            LayEnds(w);
            foreach (float x in new[] { -9.4f, -8.8f, -8.2f, -7.6f }) Fasten(w, new Vector3(x, 0, 1f), Vector3.up, CableFastenerType.Tape);
            w.autoLength = true;
            w.lengthSlack = 0.05f;
            w.ApplyAutoLength();
            floorRun = Bake("F0_FloorTape", "床をテープで留める（4 か所）", w);
        }
        {
            // F0 の横に束ねる（留め具が元のケーブルまでまたぐ）
            var w = NewWorking(new Vector3(-10f, 0, 1.4f), new Vector3(-7f, 0, 1.6f));
            CablePresets.Find("RCA ケーブル").Apply(w.settings);
            w.settings.seed = 3102;
            StandEnds(w);
            var leaderPoints = new List<CableControlPoint>();
            foreach (var cp in floorRun.controlPoints) leaderPoints.Add(cp.Clone());
            var occupied = new List<CableBundle.Occupied>();
            // 保存したケーブルの点は、保存したオブジェクトのローカル座標
            Matrix4x4 leaderToWorld = cablesRoot.Find("F0_FloorTape").localToWorldMatrix;
            CableBundle.CollectOccupied(leaderPoints, leaderToWorld, floorRun.settings, occupied);
            List<CableControlPoint> pins;
            string error;
            if (!CableBundle.TryBuild(leaderPoints, leaderToWorld, floorRun.settings, w.settings.Radius, w.settings.Radius,
                    w.controlPoints[0].position, w.controlPoints[1].position, occupied, null, out pins, out error))
                throw new Exception("F1_Bundle: " + error);
            w.controlPoints.InsertRange(1, pins);
            w.autoLength = true;
            w.lengthSlack = 0.05f;
            w.ApplyAutoLength();
            Bake("F1_Bundle", "F0 の横に束ねる（留め具が 2 本をまたぐ）", w);
        }
        {
            // 床を進み、角を曲がり、壁をクリップで上がる。留め具は黒
            var w = NewWorking(new Vector3(3f, 0, 2.5f), new Vector3(6f, 1.6f, 4.5f));
            w.settings.seed = 3103;
            w.settings.fastenTapeColor = CableFastenerColor.Black;
            w.controlPoints[0].LayOnSurface(w.settings.Radius);
            w.controlPoints[1].surfaceNormal = Vector3.left;
            w.controlPoints[1].surfacePoint = new Vector3(6f, 1.6f, 4.5f);
            w.controlPoints[1].position = new Vector3(6f - w.settings.Radius, 1.6f, 4.5f);
            Fasten(w, new Vector3(4f, 0, 2.5f), Vector3.up, CableFastenerType.Tape);
            Fasten(w, new Vector3(4f, 0, 4.5f), Vector3.up, CableFastenerType.Tape);
            Fasten(w, new Vector3(5.5f, 0, 4.5f), Vector3.up, CableFastenerType.Tape);
            Fasten(w, new Vector3(6f, 0.5f, 4.5f), Vector3.left, CableFastenerType.Clip);
            Fasten(w, new Vector3(6f, 1.1f, 4.5f), Vector3.left, CableFastenerType.Clip);
            w.autoLength = true;
            w.lengthSlack = 0.05f;
            w.ApplyAutoLength();
            Bake("F2_CornerAndWall", "床の角を曲がり、壁をクリップで上がる（留め具は黒）", w);
        }

        // ---------- G: 登録した端子 ----------
        CableConnectorDefinition definition;
        {
            var red = MakeMaterial("FixtureConnector_Red", new Color(0.7f, 0.1f, 0.1f));
            Mesh cube = Object.Instantiate(Resources.GetBuiltinResource<Mesh>("Cube.fbx"));
            cube.name = "FixtureConnectorMesh";
            AssetDatabase.CreateAsset(cube, CONNECTORS + "/FixtureConnectorMesh.asset");
            definition = ScriptableObject.CreateInstance<CableConnectorDefinition>();
            definition.displayName = "Fixture の端子";
            definition.mesh = cube;
            definition.materials = new[] { red };
            definition.meshScale = 0.02f;
            definition.forwardAxis = CableConnectorAxis.PlusZ;
            definition.upAxis = CableConnectorAxis.PlusY;
            definition.cableEntry = new Vector3(0f, 0f, -0.5f);
            definition.seatLength = 12f;
            definition.maxCableDiameter = 9f;
            AssetDatabase.CreateAsset(definition, CONNECTORS + "/FixtureConnector.asset");
            AssetDatabase.SaveAssets();

            var w = NewWorking(new Vector3(-10f, 0, 3f), new Vector3(-9f, 0, 4.4f));
            w.settings.seed = 4101;
            w.settings.cableLength = 2.4f;
            w.settings.startConnector = CableConnectorType.Custom;
            w.settings.startCustomConnector = definition;
            w.settings.endConnector = CableConnectorType.UsbC;
            StandEnds(w);
            Bake("G0_CustomConnector", "登録した端子（始点）と USB Type-C（終点）", w);
        }

        // ---------- P: タグ付きの差し込み口につなぐ ----------
        {
            // ウィンドウで差し込み口を選んで作った形（autoRouted は false）
            var w = NewWorking(phonePort.position, new Vector3(-2.6f, 0, 3.0f));
            CablePresets.Find("フォーンケーブル").Apply(w.settings);
            w.settings.seed = 5101;
            w.settings.cableLength = 2.2f;
            w.controlPoints[1].StandOnSurface(w.settings.Radius, true);
            CableAutoRouter.ApplyTerminal(w, true, phonePort);
            w.fromPath = CableAutoRouter.GetPath(phonePort);
            float before;
            CableAutoRouter.EnsureLengthForTerminals(w, out before);
            Bake("P0_TaggedPort", "タグ付きの差し込み口（名前に [フォーン]）につないだ形", w);
        }

        // ---------- S: スクリプトで作った形（1.1.0 で足した項目） ----------
        Connect(new CableConnection
        {
            name = "S0_ScriptFasten",
            fromPath = CableAutoRouter.GetPath(rcaPort),
            toPath = CableAutoRouter.GetPath(ampIn),
            preset = "RCA ケーブル",
            slack = 0.1f,
            seed = 6101,
            color = "Blue",
            waypoints = new[] { new Vector3(-3.2f, 0f, 3.6f), new Vector3(-2.2f, 0f, 3.6f) },
            waypointPinned = new[] { true, true },
            waypointFastener = new[] { "Tape", "Clip" },
            waypointNormal = new[] { Vector3.up, Vector3.up },
        }, "スクリプトで作った形（色、留める中間点 2 つ）");
        Connect(new CableConnection
        {
            name = "S1_ScriptTripleAndCustom",
            fromPath = "Mixer",
            toPath = "Amp",
            preset = "AV ケーブル",
            slack = 0.3f,
            seed = 6102,
            tripleCord = true,
            tripleJackPitch = 0.02f,
            endCustomConnector = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(definition)),
        }, "スクリプトで作った形（3 本並び、終点は登録した端子）");

        // ---------- 保存 ----------
        EditorSceneManager.SaveScene(scene, SCENE);
        AssetDatabase.SaveAssets();

        var sb = new StringBuilder();
        sb.AppendLine("# Fixture v1.1.0");
        sb.AppendLine();
        sb.AppendLine("公開版 1.1.0（タグ `v1.1.0`）のコードで作ったシーンとケーブル。互換の確認に使う。中身は手で直さない。");
        sb.AppendLine("1.0.0 の fixture にあるもの（はじめの 12 種類、置き方、中間点、巻きつけなど）は入れていない。1.1.0 で足した機能だけ。");
        sb.AppendLine();
        sb.AppendLine("- `Fixture_v1.1.0.unity`：シーン。ケーブルは `Cables` の下。つなぐ先（`Mixer`・`Amp` の下の `Port_… [端子]`）もある。");
        sb.AppendLine("- `Cables/*.asset`：`CableData`。メッシュはサブアセット（1.1.0 が作った結果）。");
        sb.AppendLine("- `Connectors/`：登録した端子（`CableConnectorDefinition`）と、そのメッシュ。`Materials/`：そのマテリアル。");
        sb.AppendLine("- ケーブルと端子のマテリアルは、ツールが `Assets/CableGenerator` に作ったもの（リポジトリには入れていない）を指す。fixture を開いた所に無ければ、参照は切れている。テストはマテリアルを見ない。");
        sb.AppendLine($"- 作った日：{DateTime.Now:yyyy-MM-dd}。作り方：`tools/fixtures/make_fixtures_v1.1.0.cs` を `-executeMethod` で実行した。");
        sb.AppendLine();
        sb.Append(table);
        File.WriteAllText(ROOT + "/README.md", sb.ToString(), new UTF8Encoding(false));
        AssetDatabase.ImportAsset(ROOT + "/README.md");

        if (AssetDatabase.IsValidFolder("Assets/CableGenerator"))
        {
            foreach (string guid in AssetDatabase.FindAssets("", new[] { "Assets/CableGenerator" }))
                Debug.Log("GENERATED " + AssetDatabase.GUIDToAssetPath(guid));
        }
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

    static void Fasten(CableData w, Vector3 surfacePoint, Vector3 normal, CableFastenerType type)
    {
        w.controlPoints.Insert(w.controlPoints.Count - 1, CableFasten.Create(surfacePoint, normal, w.settings.Radius, type));
    }

    static CableData Bake(string name, string note, CableData w)
    {
        string msg;
        if (!CablePipeline.Generate(w, out msg)) throw new Exception(name + ": " + msg);
        CablePipeline.SimulateBlocking(w);
        CableData asset;
        GameObject go = CableAssetBaker.BakeNew(w, CABLES, name, out asset);
        Object.DestroyImmediate(w);
        if (go == null) throw new Exception(name + ": BakeNew failed");
        go.transform.SetParent(cablesRoot, true);
        Record(asset, note);
        return asset;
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
}
