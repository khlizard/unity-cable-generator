#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ケーブル生成ウィンドウの画面。上から順に進めれば作れる並びにしている。
    /// 「かんたん」ではよく使う項目だけを出し、「詳細」では同じ並びのまま各枠に項目が増える。
    /// </summary>
    public partial class CableGeneratorWindow
    {
        /// <summary>設定を変えたあとに要る更新の重さ</summary>
        private enum Change
        {
            None,
            // メッシュを作り直すだけでよい
            Mesh,
            // 形から作り直す
            Shape,
        }

        private static readonly string[] MODE_LABELS = { "かんたん", "詳細" };
        private static readonly Color START_COLOR = new Color(0.3f, 0.9f, 0.4f);
        private static readonly Color END_COLOR = new Color(1f, 0.4f, 0.35f);

        // この OnGUI の中で変えた設定に要る更新
        private Change pending;

        private void OnGUI()
        {
            EnsureWorking();
            serializedWorking.Update();
            pending = Change.None;
            EditorGUIUtility.wideMode = true;
            EditorGUIUtility.labelWidth = 132f;

            // 編集していたケーブルがシーンから消えたら、待機に戻す
            if (stage == Stage.Edit && editingObject == null && Event.current.type == EventType.Layout) ExitToIdle();
            if (stage == Stage.Idle)
            {
                if ((homeDirty || homeRows == null) && Event.current.type == EventType.Layout) RefreshHome();
                if (homeRows != null) DrawHome();
                DrawMessages();
                return;
            }

            DrawHeader();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            DrawType();
            DrawEnds();
            DrawStyle();
            if (detailed)
            {
                DrawPhysics();
                DrawMesh();
            }
            DrawFinish();
            EditorGUILayout.EndScrollView();
            DrawMessages();

            if (serializedWorking.ApplyModifiedProperties())
            {
                working.settings.Validate();
                working.lengthSlack = Mathf.Clamp(working.lengthSlack, 0f, 5f);
                serializedWorking.Update();
                changed = true;
                if (pending == Change.Shape) RefreshShape();
                else if (pending == Change.Mesh) UpdatePreview();
            }
        }

        // ---------- 部品 ----------

        private static void Header(string title)
        {
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        }

        private void Mark(Change change)
        {
            if (change > pending) pending = change;
        }

        private void Field(string path, string label, Change change)
        {
            SerializedProperty property = serializedWorking.FindProperty(path);
            if (property == null) return;
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip));
            if (EditorGUI.EndChangeCheck()) Mark(change);
        }

        private void ModeToggle(string label, CableSceneHandles.Mode mode, bool enabled, params GUILayoutOption[] options)
        {
            ModeToggle(new GUIContent(label), mode, enabled, options);
        }

        private void ModeToggle(GUIContent label, CableSceneHandles.Mode mode, bool enabled, params GUILayoutOption[] options)
        {
            using (new EditorGUI.DisabledScope(!enabled))
            {
                bool on = handles.mode == mode;
                bool next = GUILayout.Toggle(on, label, "Button", options);
                if (next != on) handles.SetMode(next ? mode : CableSceneHandles.Mode.None);
            }
        }

        // ---------- 上部 ----------

        private void DrawHeader()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                // いまの状態と、そこから出るボタンを、いつも同じ場所に出す
                GUILayout.Label(stage == Stage.Edit && editingAsset != null ? "編集中：" + editingAsset.name : "新しいケーブル", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                int mode = GUILayout.Toolbar(detailed ? 1 : 0, MODE_LABELS, EditorStyles.toolbarButton, GUILayout.Width(120f));
                if ((mode == 1) != detailed)
                {
                    detailed = mode == 1;
                    EditorPrefs.SetBool(PREF_DETAILED, detailed);
                }
                if (GUILayout.Button(new GUIContent("キャンセル", "保存せずに、最初の画面へ戻る"), EditorStyles.toolbarButton, GUILayout.Width(64f)))
                {
                    Cancel();
                    GUIUtility.ExitGUI();
                }
            }
        }

        // ---------- 1 プリセット ----------

        private void DrawType()
        {
            Header("1　プリセット");

            // プリセットが多いので、音響・映像・電源などの分類から選ぶ（「分類/名前」で Unity がサブメニューにする）
            int[] typeOfItem;
            string[] names = CablePresets.BuildTypeMenu(out typeOfItem);
            typeIndex = Mathf.Clamp(typeIndex, 0, CablePresets.TYPES.Length);
            int current = Mathf.Max(System.Array.IndexOf(typeOfItem, typeIndex - 1), 0);
            // 欄には名前だけを出す（Popup に任せると「分類/」まで出る）。押すとメニューを開き、選んだ結果は次の描画で受け取る
            Rect row = EditorGUILayout.GetControlRect();
            Rect field = EditorGUI.PrefixLabel(row, new GUIContent("プリセット", "用途（音響・映像・PC・電源・その他）から選ぶ。選ぶと、太さ・硬さ・端子・曲がり方がまとめて入る"));
            string label = names[current].Substring(names[current].LastIndexOf('/') + 1);
            if (EditorGUI.DropdownButton(field, new GUIContent(label), FocusType.Keyboard, EditorStyles.popup))
            {
                var menu = new GenericMenu();
                for (int k = 0; k < names.Length; k++)
                {
                    int value = typeOfItem[k] + 1;
                    menu.AddItem(new GUIContent(names[k]), k == current, () => { pickedType = value; Repaint(); });
                }
                menu.DropDown(field);
            }
            CableGuiProbe.Mark("type");
            if (pickedType >= 0)
            {
                int picked = pickedType;
                pickedType = -1;
                typeIndex = picked;
                if (picked > 0)
                {
                    Edit("Apply Cable Preset", () => CablePresets.TYPES[picked - 1].Apply(working.settings));
                    RefreshShape();
                }
            }
            // どちらの端にどの端子が付くか。置く順番（始点が先）を決める手がかりになる
            CableSettings typeSettings = working.settings;
            string ends = typeSettings.HasConnector
                ? $"始点：{typeSettings.ConnectorDisplayName(true)}\n終点：{typeSettings.ConnectorDisplayName(false)}"
                : "端子は付きません（線だけ）";
            // かんたんでは「3 本並び」の欄を出さないので、3 本並びのプリセットならここに書く
            if (!detailed && typeSettings.TripleCordActive) ends += "\n黄・白・赤の 3 本が並んだケーブル";
            EditorGUILayout.LabelField(" ", ends, EditorStyles.wordWrappedMiniLabel);

            // かんたんでは長さはいつも自動。自動を切った古いケーブルを開いたときだけ、全長の欄が出る
            if (detailed) Field("autoLength", "長さを自動で決める", Change.Shape);
            if (working.autoLength)
            {
                SerializedProperty slack = serializedWorking.FindProperty("lengthSlack");
                EditorGUI.BeginChangeCheck();
                float percent = EditorGUILayout.Slider(new GUIContent("たるみ (%)", "点を順に結んだ長さに、この割合の長さを足して全長にする（たるませる長さ）。大きいほど、うねりやループが増える。棒に巻きつけた所と、留めた点と点の間には足さない"),
                    slack.floatValue * 100f, 0f, 200f);
                CableGuiProbe.Mark("slack");
                if (EditorGUI.EndChangeCheck())
                {
                    slack.floatValue = percent / 100f;
                    Mark(Change.Shape);
                }
                // 両端を置くまでは、全長はまだ決まらない。たるみで足した長さも出す（たるみを変えたとき、どこがどれだけ変わるかの手がかり）
                string total = "—";
                if (working.controlPoints.Count >= 2)
                {
                    // 点を順に結んだ長さ（巻きつけは螺旋の長さ）より、どれだけ長いか。
                    // 全長が、端子をまっすぐ出すのに最低限要る長さで決まっているときは出さない（たるみ 0 % でも、端子のぶんが「たるみ」に見えるため）
                    float route = CableShapeInitializer.RouteLength(working.controlPoints, working.settings);
                    float minimum = CableShapeInitializer.MinimumLength(working.settings, working.controlPoints);
                    float added = slack.floatValue > 0f && working.settings.cableLength > minimum + 0.005f
                        ? working.settings.cableLength - route
                        : 0f;
                    total = added >= 0.005f
                        ? $"{working.settings.cableLength:0.00} m（たるみ +{added:0.00} m）"
                        : $"{working.settings.cableLength:0.00} m";
                }
                EditorGUILayout.LabelField("全長", total);
            }
            else
            {
                Field("settings.cableLength", "全長 (m)", Change.Shape);
            }

            EditorGUI.BeginChangeCheck();
            SerializedProperty diameter = serializedWorking.FindProperty("settings.diameter");
            // 確定してから反映する。打っている途中の値（25 の途中の 2 など）で、カールの線の直径が削られないように
            float mm = EditorGUILayout.DelayedFloatField(new GUIContent("直径 (mm)", diameter.tooltip), diameter.floatValue * 1000f);
            if (EditorGUI.EndChangeCheck())
            {
                diameter.floatValue = mm / 1000f;
                Mark(Change.Shape);
                typeIndex = 0;
            }
            DrawCoil();
            DrawTripleCord();
            // 硬さとマテリアルはプリセットと色で決まるので、かんたんでは出さない
            if (detailed)
            {
                EditorGUI.BeginChangeCheck();
                Field("settings.bendStiffness", "硬さ（曲がりにくさ）", Change.Shape);
                Field("settings.segmentLength", "粒子の間隔 (m)", Change.Shape);
                if (EditorGUI.EndChangeCheck()) typeIndex = 0;
            }
            DrawColor();
            if (detailed) Field("material", "マテリアル", Change.Mesh);
            if (CableMaterialLibrary.IsCustomMaterial(working.material))
            {
                EditorGUILayout.LabelField(" ", "ケーブルは自分のマテリアルのままです（色は端子にだけ付きます）", EditorStyles.wordWrappedMiniLabel);
            }
            if (detailed) DrawStiffnessInfo();
        }

        /// <summary>カールの ON/OFF と線の直径。細かい値は「5 メッシュ」に置く</summary>
        private void DrawCoil()
        {
            Field("settings.coil", "カール", Change.Shape);
            CableGuiProbe.Mark("coil");
            if (!working.settings.coil) return;
            EditorGUI.BeginChangeCheck();
            SerializedProperty wire = serializedWorking.FindProperty("settings.coilWireDiameter");
            float mm = EditorGUILayout.DelayedFloatField(new GUIContent("線の直径 (mm)", wire.tooltip), wire.floatValue * 1000f);
            CableGuiProbe.Mark("coilWire");
            if (EditorGUI.EndChangeCheck())
            {
                wire.floatValue = mm / 1000f;
                Mark(Change.Shape);
            }
            EditorGUI.BeginChangeCheck();
            SerializedProperty pitch = serializedWorking.FindProperty("settings.coilPitch");
            float pitchMm = EditorGUILayout.DelayedFloatField(new GUIContent("巻きの間隔 (mm)", pitch.tooltip), pitch.floatValue * 1000f);
            CableGuiProbe.Mark("coilPitch");
            if (EditorGUI.EndChangeCheck())
            {
                pitch.floatValue = pitchMm / 1000f;
                Mark(Change.Mesh);
            }
            EditorGUILayout.LabelField(" ", "「直径」がカールの外側の太さになります。間隔を広げると、伸びたカールになります。", EditorStyles.wordWrappedMiniLabel);
        }

        /// <summary>
        /// 3 本並びの ON/OFF。詳細だけに出す（かんたんでは、プリセットで決まる。プリセットの欄の下に書く）。
        /// 分かれる長さと差し込み口の間隔は「5 メッシュ」に置く
        /// </summary>
        private void DrawTripleCord()
        {
            if (detailed)
            {
                Field("settings.tripleCord", "3 本並び", Change.Mesh);
                CableGuiProbe.Mark("tripleCord");
            }
            if (!working.settings.tripleCord) return;
            if (!working.settings.TripleCordActive)
            {
                EditorGUILayout.HelpBox("3 本並びは、カールと、L字・登録した端子とは一緒に使えません", MessageType.Info);
            }
        }

        /// <summary>色の見本を並べて、押して選ぶ（ドロップダウンより一目で分かる）</summary>
        private void DrawColor()
        {
            SerializedProperty property = serializedWorking.FindProperty("settings.color");
            if (property == null) return;
            var values = (CableColor[])System.Enum.GetValues(typeof(CableColor));
            Rect row = EditorGUILayout.GetControlRect(false, 22f);
            Rect field = EditorGUI.PrefixLabel(row, new GUIContent("色", property.tooltip));
            const float SWATCH = 24f;
            const float GAP = 3f;
            for (int i = 0; i < values.Length; i++)
            {
                var rect = new Rect(field.x + i * (SWATCH + GAP), field.y + 1f, SWATCH, SWATCH - 4f);
                bool selected = property.intValue == (int)values[i];
                string name = property.enumDisplayNames[i];
                // 選んでいる色は、明るい枠で囲む
                EditorGUI.DrawRect(rect, selected ? new Color(0.25f, 0.6f, 1f) : new Color(0f, 0f, 0f, 0.5f));
                var inner = new Rect(rect.x + (selected ? 3f : 1f), rect.y + (selected ? 3f : 1f),
                    rect.width - (selected ? 6f : 2f), rect.height - (selected ? 6f : 2f));
                EditorGUI.DrawRect(inner, CableConnectorTextures.CableAlbedo(values[i]));
                EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);
                if (GUI.Button(rect, new GUIContent(string.Empty, name), GUIStyle.none) && !selected)
                {
                    property.intValue = (int)values[i];
                    // 「マテリアル」の欄も、選んだ色のツールのマテリアルにする（独自のマテリアルはそのまま）
                    SerializedProperty material = serializedWorking.FindProperty("material");
                    var current = material != null ? material.objectReferenceValue as Material : null;
                    if (material != null && !CableMaterialLibrary.IsCustomMaterial(current))
                    {
                        material.objectReferenceValue = CableMaterialLibrary.ResolveCable(current, values[i]);
                    }
                    Mark(Change.Mesh);
                }
            }
            // 選んでいる色の名前（見本の右）
            float labelX = field.x + values.Length * (SWATCH + GAP) + 4f;
            int index = System.Array.IndexOf(values, (CableColor)property.intValue);
            if (index >= 0 && labelX < field.xMax)
            {
                GUI.Label(new Rect(labelX, field.y, field.xMax - labelX, field.height), property.enumDisplayNames[index], EditorStyles.miniLabel);
            }
            CableGuiProbe.Mark("color");
        }

        /// <summary>太さと硬さから決まる量を表示する（設定したループや蛇行が下限で大きくなっていれば、それも）</summary>
        private void DrawStiffnessInfo()
        {
            CableSettings s = working.settings;
            string text = $"宙に突き出して保てる長さの目安: 約 {s.SelfSupportLength * 100f:0} cm　／　いちばんきつい曲げ半径: {s.MinBendRadius * 100f:0.0} cm";
            if (s.EffectiveLoopRadius > s.loopRadius + 1e-4f)
            {
                text += $"\nこの太さと硬さでは小さく巻けないので、ループの半径は {s.EffectiveLoopRadius:0.00} m になります（設定は {s.loopRadius:0.00} m）。";
            }
            if (s.EffectiveMeanderWavelength > s.meanderWavelength + 1e-4f)
            {
                text += $"\n同じ理由で、蛇行の細かさは {s.EffectiveMeanderWavelength:0.00} m になります（設定は {s.meanderWavelength:0.00} m）。";
            }
            EditorGUILayout.HelpBox(text, MessageType.None);
        }

        // ---------- 2 両端と経路 ----------

        private void DrawEnds()
        {
            Header("2　両端と経路");
            DrawEndpoint(true);
            DrawEndpoint(false);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(working.controlPoints.Count < 2 || runner.IsRunning))
                {
                    if (GUILayout.Button(new GUIContent("始点と終点を入れ替える", "両端を入れ替える。端子は始点・終点の設定のままなので、端子の付く端が反対になる。中間点・巻きつけ・沿わせた経路・つなぐ先は残す"), EditorStyles.miniButton))
                    {
                        SwapEnds();
                        GUIUtility.ExitGUI();
                    }
                }
                CableGuiProbe.Mark("swapEnds");
            }

            CableSettings s = working.settings;
            if (CableConnectorBuilder.UsesColorRing(s.startConnector) || CableConnectorBuilder.UsesColorRing(s.endConnector))
            {
                // 3 本並びの端子は、3 本それぞれ黄・白・赤に決まっている。選べる欄を出すと、選んでも変わらない
                if (s.TripleCordActive) EditorGUILayout.LabelField("端子の色", "黄・白・赤（3 本並び）");
                else Field("settings.connectorColor", "左右を分ける帯の色", Change.Mesh);
            }
            if (detailed && s.HasConnector)
            {
                Field("settings.connectorScale", "端子の倍率", Change.Shape);
                Field("connectorMaterial", "端子のマテリアル", Change.Mesh);
            }

            DrawWaypoints();
        }

        /// <summary>始点または終点の枠。位置・端子・向き・回転をここにまとめる</summary>
        private void DrawEndpoint(bool isStart)
        {
            var cps = working.controlPoints;
            bool exists = isStart ? cps.Count >= 1 : cps.Count >= 2;
            int index = isStart ? 0 : cps.Count - 1;
            CableControlPoint cp = exists ? cps[index] : null;
            Transform terminal = isStart ? startTerminal : endTerminal;
            bool linked = terminal != null;
            CableSettings s = working.settings;
            CableConnectorType connector = s.ResolvedConnector(isStart);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    Color old = GUI.contentColor;
                    GUI.contentColor = isStart ? START_COLOR : END_COLOR;
                    GUILayout.Label("●", GUILayout.Width(14f));
                    GUI.contentColor = old;
                    bool selected = exists && handles.selectedPoint == index;
                    using (new EditorGUI.DisabledScope(!exists))
                    {
                        if (GUILayout.Toggle(selected, new GUIContent(isStart ? "始点" : "終点", "Scene ビューでこの点を選ぶ"), EditorStyles.miniButton, GUILayout.Width(52f)) && !selected)
                        {
                            handles.selectedPoint = index;
                            if (handles.mode == CableSceneHandles.Mode.Grab) handles.SetMode(CableSceneHandles.Mode.None);
                            SceneView.RepaintAll();
                        }
                    }
                    GUILayout.FlexibleSpace();
                    // つなぐ先に従う端は、クリックでは置かない
                    if (!linked)
                    {
                        // 新しく作り始めたときは、押さなくてもクリック待ちになっている。待っているあいだは、そのことを書く
                        CableSceneHandles.Mode placeMode = isStart ? CableSceneHandles.Mode.PlaceStart : CableSceneHandles.Mode.PlaceEnd;
                        GUIContent place = handles.mode == placeMode
                            ? new GUIContent("クリック待ち（Esc でやめる）", "Scene ビューで、置きたい所をクリックする。このボタンをもう一度押すか Esc で、置くのをやめる")
                            : exists
                                ? new GUIContent("置き直す", "Scene ビューでクリックして、この端を置き直す")
                                : new GUIContent("Scene でクリックして置く", "押してから、Scene ビューで置きたい所をクリックする");
                        ModeToggle(place, placeMode, true, GUILayout.Width(170f));
                    }
                }

                // つなぐ先
                // ケーブルの先に付くプラグの形（端子）とは別のもの。機材の側に置く目印で、使わなくてもケーブルは作れる
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    var picked = (Transform)EditorGUILayout.ObjectField(
                        new GUIContent("つなぐ先", "機材の側に置く目印（空のオブジェクト）。入れると、この端が目印と一緒に動く。機材を動かしても、最初の画面で合わせ直せる。使わなくてもよい。+Z がケーブルの出る向き、+Y が端子の上"),
                        terminal, typeof(Transform), true);
                    if (EditorGUI.EndChangeCheck()) SetTerminal(isStart, picked);
                    using (new EditorGUI.DisabledScope(terminal == null))
                    {
                        if (GUILayout.Button(new GUIContent("外す", "この端をつなぐ先から切り離す（形は今のまま残る）"), GUILayout.Width(40f)))
                        {
                            SetTerminal(isStart, null);
                            GUIUtility.ExitGUI();
                        }
                    }
                }
                // かんたんでは、同じことを「つなぐ先」の欄のツールチップに書いてある
                if (detailed && linked && !(isStart ? holdStart : holdEnd))
                {
                    EditorGUILayout.LabelField(" ", "つなぐ先と一緒に動きます。機材を動かしても、あとで合わせ直せます", EditorStyles.wordWrappedMiniLabel);
                }
                string recordedPath = isStart ? working.fromPath : working.toPath;
                if (!linked && !string.IsNullOrEmpty(recordedPath))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.HelpBox("つなぐ先が見つかりません: " + recordedPath, MessageType.Warning);
                        if (GUILayout.Button(new GUIContent("消す", "この端のつなぐ先の記録を消す"), GUILayout.Width(40f), GUILayout.Height(38f)))
                        {
                            Edit("Clear Cable Terminal", () =>
                            {
                                if (isStart) working.fromPath = null;
                                else working.toPath = null;
                            });
                        }
                    }
                }

                // 読み込んだケーブルの端が、つなぐ先とずれている。どちらへ合わせるかを選ぶまで、この端は保留する
                if (linked && exists && (isStart ? holdStart : holdEnd))
                {
                    CableAutoRouter.EndOffset offset = CableAutoRouter.MeasureEnd(working, isStart, terminal);
                    string amount = offset.distance >= 0.01f ? $"{offset.distance * 100f:0} cm" : $"{offset.distance * 1000f:0.#} mm";
                    if (offset.angle > CableAutoRouter.END_ANGLE_TOLERANCE) amount += $"、向き {offset.angle:0} 度";
                    EditorGUILayout.HelpBox($"つなぐ先と {amount} 離れています。", MessageType.Warning);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(new GUIContent("つなぐ先を寄せる", "ケーブルは今のまま。つなぐ先を、ケーブルの端へ動かす")))
                        {
                            ResolveHeldEnd(isStart, true);
                            GUIUtility.ExitGUI();
                        }
                        bool small = offset.distance <= CableAutoRouter.NUDGE_DISTANCE && offset.angle <= CableAutoRouter.NUDGE_ANGLE;
                        if (GUILayout.Button(new GUIContent("ケーブルを寄せる", small
                                ? "つなぐ先は今のまま。ケーブルの形を残して、端だけ寄せる"
                                : "つなぐ先は今のまま。ケーブルの形を作り直す（つまんで直した形は残らない）")))
                        {
                            ResolveHeldEnd(isStart, false);
                            GUIUtility.ExitGUI();
                        }
                    }
                }

                // 位置。かんたんでは Scene ビューの点を選んで動かす
                if (exists && detailed)
                {
                    if (linked && !(isStart ? holdStart : holdEnd))
                    {
                        // つなぐ先に従う端は、ここで位置を変えると、つなぐ先そのものが動く（ケーブルは付いてくる）
                        EditorGUI.BeginChangeCheck();
                        Vector3 position = EditorGUILayout.Vector3Field(new GUIContent("位置", "つなぐ先の位置（ワールド座標）。変えると、つなぐ先が動き、ケーブルが付いてくる"), terminal.position);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(terminal, "Move Cable Terminal");
                            terminal.position = position;
                            if (SyncTerminals()) RefreshShape();
                        }
                    }
                    else using (new EditorGUI.DisabledScope(linked))
                    {
                        EditorGUI.BeginChangeCheck();
                        Vector3 position = EditorGUILayout.Vector3Field("位置", cp.position);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Edit("Edit Cable Point", () =>
                            {
                                cp.position = position;
                                cp.surfaceNormal = Vector3.zero;
                            });
                            OnControlPointsChanged();
                        }
                    }
                }

                // 端子
                Field(isStart ? "settings.startConnector" : "settings.endConnector", "端子", Change.Shape);
                // 「登録した端子」を選んだ端には、定義を入れる欄を出す
                if ((isStart ? s.startConnector : s.endConnector) == CableConnectorType.Custom)
                {
                    Field(isStart ? "settings.startCustomConnector" : "settings.endCustomConnector", "端子の定義", Change.Shape);
                    CableConnectorDefinition definition = s.CustomConnector(isStart);
                    if (definition == null)
                    {
                        EditorGUILayout.HelpBox("端子の定義を入れてください。Project で右クリック > Create > TokageWorks > Cable Connector で作れます。入れるまでは端子なしになります。", MessageType.Info);
                    }
                    else if (!definition.IsUsable)
                    {
                        EditorGUILayout.HelpBox("この定義にはメッシュが入っていません。入れるまでは端子なしになります。", MessageType.Warning);
                    }
                }

                // 向きと回転。つなぐ先に従う端は、つなぐ先が決めるので出さない（Scene ビューのハンドルで回す）。
                // かんたんでは、置いた面から自動で決まる向きのまま使う
                if (exists && !linked && detailed)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUI.BeginChangeCheck();
                        bool useDirection = EditorGUILayout.Toggle(
                            new GUIContent("向きを指定", "ケーブルがこの端から出ていく向きを決める。根元がまっすぐになり、端子が機材にまっすぐ挿さる。Scene ビューで点を選ぶと矢印が出る"),
                            cp.useDirection);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Edit("Edit Cable Point", () =>
                            {
                                cp.useDirection = useDirection;
                                // 置いた面が分かっていれば、ON で面に垂直に、OFF で面に寝かせる
                                if (!linked && cp.HasSurfaceNormal)
                                {
                                    if (useDirection) cp.StandOnSurface(s.Radius, connector != CableConnectorType.None);
                                    else cp.LayOnSurface(s.Radius);
                                }
                            });
                            OnControlPointsChanged();
                        }
                        using (new EditorGUI.DisabledScope(linked || !cp.HasSurfaceNormal))
                        {
                            if (GUILayout.Button(new GUIContent("面に垂直", "クリックして置いた面から、まっすぐ出る向きにする。端子の付いた端は、端子が面に挿さる位置に置く"), EditorStyles.miniButton, GUILayout.Width(70f)))
                            {
                                Edit("Edit Cable Point", () => cp.StandOnSurface(s.Radius, connector != CableConnectorType.None));
                                OnControlPointsChanged();
                            }
                        }
                    }
                    if (cp.useDirection)
                    {
                        using (new EditorGUI.DisabledScope(linked))
                        {
                            EditorGUI.BeginChangeCheck();
                            Vector3 direction = EditorGUILayout.Vector3Field(new GUIContent("向き", "ケーブルが出ていく向き（ワールド座標）"), RoundForDisplay(cp.direction));
                            if (EditorGUI.EndChangeCheck() && direction.sqrMagnitude > 1e-8f)
                            {
                                Edit("Rotate Cable End", () => cp.direction = direction);
                                OnControlPointsChanged();
                            }
                        }
                    }
                }

                // 回転。つなぐ先に従う端は、つなぐ先の上の向きで決まる。L字だけは丸いプラグなので、つないでも選べる
                bool lShaped = CableConnectorBuilder.IsLShaped(s.ResolvedConnector(isStart));
                if (connector != CableConnectorType.None && (!linked || lShaped))
                {
                    if (lShaped)
                    {
                        // L字は、回すとケーブルの出る向きが変わるので、形から作り直す
                        Field(isStart ? "settings.startConnectorRoll" : "settings.endConnectorRoll", "ケーブルの出る向き (度)", Change.Shape);
                        bool directionUsed = CableShapeInitializer.DirectionUsed(working.settings, working.controlPoints, isStart);
                        bool buttons = directionUsed && DrawLExitButtons(cp, isStart);
                        EditorGUILayout.LabelField(" ", !directionUsed
                            ? "床に寝かせた端では、プラグの頭の向きを回します。"
                            : buttons
                                ? "差し込み口を正面から見た向きです。Scene ビューの黄色い矢印の向きにケーブルが出ます。"
                                : "Scene ビューの黄色い矢印の向きにケーブルが出ます。", EditorStyles.wordWrappedMiniLabel);
                    }
                    else if (detailed)
                    {
                        Field(isStart ? "settings.startConnectorRoll" : "settings.endConnectorRoll", "端子の回転 (度)", Change.Mesh);
                    }
                }
            }
        }

        /// <summary>
        /// L字のプラグのケーブルが出る向きを、差し込み口を正面から見た上下左右で選ぶ（角度の数字だけでは、どちらを向くか分からないため）。
        /// 差し込み口が上か下を向いていて上下左右が決まらないときは出さず、false を返す
        /// </summary>
        private bool DrawLExitButtons(CableControlPoint cp, bool isStart)
        {
            if (cp.direction.sqrMagnitude < 1e-8f) return false;
            // 端子の軸は「端点へ入っていく向き」。差し込み口を正面から見る人は、この向きを見ている
            Vector3 axis = -cp.direction.normalized;
            if (Mathf.Abs(axis.y) > 0.9f) return false;
            Vector3 right = Vector3.Cross(Vector3.up, axis).normalized;
            CableSettings s = working.settings;
            Vector3 exit = CableConnectorBuilder.LExitDirection(axis, isStart ? s.startConnectorRoll : s.endConnectorRoll);
            string[] labels = { "上", "下", "左", "右" };
            Vector3[] targets = { Vector3.up, Vector3.down, -right, right };
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(" ");
                for (int i = 0; i < labels.Length; i++)
                {
                    bool on = Vector3.Dot(exit, targets[i]) > 0.95f;
                    bool pressed = GUILayout.Toggle(on, labels[i], EditorStyles.miniButton);
                    CableGuiProbe.Mark("lExit" + i);
                    if (!pressed || on) continue;
                    float roll = CableConnectorBuilder.ComputeRoll(axis, targets[i]);
                    Edit("Turn Cable Plug", () =>
                    {
                        if (isStart) working.settings.startConnectorRoll = roll;
                        else working.settings.endConnectorRoll = roll;
                    });
                    // 欄を通さない変更なので、Mark では作り直されない。ここで形を作り直す
                    RefreshShape();
                }
            }
            return true;
        }

        /// <summary>計算の端数（1e-7 など）が欄に出ないよう、表示用に丸める</summary>
        private static Vector3 RoundForDisplay(Vector3 v)
        {
            return new Vector3(Mathf.Round(v.x * 10000f) / 10000f, Mathf.Round(v.y * 10000f) / 10000f, Mathf.Round(v.z * 10000f) / 10000f);
        }

        /// <summary>床や壁に這わせる：ボタンと、留め具・間隔（置いているあいだと、留める点があるときだけ出す）</summary>
        private void DrawFastenTools()
        {
            var cps = working.controlPoints;
            bool placing = handles.mode == CableSceneHandles.Mode.AddFastened;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("床や壁に這わせる", "床や壁に、テープやクリップでケーブルを留めていく。留めた所は動かず、留めた間はほぼ張る。留めていない所は、たるみのぶんだけ緩む"));
                ModeToggle(new GUIContent(placing ? "追加を終える" : "留める点を足す",
                        "押してから、Scene ビューで、這わせる所の始まり・角・終わりを順にクリックする。離れた 2 点の間は、「留める間隔」ごとに自動で留める"),
                    CableSceneHandles.Mode.AddFastened, cps.Count >= 2);
                CableGuiProbe.Mark("addfasten");
            }
            if (!placing && !CableFasten.Any(cps)) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("留め具", "これから足す留める点の留め具。置いたあとは、行の「留め具」で変える"));
                EditorGUI.BeginChangeCheck();
                int type = EditorGUILayout.Popup(fastenType == CableFastenerType.Clip ? 1 : 0, FASTEN_PLACE_LABELS, GUILayout.Width(80f));
                float oldLabel = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 62f;
                float cm = EditorGUILayout.DelayedFloatField(new GUIContent("間隔 (cm)", "離れた 2 点をクリックしたとき、間をこの間隔で自動的に留める。0 にすると、クリックした所だけを留める"),
                    fastenInterval * 100f);
                EditorGUIUtility.labelWidth = oldLabel;
                CableGuiProbe.Mark("fasteninterval");
                if (EditorGUI.EndChangeCheck())
                {
                    fastenType = type == 1 ? CableFastenerType.Clip : CableFastenerType.Tape;
                    fastenInterval = Mathf.Clamp(cm / 100f, 0f, 5f);
                    if (fastenInterval < 0.05f) fastenInterval = 0f;
                    EditorPrefs.SetInt(PREF_FASTEN_TYPE, (int)fastenType);
                    EditorPrefs.SetFloat(PREF_FASTEN_INTERVAL, fastenInterval);
                    handles.fastenType = fastenType;
                    handles.fastenInterval = fastenInterval;
                }
            }
            if (!CableFasten.Any(cps)) return;
            bool tape = false;
            foreach (CableControlPoint cp in cps) tape |= CableFasten.IsValid(cp) && cp.fastener == CableFastenerType.Tape;
            if (tape) Field("settings.fastenTapeColor", "テープの色", Change.Mesh);
            if (detailed)
            {
                if (tape)
                {
                    SerializedProperty width = serializedWorking.FindProperty("settings.fastenTapeWidth");
                    EditorGUI.BeginChangeCheck();
                    float widthCm = EditorGUILayout.DelayedFloatField(new GUIContent("テープの幅 (cm)", width.tooltip), width.floatValue * 100f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        width.floatValue = Mathf.Clamp(widthCm / 100f, 0.01f, 0.3f);
                        Mark(Change.Shape);
                    }
                }
                SerializedProperty slack = serializedWorking.FindProperty("settings.fastenSlack");
                EditorGUI.BeginChangeCheck();
                float percent = EditorGUILayout.Slider(new GUIContent("留めた間の余り (%)", "留めた点と点の間の長さに、この割合の長さを足す。0 でぴんと張り、大きいほど留めた間が緩む（壁では垂れる）"),
                    slack.floatValue * 100f, 0f, 5f);
                if (EditorGUI.EndChangeCheck())
                {
                    slack.floatValue = percent / 100f;
                    Mark(Change.Shape);
                }
            }
        }

        private static readonly string[] FASTEN_PLACE_LABELS = { "テープ", "クリップ" };
        private static readonly string[] FASTEN_ROW_LABELS = { "なし", "テープ", "クリップ" };

        /// <summary>中間点の行の「留め具」。なし以外にすると、近くの面を探して留める点にする</summary>
        private void DrawFastenerPopup(CableControlPoint cp, int index)
        {
            EditorGUI.BeginChangeCheck();
            int next = EditorGUILayout.Popup((int)cp.fastener, FASTEN_ROW_LABELS, GUILayout.Width(64f));
            CableGuiProbe.Mark("fastener:" + index);
            if (!EditorGUI.EndChangeCheck()) return;
            Edit("Edit Cable Fastener", () => SetFastener(cp, index, (CableFastenerType)next));
            OnControlPointsChanged();
        }

        private void SetFastener(CableControlPoint cp, int index, CableFastenerType type)
        {
            bool was = cp.fastener != CableFastenerType.None;
            cp.fastener = type;
            if (type == CableFastenerType.None || was) return;
            // 留める点にする：近くの面を探して、その面に留める。見つからなければ、上向きの面とみなす
            cp.pinned = true;
            var cps = working.controlPoints;
            Vector3 tangent = cps[index + 1].position - cps[index - 1].position;
            Vector3 normal = Vector3.zero;
            if (working.settings.environmentCollision && tangent.sqrMagnitude > 1e-8f)
            {
                normal = CableFollow.FindRestNormal(cp.position, tangent.normalized, working.settings.Radius, working.settings.collisionMask);
            }
            if (normal.sqrMagnitude < 1e-8f)
            {
                normal = Vector3.up;
                if (working.settings.environmentCollision && !working.settings.useFloorPlane)
                {
                    ShowMessage("近くに面が見つからなかったので、上向きの面に留めたものとして扱います。壁に留めるなら、点を消して「留める点を足す」で置き直してください。", MessageType.Info);
                }
            }
            cp.surfaceNormal = normal;
            cp.surfacePoint = cp.position - normal * working.settings.Radius;
            cp.fastenDirection = Vector3.zero;
        }

        private void DrawWaypoints()
        {
            var cps = working.controlPoints;
            DrawFastenTools();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("中間点", "経路を寄せたい所に置く。「固定」を ON にすると、ケーブルが必ずそこを通る"));
                // 追加しているあいだは、押すと終わることが分かる文字にする（Esc を押せない人もいる）
                ModeToggle(handles.mode == CableSceneHandles.Mode.AddPoint ? "追加を終える" : "Scene でクリックして追加",
                    CableSceneHandles.Mode.AddPoint, cps.Count >= 2);
                CableGuiProbe.Mark("addpoint");
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("棒に巻きつける", "スタンドの支柱のような棒に、ケーブルを巻きつける。棒の、巻き始めと巻き終わりの 2 か所をクリックする"));
                ModeToggle(new GUIContent("棒を 2 か所クリックして追加", "押してから、Scene ビューで棒（スタンドの支柱など）の、巻き始めと巻き終わりをクリックする。順番はどちらが先でもよい。壁のような広い面は受け付けない"),
                    CableSceneHandles.Mode.PickWrap, cps.Count >= 2);
                CableGuiProbe.Mark("addwrap");
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("ほかのケーブルに沿わせる", "保存したケーブルの横に並べて引く（何本かをまとめて配線するとき）。両端を置いてから使う。沿わせるのは置くときだけで、あとで元のケーブルを直しても、ついて来ない"));
                ModeToggle(new GUIContent(handles.mode == CableSceneHandles.Mode.PickFollow ? "やめる" : "Scene でケーブルをクリック",
                        "押してから、Scene ビューで、沿わせたい保存済みのケーブルをクリックする。両端の近くは沿わずに、それぞれの端点へ向かう"),
                    CableSceneHandles.Mode.PickFollow, cps.Count >= 2);
                CableGuiProbe.Mark("addfollow");
            }
            int remove = -1;
            int removeCount = 1;
            for (int i = 1; i < cps.Count - 1; i++)
            {
                CableControlPoint cp = cps[i];
                bool fastened = CableFasten.IsValid(cp);
                if (fastened && !detailed)
                {
                    // かんたんでは、続けて留めた点を 1 行にまとめる（自動で留めると数が多い）。1 つずつ直すのは、Scene ビューか詳細で
                    int end = i;
                    while (end + 1 < cps.Count - 1 && CableFasten.IsValid(cps[end + 1])) end++;
                    int count = end - i + 1;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        bool inRun = handles.selectedPoint >= i && handles.selectedPoint <= end;
                        if (GUILayout.Toggle(inRun, count > 1 ? $"留め {i}〜{end}" : "留め " + i, EditorStyles.miniButton, GUILayout.Width(count > 1 ? 86f : 52f)) && !inRun)
                        {
                            handles.selectedPoint = end;
                            SceneView.RepaintAll();
                        }
                        GUILayout.Label($"{count} か所", EditorStyles.miniLabel);
                        GUILayout.FlexibleSpace();
                        bool same = true;
                        for (int k = i; k <= end; k++) same &= cps[k].fastener == cp.fastener;
                        EditorGUI.BeginChangeCheck();
                        EditorGUI.showMixedValue = !same;
                        int type = EditorGUILayout.Popup(cp.fastener == CableFastenerType.Clip ? 1 : 0, FASTEN_PLACE_LABELS, GUILayout.Width(64f));
                        EditorGUI.showMixedValue = false;
                        CableGuiProbe.Mark("fastenrun:" + i);
                        if (EditorGUI.EndChangeCheck())
                        {
                            int from = i;
                            Edit("Edit Cable Fastener", () =>
                            {
                                for (int k = from; k <= end; k++) cps[k].fastener = type == 1 ? CableFastenerType.Clip : CableFastenerType.Tape;
                            });
                            OnControlPointsChanged();
                        }
                        if (GUILayout.Button(new GUIContent("×", count > 1 ? $"この {count} か所の留める点を消す" : "この留める点を消す"), GUILayout.Width(22f)))
                        {
                            remove = i;
                            removeCount = count;
                        }
                    }
                    i = end;
                    continue;
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool selected = handles.selectedPoint == i;
                    bool follow = CableFollow.IsValid(cp);
                    if (GUILayout.Toggle(selected, (follow ? "沿う " : cp.wrap ? "巻き " : fastened ? "留め " : "中間 ") + i, EditorStyles.miniButton, GUILayout.Width(52f)) && !selected)
                    {
                        handles.selectedPoint = i;
                        SceneView.RepaintAll();
                    }
                    if (follow)
                    {
                        // 沿わせた区間は、元のケーブルの名前と長さだけ。動かせないので、直すときは消して沿わせ直す
                        GUILayout.Label($"「{cp.followName}」に沿う {CableMath.PolylineLength(cp.followPath, cp.followPath.Length):0.00} m", EditorStyles.miniLabel);
                        GUILayout.FlexibleSpace();
                    }
                    else if (cp.wrap && !detailed)
                    {
                        // かんたんでは、巻きつけは巻き数だけ。位置は Scene ビューのハンドルで動かす
                        DrawWrapTurns(cp, i);
                    }
                    else
                    {
                        EditorGUI.BeginChangeCheck();
                        // 位置は詳細だけ。かんたんでは Scene ビューの点を選んで動かす
                        Vector3 position = cp.position;
                        if (detailed)
                        {
                            if (cp.wrap) GUILayout.Label(new GUIContent("巻き始めの位置", "棒の軸の上の、巻き始めの位置"), GUILayout.Width(86f));
                            position = EditorGUILayout.Vector3Field(GUIContent.none, cp.position);
                        }
                        else GUILayout.FlexibleSpace();
                        bool pinned = cp.pinned;
                        // 巻きつけと留める点は必ず通るので、固定の切り替えは出さない
                        if (!cp.wrap && !fastened) pinned = GUILayout.Toggle(cp.pinned, new GUIContent("固定", "ON: 必ずここを通る / OFF: 経路を寄せるだけ"), GUILayout.Width(44f));
                        CableGuiProbe.Mark("pin:" + i);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Edit("Edit Cable Point", () =>
                            {
                                cp.position = position;
                                cp.pinned = pinned;
                                // 留める点は、面からの位置を取り直す（面の向きはそのまま）
                                if (fastened) cp.surfacePoint = position - CableFasten.Normal(cp) * working.settings.Radius;
                            });
                            OnControlPointsChanged();
                        }
                        // 留め具は詳細だけ（かんたんでは「留める点を足す」で置く）
                        if (detailed && !cp.wrap) DrawFastenerPopup(cp, i);
                        if (detailed && fastened && cp.fastenDirection.sqrMagnitude > 1e-8f &&
                            GUILayout.Button(new GUIContent("向きを自動に", "Scene ビューで回した向きをやめて、前後の点から決める向きに戻す"), EditorStyles.miniButton, GUILayout.Width(76f)))
                        {
                            Edit("Reset Cable Fastener Direction", () => cp.fastenDirection = Vector3.zero);
                            OnControlPointsChanged();
                        }
                    }
                    if (GUILayout.Button(new GUIContent("×", follow ? "沿わせるのをやめる" : cp.wrap ? "この巻きつけを消す" : "この中間点を消す"), GUILayout.Width(22f))) remove = i;
                }
                if (cp.wrap && detailed) DrawWrap(cp, i);
            }
            if (remove >= 0)
            {
                Edit("Remove Cable Point", () => cps.RemoveRange(remove, removeCount));
                handles.selectedPoint = -1;
                OnControlPointsChanged();
            }
        }

        /// <summary>かんたんの巻きつけの行：巻き数と逆回りだけ（行の中に置く）</summary>
        private void DrawWrapTurns(CableControlPoint cp, int index)
        {
            EditorGUI.BeginChangeCheck();
            float oldLabel = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 44f;
            float turns = EditorGUILayout.Slider(new GUIContent("巻き数", "棒のまわりを回る回数。巻く範囲は、Scene ビューで点を選んで動かす"), Mathf.Abs(cp.wrapTurns), 0.25f, 30f);
            EditorGUIUtility.labelWidth = oldLabel;
            CableGuiProbe.Mark("wrapturns:" + index);
            bool reverse = GUILayout.Toggle(cp.wrapTurns < 0f, new GUIContent("逆回り", "巻く向きを逆にする"), GUILayout.Width(58f));
            if (EditorGUI.EndChangeCheck())
            {
                Edit("Edit Cable Wrap", () => cp.wrapTurns = Mathf.Max(turns, 0.25f) * (reverse ? -1f : 1f));
                OnControlPointsChanged();
            }
        }

        /// <summary>巻きつけの中間点の設定（巻き終わりの位置、巻き数、棒の半径など）。詳細だけ</summary>
        private void DrawWrap(CableControlPoint cp, int index)
        {
            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUI.BeginChangeCheck();
                Vector3 end = EditorGUILayout.Vector3Field(new GUIContent("巻き終わりの位置", "棒の軸の上の、巻き終わりの位置"), cp.wrapEnd);
                float turns;
                bool reverse;
                using (new EditorGUILayout.HorizontalScope())
                {
                    turns = EditorGUILayout.Slider(new GUIContent("巻き数", "棒のまわりを回る回数"), Mathf.Abs(cp.wrapTurns), 0.25f, 30f);
                    CableGuiProbe.Mark("wrapturns:" + index);
                    reverse = GUILayout.Toggle(cp.wrapTurns < 0f, new GUIContent("逆回り", "巻く向きを逆にする"), GUILayout.Width(58f));
                }
                float jitter = EditorGUILayout.Slider(new GUIContent("巻きの不ぞろい","0: 等間隔のきれいな螺旋 / 大きいほど、巻きの間隔が不ぞろいになり、ところどころ棒から少し浮く"), cp.wrapJitter, 0f, 1f);
                float radiusMm = EditorGUILayout.FloatField(new GUIContent("棒の半径 (mm)", "クリックした所から測った値。巻きが棒にめり込む・浮くときに直す"), cp.wrapRadius * 1000f);
                bool valid = (cp.wrapEnd - cp.position).sqrMagnitude > 1e-6f;
                float angle = valid ? CableWrap.GetStartAngle(cp) : 0f;
                float nextAngle = EditorGUILayout.Slider(new GUIContent("巻き始めの角度 (度)", "棒のまわりの、どの角度から巻き始めるか"), angle, -180f, 180f);
                if (EditorGUI.EndChangeCheck())
                {
                    Edit("Edit Cable Wrap", () =>
                    {
                        cp.wrapEnd = end;
                        cp.wrapTurns = Mathf.Max(turns, 0.25f) * (reverse ? -1f : 1f);
                        cp.wrapJitter = jitter;
                        cp.wrapRadius = Mathf.Clamp(radiusMm, 0f, 2000f) / 1000f;
                        if (valid && !Mathf.Approximately(nextAngle, angle)) CableWrap.SetStartAngle(cp, nextAngle);
                    });
                    OnControlPointsChanged();
                }
            }
        }

        // ---------- 3 置き方 ----------

        // 置き方のボタンの下に出す、3 つの違いの説明
        private static string styleSummary;

        private void DrawStyle()
        {
            Header("3　置き方");
            using (new EditorGUILayout.HorizontalScope())
            {
                foreach (CablePresets.Preset style in CablePresets.STYLES)
                {
                    if (GUILayout.Button(new GUIContent(style.shortName, style.summary + "。蛇行・ループ・巻き癖・広がる範囲をまとめて変える")))
                    {
                        Edit("Apply Cable Preset", () => style.Apply(working.settings));
                        RefreshShape();
                    }
                    CableGuiProbe.Mark("style:" + style.shortName);
                }
                // 引き直しも同じ行に置く（行を減らして、下の「保存」を窓の中に収める）
                string error;
                bool valid = CableShapeInitializer.Validate(working.settings, working.controlPoints, out error);
                using (new EditorGUI.DisabledScope(!valid || runner.IsRunning))
                {
                    if (GUILayout.Button(new GUIContent("別の形にする", "乱数の種を変えて、同じ設定で別の形を作る"))) Randomize();
                    CableGuiProbe.Mark("randomize");
                }
            }
            if (styleSummary == null)
            {
                var parts = new System.Collections.Generic.List<string>();
                foreach (CablePresets.Preset style in CablePresets.STYLES) parts.Add(style.shortName + "：" + style.summary);
                styleSummary = string.Join("　", parts);
            }
            EditorGUILayout.LabelField(styleSummary, EditorStyles.wordWrappedMiniLabel);
            if (!detailed) return;
            Field("settings.seed", "乱数の種", Change.Shape);
            Field("settings.meanderStrength", "蛇行の強さ", Change.Shape);
            Field("settings.meanderWavelength", "蛇行の細かさ (m)", Change.Shape);
            Field("settings.loopAmount", "ループの量", Change.Shape);
            Field("settings.loopRadius", "ループの半径 (m)", Change.Shape);
            Field("settings.gatherLoops", "ループを 1 か所に巻く", Change.Shape);
            Field("settings.curlStrength", "巻き癖の強さ", Change.Shape);
            Field("settings.spreadWidth", "広がる範囲 (m)", Change.Shape);
        }

        // ---------- 4 物理・衝突 / 5 メッシュ（詳細だけ） ----------

        private void DrawPhysics()
        {
            EditorGUILayout.Space(6f);
            showPhysics = EditorGUILayout.Foldout(showPhysics, "4　物理・衝突", true, EditorStyles.foldoutHeader);
            if (!showPhysics) return;
            Field("settings.shapeMemory", "形を保つ強さ", Change.None);
            Field("settings.gravity", "重力 (m/s²)", Change.None);
            Field("settings.friction", "摩擦", Change.None);
            Field("settings.damping", "減衰", Change.None);
            // 衝突の設定は、初期形状の高さにも関わる
            Field("settings.selfCollision", "ケーブル同士の衝突", Change.Shape);
            Field("settings.environmentCollision", "シーンとの衝突", Change.Shape);
            if (working.settings.environmentCollision) Field("settings.collisionMask", "衝突レイヤー", Change.Shape);
            Field("settings.useFloorPlane", "仮の床を使う", Change.Shape);
            if (working.settings.useFloorPlane) Field("settings.floorHeight", "仮の床の高さ (m)", Change.Shape);
            Field("settings.substeps", "サブステップ数", Change.None);
            Field("settings.maxSteps", "最大ステップ数", Change.None);
        }

        private void DrawMesh()
        {
            EditorGUILayout.Space(6f);
            showMesh = EditorGUILayout.Foldout(showMesh, "5　メッシュ", true, EditorStyles.foldoutHeader);
            if (!showMesh) return;
            CableSettings s = working.settings;
            if (s.coil)
            {
                // カールのときは、らせんの点の数と線の分割数で形が決まる（間引きは使わない）
                Field("settings.coilStraightLength", "両端のまっすぐな長さ (m)", Change.Mesh);
                Field("settings.coilPointsPerTurn", "1 巻きの点の数", Change.Mesh);
                Field("settings.coilRadialSegments", "線の円周の分割数", Change.Mesh);
            }
            else
            {
                Field("settings.radialSegments", "円周の分割数", Change.Mesh);
                Field("settings.simplifyTolerance", "間引きの許容ずれ (m)", Change.Mesh);
                if (s.simplifyTolerance > 0f) Field("settings.maxBendAngle", "折れの上限 (度)", Change.Mesh);
                Field("settings.meshSampleSpacing", "サンプル間隔 (m)", Change.Mesh);
                float effective = s.EffectiveMeshSampleSpacing;
                if (Mathf.Abs(effective - s.meshSampleSpacing) > 1e-6f)
                {
                    EditorGUILayout.LabelField(" ", $"実際に使う間隔は {effective * 1000f:0.0} mm です（折れの上限を使うため）。", EditorStyles.wordWrappedMiniLabel);
                }
            }
            if (s.tripleCord)
            {
                Field("settings.tripleSplitLength", "分かれる長さ (m)", Change.Mesh);
                Field("settings.tripleJackPitch", "差し込み口の間隔 (m)", Change.Mesh);
            }
            // キャップは、端子のない端にだけ付く
            if (s.ResolvedConnector(true) == CableConnectorType.None || s.ResolvedConnector(false) == CableConnectorType.None)
            {
                Field("settings.capRings", "端の丸みの段数", Change.Mesh);
                if (s.capRings > 0) Field("settings.capHeight", "端の丸みの高さ", Change.Mesh);
            }
            Field("settings.generateLightmapUv", "ライトマップ UV を作る", Change.None);
        }

        // ---------- 仕上げ ----------

        private void DrawFinish()
        {
            Header(detailed ? "6　仕上げ" : "4　仕上げ");
            string error;
            bool valid = CableShapeInitializer.Validate(working.settings, working.controlPoints, out error);

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!valid))
                {
                    if (runner.IsRunning)
                    {
                        if (GUILayout.Button(new GUIContent("止める", "重力でなじませるのを止める（形は残る）"), GUILayout.Height(28f))) runner.Stop();
                    }
                    else if (GUILayout.Button(new GUIContent("重力でなじませる", "今の形から、重力と衝突を計算して、床や机に沿わせる。両端を置いたら、まずこれを押す"), GUILayout.Height(28f)))
                    {
                        StartSimulation();
                    }
                    CableGuiProbe.Mark("simulate");
                }
                ModeToggle(new GUIContent("点をつまんで直す", "押してから、Scene ビューでケーブルの気になる所をクリックしてつまみ、矢印で動かす。形の一部だけを直したいときに使う"), CableSceneHandles.Mode.Grab, working.HasShape && !runner.IsRunning, GUILayout.Height(28f), GUILayout.Width(132f));
            }
            // 進み具合の行は、空でも場所を取っておく（なじませ始めたときに下の「保存」がずれて、押し間違えないように）
            // 形ができて、まだなじませていないときは、次に押すボタンを書く（押すまで突き抜けの有無も確かでない）
            string status = simulationStatus;
            if (string.IsNullOrEmpty(status) && working.HasShape && !shapeSettled && !runner.IsRunning)
            {
                bool followed = false;
                foreach (CableControlPoint cp in working.controlPoints) followed |= CableFollow.IsValid(cp);
                // 沿わせた区間がずれると思って、押さずに保存する人がいた
                status = followed
                    ? "次は「重力でなじませる」を押してください（沿わせた区間は動きません）"
                    : CableFasten.Any(working.controlPoints)
                        ? "次は「重力でなじませる」を押してください（留めた所は動きません。留めた間が、重さで少し緩みます）"
                        : "次は「重力でなじませる」を押してください";
            }
            EditorGUILayout.LabelField(string.IsNullOrEmpty(status) ? " " : status, EditorStyles.wordWrappedMiniLabel);
            if (handles.mode == CableSceneHandles.Mode.Grab) DrawGrabTools();

            if (detailed)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!valid || runner.IsRunning))
                    {
                        if (GUILayout.Button(new GUIContent("形を作り直す", "初期形状を作り直す（重力でなじませる前の形になる）"))) Generate(true);
                        using (new EditorGUI.DisabledScope(!working.HasShape))
                        {
                            if (GUILayout.Button(new GUIContent("初期形状に戻す", "重力でなじませる前・つまむ前の形に戻す"))) ResetShape();
                        }
                    }
                }
                autoGenerate = EditorGUILayout.ToggleLeft(
                    new GUIContent("設定や点を変えたら、自動で形を作り直す", "OFF にすると「形を作り直す」を押すまで形を作り直さない"), autoGenerate);
            }

            EditorGUILayout.Space(4f);
            bakeName = EditorGUILayout.TextField(new GUIContent("名前", "アセットとオブジェクトの名前。同じ名前があれば連番を付ける"), bakeName);
            // 新しく保存するとき、同じ名前があれば、付く名前を先に出す（今あるケーブルを上書きするのかと心配になるため）
            if (editingAsset == null) DrawBakeNameNote();
            if (detailed) DrawBakeFolder();

            using (new EditorGUI.DisabledScope(!working.HasShape || runner.IsRunning))
            {
                if (editingAsset != null && editingObject != null)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(new GUIContent("上書き保存", "再編集中のケーブルを今の形で更新する"), GUILayout.Height(30f))) BakeUpdate();
                        if (GUILayout.Button(new GUIContent("別名で保存", "元のケーブルは残して、新しいケーブルとして保存する"), GUILayout.Height(30f), GUILayout.Width(100f))) BakeNew();
                    }
                }
                else if (GUILayout.Button(new GUIContent("保存", "今の形をメッシュにして、シーンに置く"), GUILayout.Height(30f)))
                {
                    BakeNew();
                }
                CableGuiProbe.Mark("save");
            }

            DrawInfo();
        }

        private void DrawBakeNameNote()
        {
            string folder = string.IsNullOrEmpty(bakeFolder) ? CableAssetBaker.DEFAULT_FOLDER : bakeFolder.TrimEnd('/');
            string name = string.IsNullOrEmpty(bakeName) ? CableAssetBaker.DEFAULT_NAME : bakeName;
            if (!AssetDatabase.IsValidFolder(folder)) return;
            string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + ".asset");
            string finalName = System.IO.Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrEmpty(finalName) || finalName == name) return;
            // 名前の途中（「Cable 1」の空白）で折り返さないよう、名前の中の空白は折り返さない空白にする
            EditorGUILayout.LabelField(" ", $"同じ名前のケーブルがあるので、「{finalName.Replace(' ', '\u00A0')}」として保存します（今あるケーブルは変わりません）。", EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawBakeFolder()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                bakeFolder = EditorGUILayout.TextField(new GUIContent("保存先フォルダ"), bakeFolder);
                if (GUILayout.Button("…", GUILayout.Width(26f)))
                {
                    string picked = EditorUtility.OpenFolderPanel("保存先フォルダ", bakeFolder, "");
                    if (!string.IsNullOrEmpty(picked))
                    {
                        string dataPath = Application.dataPath.Replace('\\', '/');
                        picked = picked.Replace('\\', '/');
                        if (picked.StartsWith(dataPath)) bakeFolder = "Assets" + picked.Substring(dataPath.Length);
                        else ShowMessage("保存先はこのプロジェクトの Assets フォルダの中から選んでください。", MessageType.Warning);
                    }
                    GUIUtility.ExitGUI();
                }
            }
        }

        private void DrawGrabTools()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                handles.grabRadius = EditorGUILayout.Slider(new GUIContent("動かす範囲 (m)", "つまんだ点と一緒に動く、ケーブルに沿った長さ"), handles.grabRadius, 0.02f, 1f);
                int g = handles.grabbedParticle;
                bool valid = working.HasShape && g >= 0 && g < working.positions.Length;
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!valid || (working.anchorPinned != null && working.anchorPinned[Mathf.Clamp(g, 0, working.anchorPinned.Length - 1)])))
                    {
                        bool pinned = valid && working.userPinned != null && working.userPinned[g];
                        if (GUILayout.Button(pinned ? "つまんだ点の固定を解除" : "つまんだ点を固定"))
                        {
                            Undo.RecordObject(working, "Pin Cable Particle");
                            if (working.userPinned == null || working.userPinned.Length != working.positions.Length)
                            {
                                working.userPinned = new bool[working.positions.Length];
                            }
                            working.userPinned[g] = !pinned;
                            SceneView.RepaintAll();
                        }
                    }
                    if (GUILayout.Button("固定をすべて解除"))
                    {
                        Undo.RecordObject(working, "Unpin Cable Particles");
                        if (working.HasShape) working.userPinned = new bool[working.positions.Length];
                        SceneView.RepaintAll();
                    }
                }
            }
        }

        private void DrawInfo()
        {
            if (!working.HasShape) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                float actual = CableMath.PolylineLength(working.positions, working.positions.Length);
                EditorGUILayout.LabelField($"頂点 {stats.vertexCount:N0}　ポリゴン {stats.triangleCount:N0}　全長 {actual:0.00} m", EditorStyles.miniLabel);
                if (detailed)
                {
                    EditorGUILayout.LabelField($"粒子 {working.positions.Length:N0}　設定の全長 {working.settings.cableLength:0.000} m　" +
                                               $"最低限必要な長さ {CableShapeInitializer.RequiredLength(working.controlPoints, working.settings):0.000} m", EditorStyles.miniLabel);
                }
            }
        }

        // ---------- メッセージ（スクロールの外。いつも見える） ----------

        private void DrawMessages()
        {
            string error;
            if (working.controlPoints.Count >= 2 && !CableShapeInitializer.Validate(working.settings, working.controlPoints, out error))
            {
                EditorGUILayout.HelpBox(error, MessageType.Error);
            }
            else if (!string.IsNullOrEmpty(message))
            {
                EditorGUILayout.HelpBox(message, messageType);
            }
            // なじませたあとも突き抜けていれば、直す操作（中間点を足す）をその場に置く
            if (handles.penetrations.Count > 0 && shapeSettled && !runner.IsRunning && working.controlPoints.Count >= 2)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    ModeToggle(new GUIContent(handles.mode == CableSceneHandles.Mode.AddPoint ? "中間点の追加を終える" : "中間点を足す",
                            "押してから、Scene ビューで、赤い印の外側（机の上など）をクリックする"),
                        CableSceneHandles.Mode.AddPoint, true);
                    CableGuiProbe.Mark("penetrationAddPoint");
                }
            }
        }
    }
}
#endif
