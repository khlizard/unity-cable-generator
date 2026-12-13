#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Stage = TokageWorks.CableEditSession.Stage;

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

        private static readonly string[] MODE_LABELS = { L.N("かんたん"), L.N("詳細") };
        private static readonly Color START_COLOR = new Color(0.3f, 0.9f, 0.4f);
        private static readonly Color END_COLOR = new Color(1f, 0.4f, 0.35f);

        // この OnGUI の中で変えた設定に要る更新
        private Change pending;

        private void OnGUI()
        {
            session.EnsureWorking();
            serializedWorking.Update();
            pending = Change.None;
            EditorGUIUtility.wideMode = true;
            EditorGUIUtility.labelWidth = 132f;

            // 編集していたケーブルがシーンから消えたら、待機に戻す
            if (stage == Stage.Edit && editingObject == null && Event.current.type == EventType.Layout) session.ExitToIdle();
            if (stage == Stage.Idle)
            {
                if ((homeDirty || homeRows == null) && Event.current.type == EventType.Layout) RefreshHome();
                if (homeRows != null) DrawHome();
                DrawMessages();
                return;
            }

            DrawHeader();
            if (CableCustomizeWindow.IsPlacing)
            {
                EditorGUILayout.HelpBox(L.T("「Ports and Custom Connectors」のウィンドウで、つなぐ先を作っている最中です。終えるまで、Scene ビューのクリックはつなぐ先を作ります。"), MessageType.Info);
            }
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
                session.RefreshTypeIndex();
                if (pending == Change.Shape) session.RefreshShape();
                else if (pending == Change.Mesh) session.UpdatePreview();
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

        /// <summary>
        /// 端が、留めた道筋の終わり（始点なら始まり）より手前にあると、ケーブルが行き過ぎて戻る。
        /// 端を先に見当で置くので起きやすい。知らせて、端を道筋の先へ動かせるようにする
        /// </summary>
        private void DrawEndBehindRun(bool isStart)
        {
            var cps = working.controlPoints;
            if (cps.Count < 4 || (isStart ? startTerminal : endTerminal) != null) return;
            int near = isStart ? 1 : cps.Count - 2;
            int next = isStart ? 2 : cps.Count - 3;
            if (!CableFasten.IsValid(cps, near) || !CableFasten.IsValid(cps, next)) return;
            CableControlPoint endPoint = cps[isStart ? 0 : cps.Count - 1];
            Vector3 normal = CableFasten.Normal(cps[near]);
            Vector3 run = Vector3.ProjectOnPlane(cps[near].position - cps[next].position, normal);
            Vector3 toEnd = Vector3.ProjectOnPlane(endPoint.position - cps[near].position, normal);
            if (run.sqrMagnitude < 1e-6f || toEnd.magnitude < 0.1f || Vector3.Angle(run, toEnd) < 100f) return;
            string end = isStart ? L.T("始点") : L.T("終点");
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent(L.F("{0}が留めた所より手前にあり、ケーブルが行き過ぎて戻ります。", end), L.F("{0}を、留めた道筋の先（30 cm）へ動かせる", end)), EditorStyles.wordWrappedMiniLabel);
                if (GUILayout.Button(new GUIContent(L.F("{0}を先へ動かす", end), L.F("{0}を、留めた道筋をそのまま延ばした先（30 cm）へ動かす", end)), EditorStyles.miniButton, GUILayout.Width(110f)))
                {
                    CableSettings s = working.settings;
                    Vector3 surface = CableFasten.SurfacePoint(cps[near], s.Radius);
                    Vector3 hit = Vector3.zero;
                    Vector3 hitNormal = normal;
                    bool found = false;
                    foreach (float distance in new[] { 0.3f, 0.2f, 0.1f })
                    {
                        if (CableSceneHandles.ProbeSurface(s, surface + run.normalized * distance + normal * 0.05f, -normal, 0.1f, out hit, out hitNormal))
                        {
                            found = true;
                            break;
                        }
                    }
                    if (found)
                    {
                        Vector3 point = hit + hitNormal * s.Radius;
                        session.Edit("Move Cable End", () => CableSceneHandles.PlaceEndpoint(working, endPoint, isStart, point, hitNormal));
                        session.OnControlPointsChanged();
                    }
                    else session.ShowMessage(L.F("留めた道筋の先に面（Collider）が無いので、{0}を動かせません。「置き直す」で置いてください。", end), MessageType.Warning);
                    GUIUtility.ExitGUI();
                }
                CableGuiProbe.Mark(isStart ? "moveStartAhead" : "moveEndAhead");
            }
        }

        private void ApplyRunLength(Vector2Int run, float length)
        {
            var cps = working.controlPoints;
            CableSettings s = working.settings;
            CableFasten.SurfaceProbe probe = (Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 hitNormal) =>
                CableSceneHandles.ProbeSurface(s, from, direction, distance, out point, out hitNormal);
            bool done = false;
            session.Edit("Edit Cable Fasteners", () =>
            {
                done = CableFasten.SetRunLength(cps, run.x, run.y, length, s, probe);
                if (done && fastenInterval > 0f) CableFasten.Respace(cps, s, fastenInterval, probe);
            });
            handles.selectedPoint = -1;
            if (done) session.OnControlPointsChanged();
            else session.ShowMessage(L.F("その長さ（{0:0.00} m）にはできません。ずらした先に、留める面（Collider）がありません。", length), MessageType.Warning);
        }

        /// <summary>いまの設定が、この置き方を選んだときの値と同じか（読み込んでも何も変わらないか）</summary>
        private bool StyleMatches(CablePresets.Preset style)
        {
            CableSettings copy = working.settings.Clone();
            style.Apply(copy);
            return JsonUtility.ToJson(copy) == JsonUtility.ToJson(working.settings);
        }

        /// <summary>留める点が wanted 個にいちばん近くなる間隔（m）。写しの上で留め直して数える</summary>
        private float IntervalForCount(List<CableControlPoint> cps, CableSettings s, int wanted)
        {
            float best = fastenInterval;
            int bestDifference = int.MaxValue;
            // 広い間隔から試し、同じ近さなら狭いほう（留める数が多いほう）を選ぶ
            for (int cm = 500; cm >= 5; cm -= 5)
            {
                var copy = new List<CableControlPoint>(cps.Count);
                foreach (CableControlPoint cp in cps) copy.Add(cp.Clone());
                CableFasten.Respace(copy, s, cm / 100f,
                    (Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 hitNormal) =>
                        CableSceneHandles.ProbeSurface(s, from, direction, distance, out point, out hitNormal));
                int count = 0;
                foreach (CableControlPoint cp in copy) if (CableFasten.IsValid(cp)) count++;
                int difference = Mathf.Abs(count - wanted);
                if (difference <= bestDifference)
                {
                    bestDifference = difference;
                    best = cm / 100f;
                }
            }
            return best;
        }

        private void Field(string path, string label, Change change)
        {
            SerializedProperty property = serializedWorking.FindProperty(path);
            if (property == null) return;
            EditorGUI.BeginChangeCheck();
            var content = new GUIContent(label, L.T(property.tooltip));
            if (property.propertyType == SerializedPropertyType.Enum && L.Current != L.JAPANESE)
            {
                // 選ぶ項目の名前は属性（InspectorName）に日本語で書いてあり、Unity はそれをそのまま出す。ほかの言語では、訳した名前の一覧を自分で出す
                int picked = EditorGUILayout.Popup(content, property.enumValueIndex, L.Each(property.enumDisplayNames));
                if (picked != property.enumValueIndex) property.enumValueIndex = picked;
            }
            else
            {
                EditorGUILayout.PropertyField(property, content);
            }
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
                GUILayout.Label(stage == Stage.Edit && editingAsset != null ? L.F("編集中：{0}", editingAsset.name) : L.T("新しいケーブル"), EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                int mode = GUILayout.Toolbar(detailed ? 1 : 0, L.Each(MODE_LABELS), EditorStyles.toolbarButton, GUILayout.Width(120f));
                if ((mode == 1) != detailed)
                {
                    detailed = mode == 1;
                    EditorPrefs.SetBool(PREF_DETAILED, detailed);
                }
                // 何も変えていないときは、捨てるものが無いので「閉じる」と出す
                GUIContent leave = changed ? new GUIContent(L.T("キャンセル"), L.T("保存せずに、最初の画面へ戻る")) : new GUIContent(L.T("閉じる"), L.T("最初の画面へ戻る（変えたものはありません）"));
                if (GUILayout.Button(leave, EditorStyles.toolbarButton, GUILayout.Width(64f)))
                {
                    session.Cancel();
                    GUIUtility.ExitGUI();
                }
            }
        }

        // ---------- 1 プリセット ----------

        private void DrawType()
        {
            Header(L.T("1　プリセット"));

            // プリセットが多いので、音響・映像・電源などの分類から選ぶ（「分類/名前」で Unity がサブメニューにする）
            int[] typeOfItem;
            string[] labels;
            string[] names = CablePresets.BuildTypeMenu(out typeOfItem, out labels);
            typeIndex = Mathf.Clamp(typeIndex, 0, CablePresets.TYPES.Length);
            int current = Mathf.Max(System.Array.IndexOf(typeOfItem, typeIndex - 1), 0);
            // 欄には名前だけを出す（Popup に任せると「分類/」まで出る）。押すとメニューを開き、選んだ結果は次の描画で受け取る
            Rect row = EditorGUILayout.GetControlRect();
            Rect field = EditorGUI.PrefixLabel(row, new GUIContent(L.T("プリセット"), L.T("用途（音響・映像・PC・電源・その他）から選ぶ。選ぶと、太さ・硬さ・端子・曲がり方がまとめて入る")));
            string label = labels[current];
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
                    session.Edit("Apply Cable Preset", () => CablePresets.TYPES[picked - 1].Apply(working.settings));
                    session.RefreshShape();
                }
            }
            // どちらの端にどの端子が付くか。置く順番（始点が先）を決める手がかりになる
            CableSettings typeSettings = working.settings;
            string ends = typeSettings.HasConnector
                ? L.F("始点：{0}\n終点：{1}", typeSettings.ConnectorDisplayName(true), typeSettings.ConnectorDisplayName(false))
                : L.T("端子は付きません（線だけ）");
            // かんたんでは「3 本並び」の欄を出さないので、3 本並びのプリセットならここに書く
            if (!detailed && typeSettings.TripleCordActive) ends += L.T("\n黄・白・赤の 3 本が並んだケーブル");
            // 「カール」の欄も詳細だけなので、同じようにここに書く
            if (!detailed && typeSettings.coil) ends += L.T("\nカールしたケーブル");
            EditorGUILayout.LabelField(" ", ends, EditorStyles.wordWrappedMiniLabel);
            // 新しいケーブルは、前に使ったプリセットのまま始点のクリック待ちで始まる。違う種類を作る人が、先にここを見るように書く
            if (handles.mode == CableSceneHandles.Mode.PlaceStart && working.controlPoints.Count == 0)
            {
                EditorGUILayout.LabelField(" ", L.T("ほかの種類のケーブルを作るときは、始点を置く前に上で選びます（置いたあとでも変えられます）。"),
                    EditorStyles.wordWrappedMiniLabel);
            }

            // かんたんでは長さはいつも自動。自動を切った古いケーブルを開いたときだけ、全長の欄が出る
            if (detailed) Field("autoLength", L.T("長さを自動で決める"), Change.Shape);
            if (working.autoLength)
            {
                SerializedProperty slack = serializedWorking.FindProperty("lengthSlack");
                EditorGUI.BeginChangeCheck();
                float percent = EditorGUILayout.Slider(new GUIContent(L.T("たるみ (%)"), L.T("点を順に結んだ長さに、この割合の長さを足して全長にする（たるませる長さ）。大きいほど、うねりやループが増える。棒に巻きつけた所と、留めた点と点の間には足さない")),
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
                    // 留めた所の長さも出す（「壁に 3 m」のつもりで作ると、全長は床へ下りるぶんだけ長くなる）
                    float fastened = 0f;
                    for (int i = 1; i < working.controlPoints.Count - 2; i++)
                    {
                        if (CableFasten.IsValid(working.controlPoints, i) && CableFasten.IsValid(working.controlPoints, i + 1))
                        {
                            fastened += Vector3.Distance(working.controlPoints[i].position, working.controlPoints[i + 1].position);
                        }
                    }
                    // 留めた点と点の間で足した長さ（面をまたぐ曲がりと「留めた間の余り」）は、たるみと分けて出す。
                    // まとめて「たるみ」と出すと、たるみ (%) を下げても数字が減らず、何の値か分からなくなる
                    // 残り（端子をまっすぐ出すのに要る長さなど）は、今までどおり「たるみ」に入れる
                    float byFasten = Mathf.Min(added, FastenExtraLengthCached());
                    float bySlack = added - byFasten;
                    var notes = new List<string>();
                    if (fastened >= 0.005f) notes.Add(L.F("うち留めた所 {0:0.00} m", fastened));
                    if (bySlack >= 0.005f) notes.Add(L.F("たるみ +{0:0.00} m", bySlack));
                    if (byFasten >= 0.005f) notes.Add(L.F("留めた間 +{0:0.00} m", byFasten));
                    total = $"{working.settings.cableLength:0.00} m" + (notes.Count > 0 ? L.F("（{0}）", string.Join(L.T("、"), notes.ToArray())) : "");
                }
                // 欄が狭いと末尾が切れるので、マウスを乗せると全部読めるようにする
                EditorGUILayout.LabelField(new GUIContent(L.T("全長")), new GUIContent(total, L.F("{0}\n「たるみ」は、たるみ (%) で足した長さ。「留めた間」は、留めた点と点の間で足した長さ（面をまたぐ所の曲がりと、留めた間の余り）", total)));
            }
            else
            {
                // 小数 2 桁で出す（1.431064 のような桁は読めない）
                SerializedProperty lengthProperty = serializedWorking.FindProperty("settings.cableLength");
                EditorGUI.BeginChangeCheck();
                float lengthValue = EditorGUILayout.FloatField(new GUIContent(L.T("全長 (m)"), L.T(lengthProperty.tooltip)), Mathf.Round(lengthProperty.floatValue * 100f) / 100f);
                if (EditorGUI.EndChangeCheck())
                {
                    lengthProperty.floatValue = Mathf.Max(lengthValue, 0.01f);
                    Mark(Change.Shape);
                }
            }

            // 太さとカールはプリセットで決まるので、かんたんでは出さない
            if (detailed)
            {
                EditorGUI.BeginChangeCheck();
                SerializedProperty diameter = serializedWorking.FindProperty("settings.diameter");
                // 確定してから反映する。打っている途中の値（25 の途中の 2 など）で、カールの線の直径が削られないように
                float mm = EditorGUILayout.DelayedFloatField(new GUIContent(L.T("直径 (mm)"), L.T(diameter.tooltip)), diameter.floatValue * 1000f);
                if (EditorGUI.EndChangeCheck())
                {
                    diameter.floatValue = mm / 1000f;
                    Mark(Change.Shape);
                    typeIndex = 0;
                }
                DrawCoil();
            }
            DrawTripleCord();
            // 硬さとマテリアルはプリセットと色で決まるので、かんたんでは出さない
            if (detailed)
            {
                EditorGUI.BeginChangeCheck();
                Field("settings.bendStiffness", L.T("硬さ（曲がりにくさ）"), Change.Shape);
                Field("settings.segmentLength", L.T("粒子の間隔 (m)"), Change.Shape);
                if (EditorGUI.EndChangeCheck()) typeIndex = 0;
            }
            DrawColor();
            if (detailed) Field("material", L.T("マテリアル"), Change.Mesh);
            if (CableMaterialLibrary.IsCustomMaterial(working.material))
            {
                EditorGUILayout.LabelField(" ", L.T("ケーブルは自分のマテリアルのままです（色は端子にだけ付きます）"), EditorStyles.wordWrappedMiniLabel);
            }
            if (detailed) DrawStiffnessInfo();
        }

        /// <summary>カールの ON/OFF と線の直径。細かい値は「5 メッシュ」に置く</summary>
        private void DrawCoil()
        {
            Field("settings.coil", L.T("カール"), Change.Shape);
            CableGuiProbe.Mark("coil");
            if (!working.settings.coil) return;
            EditorGUI.BeginChangeCheck();
            SerializedProperty wire = serializedWorking.FindProperty("settings.coilWireDiameter");
            float mm = EditorGUILayout.DelayedFloatField(new GUIContent(L.T("線の直径 (mm)"), L.T(wire.tooltip)), wire.floatValue * 1000f);
            CableGuiProbe.Mark("coilWire");
            if (EditorGUI.EndChangeCheck())
            {
                wire.floatValue = mm / 1000f;
                Mark(Change.Shape);
            }
            EditorGUI.BeginChangeCheck();
            SerializedProperty pitch = serializedWorking.FindProperty("settings.coilPitch");
            float pitchMm = EditorGUILayout.DelayedFloatField(new GUIContent(L.T("巻きの間隔 (mm)"), L.T(pitch.tooltip)), pitch.floatValue * 1000f);
            CableGuiProbe.Mark("coilPitch");
            if (EditorGUI.EndChangeCheck())
            {
                pitch.floatValue = pitchMm / 1000f;
                Mark(Change.Mesh);
            }
            EditorGUILayout.LabelField(" ", L.T("「直径」がカールの外側の太さになります。間隔を広げると、伸びたカールになります。"), EditorStyles.wordWrappedMiniLabel);
        }

        /// <summary>
        /// 3 本並びの ON/OFF。詳細だけに出す（かんたんでは、プリセットで決まる。プリセットの欄の下に書く）。
        /// 分かれる長さと差し込み口の間隔は「5 メッシュ」に置く
        /// </summary>
        private void DrawTripleCord()
        {
            if (detailed)
            {
                Field("settings.tripleCord", L.T("3 本並び"), Change.Mesh);
                CableGuiProbe.Mark("tripleCord");
            }
            if (!working.settings.tripleCord) return;
            if (!working.settings.TripleCordActive)
            {
                EditorGUILayout.HelpBox(L.T("3 本並びは、カールと、L字・登録した端子とは一緒に使えません"), MessageType.Info);
            }
        }

        /// <summary>色の見本を並べて、押して選ぶ（ドロップダウンより一目で分かる）</summary>
        private void DrawColor()
        {
            SerializedProperty property = serializedWorking.FindProperty("settings.color");
            if (property == null) return;
            var values = (CableColor[])System.Enum.GetValues(typeof(CableColor));
            Rect row = EditorGUILayout.GetControlRect(false, 22f);
            Rect field = EditorGUI.PrefixLabel(row, new GUIContent(L.T("色"), L.T(property.tooltip)));
            const float SWATCH = 24f;
            const float GAP = 3f;
            for (int i = 0; i < values.Length; i++)
            {
                var rect = new Rect(field.x + i * (SWATCH + GAP), field.y + 1f, SWATCH, SWATCH - 4f);
                bool selected = property.intValue == (int)values[i];
                string name = L.T(property.enumDisplayNames[i]);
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
                GUI.Label(new Rect(labelX, field.y, field.xMax - labelX, field.height), L.T(property.enumDisplayNames[index]), EditorStyles.miniLabel);
            }
            CableGuiProbe.Mark("color");
        }

        /// <summary>太さと硬さから決まる量を表示する（設定したループや蛇行が下限で大きくなっていれば、それも）</summary>
        private void DrawStiffnessInfo()
        {
            CableSettings s = working.settings;
            string text = L.F("宙に突き出して保てる長さの目安: 約 {0:0} cm　／　いちばんきつい曲げ半径: {1:0.0} cm", s.SelfSupportLength * 100f, s.MinBendRadius * 100f);
            if (s.EffectiveLoopRadius > s.loopRadius + 1e-4f)
            {
                text += L.F("\nこの太さと硬さでは小さく巻けないので、ループの半径は {0:0.00} m になります（設定は {1:0.00} m）。", s.EffectiveLoopRadius, s.loopRadius);
            }
            if (s.EffectiveMeanderWavelength > s.meanderWavelength + 1e-4f)
            {
                text += L.F("\n同じ理由で、蛇行の細かさは {0:0.00} m になります（設定は {1:0.00} m）。", s.EffectiveMeanderWavelength, s.meanderWavelength);
            }
            EditorGUILayout.HelpBox(text, MessageType.None);
        }

        // ---------- 2 両端と経路 ----------

        private void DrawEnds()
        {
            Header(L.T("2　両端と経路"));
            DrawEndpoint(true);
            DrawEndpoint(false);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(working.controlPoints.Count < 2 || runner.IsRunning))
                {
                    if (GUILayout.Button(new GUIContent(L.T("始点と終点を入れ替える"), L.T("両端を入れ替える。端子は始点・終点の設定のままなので、端子の付く端が反対になる。中間点・巻きつけ・つなぐ先は残す")), EditorStyles.miniButton))
                    {
                        session.SwapEnds();
                        GUIUtility.ExitGUI();
                    }
                }
                CableGuiProbe.Mark("swapEnds");
            }

            CableSettings s = working.settings;
            if (CableConnectorBuilder.UsesColorRing(s.startConnector) || CableConnectorBuilder.UsesColorRing(s.endConnector))
            {
                // 3 本並びの端子は、3 本それぞれ黄・白・赤に決まっている。選べる欄を出すと、選んでも変わらない
                if (s.TripleCordActive) EditorGUILayout.LabelField(L.T("端子の色"), L.T("黄・白・赤（3 本並び）"));
                else
                {
                    Field("settings.connectorColor", L.T("端子の帯の色"), Change.Mesh);
                    // 赤と白で組にするのは RCA だけ。フォーンなどには出さない
                    if (s.startConnector == CableConnectorType.Rca || s.endConnector == CableConnectorType.Rca)
                        EditorGUILayout.LabelField(" ", L.T("赤と白の 2 本は、色を変えて 1 本ずつ作ります"), EditorStyles.wordWrappedMiniLabel);
                }
            }
            if (detailed && s.HasConnector)
            {
                Field("settings.connectorScale", L.T("端子の倍率"), Change.Shape);
                Field("connectorMaterial", L.T("端子のマテリアル"), Change.Mesh);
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

            // かんたんでは、置いた端は 1 行にたたむ（「2 両端と経路」が縦に長くなるため）。知らせのある端は開いたままにする
            // たたむのは、両端を置き終えてから（置くたびに並びが動くと、次に押すボタンの位置がずれる）
            bool canFold = !detailed && exists && cps.Count >= 2 &&
                           handles.mode != CableSceneHandles.Mode.PlaceStart && handles.mode != CableSceneHandles.Mode.PlaceEnd;
            bool folded = canFold && !(isStart ? startOpen : endOpen) && !(isStart ? holdStart : holdEnd) &&
                          (linked || string.IsNullOrEmpty(isStart ? working.fromPath : working.toPath)) &&
                          (isStart ? s.startConnector : s.endConnector) != CableConnectorType.Custom &&
                          !CableConnectorBuilder.IsLShaped(connector);
            if (folded && linked)
            {
                string expectedLabel;
                folded = !(CablePort.TryExpected(terminal, portTypes, out expectedLabel) && !portTypes.Contains(isStart ? s.startConnector : s.endConnector));
            }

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
                        if (GUILayout.Toggle(selected, new GUIContent(isStart ? L.T("始点") : L.T("終点"), L.T("Scene ビューでこの点を選ぶ")), EditorStyles.miniButton, GUILayout.Width(52f)) && !selected)
                        {
                            handles.selectedPoint = index;
                            if (handles.mode == CableSceneHandles.Mode.Grab) handles.SetMode(CableSceneHandles.Mode.None);
                            SceneView.RepaintAll();
                        }
                    }
                    if (folded)
                    {
                        string full = connector != CableConnectorType.None ? s.ConnectorDisplayName(isStart) : L.T("端子なし");
                        // 1 行に収めるため、端子の名前の説明（「（機材の電源入口）」など）は外す。全部の名前はツールチップに出す
                        string summary = connector != CableConnectorType.None ? s.ConnectorShortName(isStart) : full;
                        summary += linked ? " → " + terminal.name : "";
                        string tip = linked ? L.F("{0} を、差し込み口（つなぐ先）「{1}」につないでいる", full, terminal.name) : L.F("{0}。差し込み口（つなぐ先）には、つないでいない", full);
                        GUILayout.Label(new GUIContent(summary, tip), EditorStyles.miniLabel, GUILayout.MinWidth(40f));
                    }
                    GUILayout.FlexibleSpace();
                    if (canFold)
                    {
                        bool open = !folded;
                        bool next = GUILayout.Toggle(open, new GUIContent(L.T("つなぐ先・端子を変える"), L.T("この端の、つなぐ先（差し込み口）と端子の欄を開く・たたむ")), EditorStyles.miniButton, GUILayout.Width(132f));
                        if (next != open)
                        {
                            if (isStart) startOpen = next;
                            else endOpen = next;
                        }
                        CableGuiProbe.Mark(isStart ? "foldStart" : "foldEnd");
                    }
                    // つなぐ先に従う端は、クリックでは置かない
                    if (!linked)
                    {
                        // 新しく作り始めたときは、押さなくてもクリック待ちになっている。待っているあいだは、そのことを書く
                        CableSceneHandles.Mode placeMode = isStart ? CableSceneHandles.Mode.PlaceStart : CableSceneHandles.Mode.PlaceEnd;
                        GUIContent place = handles.mode == placeMode
                            ? new GUIContent(L.T("クリック待ち（Esc でやめる）"), L.T("Scene ビューで、置きたい所をクリックする。このボタンをもう一度押すか Esc で、置くのをやめる"))
                            : exists
                                ? new GUIContent(L.T("置き直す"), L.T("Scene ビューでクリックして、この端を置き直す"))
                                : new GUIContent(L.T("Scene でクリックして置く"), L.T("押してから、Scene ビューで置きたい所をクリックする"));
                        ModeToggle(place, placeMode, true, GUILayout.Width(exists && handles.mode != placeMode ? 64f : 170f));
                    }
                }
                if (folded) return;

                // つなぐ先
                // ケーブルの先に付くプラグの形（端子）とは別のもの。機材の側に置く目印で、使わなくてもケーブルは作れる
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    var picked = (Transform)EditorGUILayout.ObjectField(
                        new GUIContent(L.T("つなぐ先"), L.T("機材の差し込み口に置く目印（空のオブジェクト）。Scene ビューでは水色の丸で出て、丸の中をクリックするとここに入る。入れると、この端が目印と一緒に動く。機材を動かしても、最初の画面で合わせ直せる。使わなくてもよい。+Z がケーブルの出る向き、+Y が端子の上")),
                        terminal, typeof(Transform), true);
                    if (EditorGUI.EndChangeCheck()) session.SetTerminal(isStart, picked);
                    if (terminal != null)
                    {
                        // 隣の差し込み口へ挿し替える入口（「外す」→「置き直す」の 2 段を、探し当てられない人がいた）
                        if (GUILayout.Button(new GUIContent(L.T("つなぎ替える"), L.T("この端を、ほかのつなぐ先へつなぎ替える。押してから、Scene ビューで新しいつなぐ先（水色の丸）か、置きたい所をクリックする。いまのつなぐ先からは外れる（つなぐ先そのものは動かない）")), GUILayout.Width(80f)))
                        {
                            session.SetTerminal(isStart, null);
                            handles.SetMode(isStart ? CableSceneHandles.Mode.PlaceStart : CableSceneHandles.Mode.PlaceEnd);
                            GUIUtility.ExitGUI();
                        }
                        CableGuiProbe.Mark(isStart ? "relinkStart" : "relinkEnd");
                        if (GUILayout.Button(new GUIContent(L.T("外す"), L.T("この端をつなぐ先から切り離す（形は今のまま残る）")), GUILayout.Width(40f)))
                        {
                            session.SetTerminal(isStart, null);
                            GUIUtility.ExitGUI();
                        }
                    }
                    CableGuiProbe.Mark(isStart ? "portStart" : "portEnd");
                }
                // かんたんでは、同じことを「つなぐ先」の欄のツールチップに書いてある
                if (detailed && linked && !(isStart ? holdStart : holdEnd))
                {
                    EditorGUILayout.LabelField(" ", L.T("つなぐ先と一緒に動きます。機材を動かしても、あとで合わせ直せます"), EditorStyles.wordWrappedMiniLabel);
                }
                string recordedPath = isStart ? working.fromPath : working.toPath;
                if (!linked && !string.IsNullOrEmpty(recordedPath))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.HelpBox(L.F("つなぐ先が見つかりません: {0}", recordedPath), MessageType.Warning);
                        if (GUILayout.Button(new GUIContent(L.T("消す"), L.T("この端のつなぐ先の記録を消す")), GUILayout.Width(40f), GUILayout.Height(38f)))
                        {
                            session.Edit("Clear Cable Terminal", () =>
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
                    if (offset.angle > CableAutoRouter.END_ANGLE_TOLERANCE) amount += L.F("、向き {0:0} 度", offset.angle);
                    EditorGUILayout.HelpBox(L.F("つなぐ先と {0} 離れています。", amount), MessageType.Warning);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(new GUIContent(L.T("つなぐ先を寄せる"), L.T("ケーブルは今のまま。つなぐ先を、ケーブルの端へ動かす"))))
                        {
                            session.ResolveHeldEnd(isStart, true);
                            GUIUtility.ExitGUI();
                        }
                        bool small = offset.distance <= CableAutoRouter.NUDGE_DISTANCE && offset.angle <= CableAutoRouter.NUDGE_ANGLE;
                        if (GUILayout.Button(new GUIContent(L.T("ケーブルを寄せる"), small
                                ? L.T("つなぐ先は今のまま。ケーブルの形を残して、端だけ寄せる")
                                : L.T("つなぐ先は今のまま。ケーブルの形を作り直す（つまんで直した形は残らない）"))))
                        {
                            session.ResolveHeldEnd(isStart, false);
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
                        Vector3 position = EditorGUILayout.Vector3Field(new GUIContent(L.T("つなぐ先の位置"), L.T("つなぐ先（差し込み口）の位置（ワールド座標）。変えると、つなぐ先が動き、ケーブルが付いてくる")), terminal.position);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(terminal, "Move Cable Terminal");
                            terminal.position = position;
                            if (session.SyncTerminals()) session.RefreshShape();
                        }
                    }
                    else using (new EditorGUI.DisabledScope(linked))
                    {
                        EditorGUI.BeginChangeCheck();
                        Vector3 position = EditorGUILayout.Vector3Field(L.T("位置"), cp.position);
                        if (EditorGUI.EndChangeCheck())
                        {
                            session.Edit("Edit Cable Point", () =>
                            {
                                cp.position = position;
                                cp.surfaceNormal = Vector3.zero;
                            });
                            session.OnControlPointsChanged();
                        }
                    }
                }

                // 端子
                Field(isStart ? "settings.startConnector" : "settings.endConnector", L.T("端子"), Change.Shape);
                // 「登録した端子」を選んだ端には、定義を入れる欄を出す
                if ((isStart ? s.startConnector : s.endConnector) == CableConnectorType.Custom)
                {
                    Field(isStart ? "settings.startCustomConnector" : "settings.endCustomConnector", L.T("端子の定義"), Change.Shape);
                    CableConnectorDefinition definition = s.CustomConnector(isStart);
                    if (definition == null)
                    {
                        EditorGUILayout.HelpBox(L.T("端子の定義を入れてください。入れるまでは端子なしになります。定義は、カスタマイズのウィンドウで作れます。"), MessageType.Info);
                        if (GUILayout.Button(new GUIContent(L.T("端子を登録する（カスタマイズを開く）"), L.T("Tools > TokageWorks > Ports and Custom Connectors の「登録した端子」を開く")), EditorStyles.miniButton))
                        {
                            CableCustomizeWindow.OpenConnectors();
                            GUIUtility.ExitGUI();
                        }
                    }
                    else if (!definition.IsUsable)
                    {
                        EditorGUILayout.HelpBox(L.T("この定義にはメッシュが入っていません。入れるまでは端子なしになります。"), MessageType.Warning);
                    }
                }

                if (linked) DrawPortMismatch(isStart, terminal);

                // 向きと回転。つなぐ先に従う端は、つなぐ先が決めるので出さない（Scene ビューのハンドルで回す）。
                // かんたんでは、置いた面から自動で決まる向きのまま使う
                if (exists && !linked && detailed)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUI.BeginChangeCheck();
                        bool useDirection = EditorGUILayout.Toggle(
                            new GUIContent(L.T("向きを指定"), L.T("ケーブルがこの端から出ていく向きを決める。根元がまっすぐになり、端子が機材にまっすぐ挿さる。Scene ビューで点を選ぶと矢印が出る")),
                            cp.useDirection);
                        if (EditorGUI.EndChangeCheck())
                        {
                            session.Edit("Edit Cable Point", () =>
                            {
                                cp.useDirection = useDirection;
                                // 置いた面が分かっていれば、ON で面に垂直に、OFF で面に寝かせる
                                if (!linked && cp.HasSurfaceNormal)
                                {
                                    if (useDirection) cp.StandOnSurface(s.Radius, connector != CableConnectorType.None);
                                    else cp.LayOnSurface(s.Radius);
                                }
                            });
                            session.OnControlPointsChanged();
                        }
                        using (new EditorGUI.DisabledScope(linked || !cp.HasSurfaceNormal))
                        {
                            if (GUILayout.Button(new GUIContent(L.T("面に垂直"), L.T("クリックして置いた面から、まっすぐ出る向きにする。端子の付いた端は、端子が面に挿さる位置に置く")), EditorStyles.miniButton, GUILayout.Width(70f)))
                            {
                                session.Edit("Edit Cable Point", () => cp.StandOnSurface(s.Radius, connector != CableConnectorType.None));
                                session.OnControlPointsChanged();
                            }
                        }
                    }
                    if (cp.useDirection)
                    {
                        using (new EditorGUI.DisabledScope(linked))
                        {
                            EditorGUI.BeginChangeCheck();
                            Vector3 direction = EditorGUILayout.Vector3Field(new GUIContent(L.T("向き"), L.T("ケーブルが出ていく向き（ワールド座標）")), RoundForDisplay(cp.direction));
                            if (EditorGUI.EndChangeCheck() && direction.sqrMagnitude > 1e-8f)
                            {
                                session.Edit("Rotate Cable End", () => cp.direction = direction);
                                session.OnControlPointsChanged();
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
                        Field(isStart ? "settings.startConnectorRoll" : "settings.endConnectorRoll", L.T("ケーブルの出る向き (度)"), Change.Shape);
                        bool directionUsed = CableShapeInitializer.DirectionUsed(working.settings, working.controlPoints, isStart);
                        bool buttons = directionUsed && DrawLExitButtons(cp, isStart);
                        EditorGUILayout.LabelField(" ", !directionUsed
                            ? L.T("床に寝かせた端では、プラグの頭の向きを回します。")
                            : buttons
                                ? L.T("差し込み口を正面から見た向きです。Scene ビューの黄色い矢印の向きにケーブルが出ます。")
                                : L.T("Scene ビューの黄色い矢印の向きにケーブルが出ます。"), EditorStyles.wordWrappedMiniLabel);
                    }
                    else if (detailed)
                    {
                        Field(isStart ? "settings.startConnectorRoll" : "settings.endConnectorRoll", L.T("端子の回転 (度)"), Change.Mesh);
                    }
                }
            }
        }

        private readonly List<CableConnectorType> portTypes = new List<CableConnectorType>();
        // かんたんで、始点・終点の枠を開いているか（置いたあとは 1 行にたたむ）
        private bool startOpen;
        private bool endOpen;

        /// <summary>つなぐ先に合う端子が決まっていて（名前の [ ]）、この端の端子がそれと違うときの知らせ</summary>
        private void DrawPortMismatch(bool isStart, Transform terminal)
        {
            CableSettings s = working.settings;
            CableConnectorType connector = isStart ? s.startConnector : s.endConnector;
            // 登録した端子は、何に挿す形か分からないので何も言わない
            if (connector == CableConnectorType.Custom) return;
            string label;
            if (!CablePort.TryExpected(terminal, portTypes, out label) || portTypes.Contains(connector)) return;
            CableConnectorType expected = portTypes[0];
            bool none = connector == CableConnectorType.None;
            // 片側だけに端子の付くケーブルで、端子の無い端をつないだ：端子を足すより、向きを入れ替えるほうが合う
            bool swap = none && portTypes.Contains(isStart ? s.endConnector : s.startConnector);
            string text = L.F("このつなぐ先は {0} 用です。{1}", label, (none ? L.T("この端には端子が付いていません。") : L.F("いまの端子は {0} です。", CableConnectorBuilder.DisplayName(connector))));
            if (swap) text += L.T("端子の付いた端をつなぐなら、下の「始点と終点を入れ替える」を押します。");
            else text += L.F("右のボタンで、この端の端子が {0} になります。", CableConnectorBuilder.DisplayName(expected));
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.HelpBox(text, MessageType.Info);
                if (!swap && GUILayout.Button(new GUIContent(L.T("端子を\n変える"), L.F("この端の端子を {0} にする", CableConnectorBuilder.DisplayName(expected))), GUILayout.Width(52f), GUILayout.Height(38f)))
                {
                    session.Edit("Set Cable Connector", () =>
                    {
                        if (isStart) s.startConnector = expected;
                        else s.endConnector = expected;
                    });
                    typeIndex = 0;
                    session.RefreshShape();
                    GUIUtility.ExitGUI();
                }
                CableGuiProbe.Mark(isStart ? "portFixStart" : "portFixEnd");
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
            string[] labels = { L.T("上"), L.T("下"), L.T("左"), L.T("右") };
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
                    session.Edit("Turn Cable Plug", () =>
                    {
                        if (isStart) working.settings.startConnectorRoll = roll;
                        else working.settings.endConnectorRoll = roll;
                    });
                    // 欄を通さない変更なので、Mark では作り直されない。ここで形を作り直す
                    session.RefreshShape();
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
                EditorGUILayout.PrefixLabel(new GUIContent(L.T("床や壁に這わせる"), L.T("床や壁に、テープやクリップでケーブルを留めていく。留めた所は動かず、留めた間はほぼ張る。留めていない所は、たるみのぶんだけ緩む")));
                if (placing)
                {
                    ModeToggle(new GUIContent(L.T("留めるのを終える"), L.T("留める点を置くのをやめる（Esc でもやめられる）")), CableSceneHandles.Mode.AddFastened, true);
                    CableGuiProbe.Mark("addfasten");
                }
                else using (new EditorGUI.DisabledScope(cps.Count < 2))
                {
                    // 留め具を先に選ばせる（押してからテープになっていると気づく人が多かった）
                    const string HOW = "押してから、Scene ビューで、這わせる所の始まり・角・終わりを順にクリックする。離れた 2 点の間は、「間隔」ごとに自動で留める";
                    bool tapeButton = GUILayout.Button(new GUIContent(L.T("テープで留める"), L.F("床に貼るテープで留める。{0}", L.T(HOW))));
                    CableGuiProbe.Mark("addfasten");
                    bool clipButton = GUILayout.Button(new GUIContent(L.T("クリップで留める"), L.F("壁に打つ金具（ケーブルクリップ）で留める。{0}", L.T(HOW))));
                    CableGuiProbe.Mark("addfastenclip");
                    if (tapeButton || clipButton)
                    {
                        fastenType = clipButton ? CableFastenerType.Clip : CableFastenerType.Tape;
                        EditorPrefs.SetInt(PREF_FASTEN_TYPE, (int)fastenType);
                        handles.fastenType = fastenType;
                        handles.SetMode(CableSceneHandles.Mode.AddFastened);
                    }
                }
            }
            // 何本かをまとめて這わせるとき：留めて保存したケーブルの横に並べて留める
            if (!placing)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PrefixLabel(new GUIContent(L.T("ほかのケーブルと束ねる"), L.T("テープやクリップで留めて保存したケーブルの、留めた所の横に並べて留める（何本かをまとめて机の脚や床に這わせるとき）。両端を置いてから使う。束ねるのは置くときだけで、あとで元のケーブルを直しても、ついて来ない")));
                    ModeToggle(new GUIContent(handles.mode == CableSceneHandles.Mode.PickBundle ? L.T("やめる") : L.T("Scene でケーブルをクリック"),
                            L.T("押してから、Scene ビューで、束ねたい相手（留めて保存したケーブル）をクリックする。相手の留める点の横に、太さぶんずらして留める点を置く")),
                        CableSceneHandles.Mode.PickBundle, cps.Count >= 2);
                    CableGuiProbe.Mark("addbundle");
                }
            }
            if (!placing && !CableFasten.Any(cps)) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                // かんたんでは、このケーブルの留め具をまとめて決める欄。詳細では、これから足す分（置いた分は行ごとに変える）
                bool hasAny = CableFasten.Any(cps);
                CableFastenerType shown = fastenType;
                bool mixed = false;
                if (!detailed && hasAny)
                {
                    bool first = true;
                    foreach (CableControlPoint cp in cps)
                    {
                        if (!CableFasten.IsValid(cp)) continue;
                        if (first) { shown = cp.fastener; first = false; }
                        else mixed |= cp.fastener != shown;
                    }
                }
                EditorGUILayout.PrefixLabel(new GUIContent(L.T("留め具"), detailed
                    ? L.T("これから足す留める点の留め具。置いたあとは、行の「留め具」で変える")
                    : L.T("留める点の留め具。置いたあとに変えると、このケーブルの留める点がすべて変わる")));
                EditorGUI.BeginChangeCheck();
                EditorGUI.showMixedValue = mixed;
                int type = EditorGUILayout.Popup(shown == CableFastenerType.Clip ? 1 : 0, L.Each(FASTEN_PLACE_LABELS), GUILayout.Width(80f));
                EditorGUI.showMixedValue = false;
                CableGuiProbe.Mark("fastentype");
                bool typeChanged = EditorGUI.EndChangeCheck();
                float oldLabel = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 62f;
                EditorGUI.BeginChangeCheck();
                float cm = EditorGUILayout.DelayedFloatField(new GUIContent(L.T("間隔 (cm)"), L.T("留める点と点の間隔。離れた 2 点をクリックすると、間をこの間隔で自動的に留める。置いたあとに変えると、まっすぐ留めた所を、この間隔で留め直す。0 にすると、クリックした所だけを留める")),
                    fastenInterval * 100f);
                bool intervalChanged = EditorGUI.EndChangeCheck();
                CableGuiProbe.Mark("fasteninterval");
                // 数でも決められる（「半分にしたい」を、間隔に直して考えなくてよいように）。いちばん近い数になる間隔を探す
                if (hasAny)
                {
                    int countNow = 0;
                    foreach (CableControlPoint cp in cps) if (CableFasten.IsValid(cp)) countNow++;
                    EditorGUIUtility.labelWidth = 24f;
                    EditorGUI.BeginChangeCheck();
                    int wanted = EditorGUILayout.DelayedIntField(new GUIContent(L.T("数"), L.T("留める点の数。入れた数にいちばん近くなるように、間隔を決め直す（両端と角の留める点は残るので、それより少なくはならない）")), countNow, GUILayout.Width(70f));
                    if (EditorGUI.EndChangeCheck() && wanted != countNow)
                    {
                        cm = IntervalForCount(cps, working.settings, Mathf.Max(wanted, 1)) * 100f;
                        intervalChanged = true;
                    }
                    CableGuiProbe.Mark("fastencount");
                }
                EditorGUIUtility.labelWidth = oldLabel;
                if (typeChanged || intervalChanged)
                {
                    fastenType = type == 1 ? CableFastenerType.Clip : CableFastenerType.Tape;
                    fastenInterval = Mathf.Clamp(cm / 100f, 0f, 5f);
                    if (fastenInterval < 0.05f) fastenInterval = 0f;
                    EditorPrefs.SetInt(PREF_FASTEN_TYPE, (int)fastenType);
                    EditorPrefs.SetFloat(PREF_FASTEN_INTERVAL, fastenInterval);
                    handles.fastenType = fastenType;
                    handles.fastenInterval = fastenInterval;
                    if (hasAny && ((typeChanged && !detailed) || intervalChanged))
                    {
                        CableSettings s = working.settings;
                        int countBefore = 0;
                        foreach (CableControlPoint cp in cps) if (CableFasten.IsValid(cp)) countBefore++;
                        session.Edit("Edit Cable Fasteners", () =>
                        {
                            if (typeChanged && !detailed)
                            {
                                foreach (CableControlPoint cp in cps)
                                {
                                    if (CableFasten.IsValid(cp)) cp.fastener = fastenType;
                                }
                            }
                            if (intervalChanged)
                            {
                                CableFasten.Respace(cps, s, fastenInterval,
                                    (Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 hitNormal) =>
                                        CableSceneHandles.ProbeSurface(s, from, direction, distance, out point, out hitNormal));
                            }
                        });
                        handles.selectedPoint = -1;
                        session.OnControlPointsChanged();
                        if (intervalChanged)
                        {
                            int after = 0;
                            foreach (CableControlPoint cp in cps) if (CableFasten.IsValid(cp)) after++;
                            if (after != countBefore)
                            {
                                string note = L.F("留める点は {0} か所から {1} か所になりました（両端と角の留める点は残ります）。", countBefore, after);
                                session.ShowMessage(string.IsNullOrEmpty(message) ? note : note + "\n" + message, string.IsNullOrEmpty(message) ? MessageType.Info : messageType);
                            }
                        }
                    }
                }
            }
            // テープの色は、テープで留め始める前から選べるようにする（1 つ置くまで欄が出ないと、色を選べると分からない）
            bool tape = placing && fastenType == CableFastenerType.Tape;
            foreach (CableControlPoint cp in cps) tape |= CableFasten.IsValid(cp) && cp.fastener == CableFastenerType.Tape;
            if (tape)
            {
                EditorGUI.BeginChangeCheck();
                Field("settings.fastenTapeColor", L.T("テープの色"), Change.Mesh);
                // 選んだ色を、次に作るケーブルでも使う
                if (EditorGUI.EndChangeCheck()) EditorPrefs.SetInt(CableEditSession.PREF_FASTEN_TAPE, serializedWorking.FindProperty("settings.fastenTapeColor").enumValueIndex);
            }
            if (!CableFasten.Any(cps)) return;
            // まっすぐ留めた所ごとに、長さを出し、数字で直せるようにする（マウスでは 2 m ちょうどに置きにくい）。
            // 詳細だけ。かんたんでは、下の「区間」の行の中に出す
            foreach (Vector2Int run in CableFasten.StraightRuns(cps, working.settings.Radius))
            {
                if (!detailed) break;
                float runLength = Vector3.Distance(cps[run.x].position, cps[run.y].position);
                if (runLength < 0.3f) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(18f);
                    GUILayout.Label(new GUIContent(L.F("留め {0}〜{1} の長さ (m)", run.x, run.y), L.T("まっすぐ留めた所の長さ。数字を入れると、始まりの点は動かさずに、終わりの点とその先の留める点を同じだけずらす")), EditorStyles.miniLabel);
                    EditorGUI.BeginChangeCheck();
                    float wantedLength = EditorGUILayout.DelayedFloatField(Mathf.Round(runLength * 100f) / 100f, GUILayout.Width(56f));
                    bool changed = EditorGUI.EndChangeCheck() && Mathf.Abs(wantedLength - runLength) > 0.004f;
                    CableGuiProbe.Mark("fastenlength:" + run.x);
                    GUILayout.FlexibleSpace();
                    if (changed)
                    {
                        ApplyRunLength(run, wantedLength);
                        GUIUtility.ExitGUI();
                    }
                }
            }
            if (!placing)
            {
                DrawEndBehindRun(false);
                DrawEndBehindRun(true);
            }
            if (detailed)
            {
                if (tape)
                {
                    SerializedProperty width = serializedWorking.FindProperty("settings.fastenTapeWidth");
                    EditorGUI.BeginChangeCheck();
                    float widthCm = EditorGUILayout.DelayedFloatField(new GUIContent(L.T("テープの幅 (cm)"), L.T(width.tooltip)), width.floatValue * 100f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        width.floatValue = Mathf.Clamp(widthCm / 100f, 0.01f, 0.3f);
                        Mark(Change.Shape);
                    }
                }
                SerializedProperty slack = serializedWorking.FindProperty("settings.fastenSlack");
                EditorGUI.BeginChangeCheck();
                float percent = EditorGUILayout.Slider(new GUIContent(L.T("留めた間の余り (%)"), L.T("留めた点と点の間の長さに、この割合の長さを足す。0 でぴんと張り、大きいほど留めた間が緩む（壁では垂れる）")),
                    slack.floatValue * 100f, 0f, 5f);
                if (EditorGUI.EndChangeCheck())
                {
                    slack.floatValue = percent / 100f;
                    Mark(Change.Shape);
                }
            }
        }

        private static readonly string[] FASTEN_PLACE_LABELS = { L.N("テープ"), L.N("クリップ") };
        private static readonly string[] FASTEN_ROW_LABELS = { L.N("なし"), L.N("テープ"), L.N("クリップ") };

        // 全長の行に出す「留めた間で足した長さ」。面が変わる所は物を調べて線を引くので重い。描くたびには計算せず、少し間をあける
        private float fastenExtraCache;
        private double fastenExtraTime = -1.0;
        private float fastenExtraLength;

        private float FastenExtraLengthCached()
        {
            double now = EditorApplication.timeSinceStartup;
            if (fastenExtraTime < 0.0 || now - fastenExtraTime > 0.5 || !Mathf.Approximately(fastenExtraLength, working.settings.cableLength))
            {
                fastenExtraCache = CableShapeInitializer.FastenExtraLength(working.settings, working.controlPoints);
                fastenExtraTime = now;
                fastenExtraLength = working.settings.cableLength;
            }
            return fastenExtraCache;
        }

        /// <summary>中間点の行の「留め具」。なし以外にすると、近くの面を探して留める点にする</summary>
        private void DrawFastenerPopup(CableControlPoint cp, int index)
        {
            EditorGUI.BeginChangeCheck();
            int next = EditorGUILayout.Popup((int)cp.fastener, L.Each(FASTEN_ROW_LABELS), GUILayout.Width(64f));
            CableGuiProbe.Mark("fastener:" + index);
            if (!EditorGUI.EndChangeCheck()) return;
            session.Edit("Edit Cable Fastener", () => SetFastener(cp, index, (CableFastenerType)next));
            session.OnControlPointsChanged();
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
                    session.ShowMessage(L.T("近くに面が見つからなかったので、上向きの面に留めたものとして扱います。壁に留めるなら、点を消して「クリップで留める」で置き直してください。"), MessageType.Info);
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
                EditorGUILayout.PrefixLabel(new GUIContent(L.T("中間点"), L.T("経路を寄せたい所に置く。「固定」を ON にすると、ケーブルが必ずそこを通る")));
                // 追加しているあいだは、押すと終わることが分かる文字にする（Esc を押せない人もいる）
                ModeToggle(handles.mode == CableSceneHandles.Mode.AddPoint ? L.T("追加を終える") : L.T("Scene でクリックして追加"),
                    CableSceneHandles.Mode.AddPoint, cps.Count >= 2);
                CableGuiProbe.Mark("addpoint");
            }
            // かんたんでは、たまにしか使わない通し方をたたんでおく（使っているケーブルと、選んでいる途中は開く）
            bool otherUsed = handles.mode == CableSceneHandles.Mode.PickWrap || handles.mode == CableSceneHandles.Mode.PickFollow;
            for (int i = 1; i < cps.Count - 1 && !otherUsed; i++) otherUsed = cps[i].wrap || CableFollow.IsValid(cps[i]);
            if (!detailed && !otherUsed)
            {
                otherRoutesOpen = EditorGUILayout.Foldout(otherRoutesOpen, new GUIContent(L.T("ほかの通し方"), L.T("棒に巻きつける")), true);
                CableGuiProbe.Mark("otherroutes");
            }
            if (detailed || otherUsed || otherRoutesOpen) DrawOtherRoutes();
            DrawWaypointRows();
        }

        // かんたんの「ほかの通し方」を開いているか
        private bool otherRoutesOpen;

        private void DrawOtherRoutes()
        {
            var cps = working.controlPoints;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent(L.T("棒に巻きつける"), L.T("スタンドの支柱のような棒に、ケーブルを巻きつける。棒の、巻き始めと巻き終わりの 2 か所をクリックする")));
                ModeToggle(new GUIContent(L.T("棒を 2 か所クリックして追加"), L.T("押してから、Scene ビューで棒（スタンドの支柱など）の、巻き始めと巻き終わりをクリックする。順番はどちらが先でもよい。壁のような広い面は受け付けない")),
                    CableSceneHandles.Mode.PickWrap, cps.Count >= 2);
                CableGuiProbe.Mark("addwrap");
            }
            // 「ほかのケーブルに沿わせる」の行は、画面から外した（「束ねる」と紛らわしかった）。
            // 沿わせて保存したケーブルは今までどおり開ける。処理は CableFollow と Mode.PickFollow に残してある
        }

        private void DrawWaypointRows()
        {
            var cps = working.controlPoints;
            int remove = -1;
            int removeCount = 1;
            List<CableFasten.Section> sections = detailed ? null : CableFasten.Sections(cps, working.settings.Radius);
            int sectionIndex = 0;
            for (int i = 1; i < cps.Count - 1; i++)
            {
                CableControlPoint cp = cps[i];
                bool fastened = CableFasten.IsValid(cp);
                if (fastened && !detailed)
                {
                    // かんたんでは、留める点を「区間」（同じ面でまっすぐ続くひとまとまり）ごとに 1 行にする。
                    // 点の番号は出さない（自動で留めると数が多く、中間点があると番号もずれる）。1 つずつ直すのは、Scene ビューか詳細で
                    while (sectionIndex < sections.Count && sections[sectionIndex].end < i) sectionIndex++;
                    CableFasten.Section section = sectionIndex < sections.Count ? sections[sectionIndex] : new CableFasten.Section { start = i, end = i, runStart = i };
                    int number = sectionIndex + 1;
                    int end = section.end;
                    int count = section.Count;
                    bool inRun = handles.selectedPoint >= i && handles.selectedPoint <= end;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Toggle(inRun, new GUIContent(L.F("区間 {0}", number), L.T("まっすぐ留めたひとまとまり（角と、面の変わり目で分かれる）。押すと、Scene ビューでこの区間の終わりの留める点を選ぶ")), EditorStyles.miniButton, GUILayout.Width(52f)) && !inRun)
                        {
                            handles.selectedPoint = end;
                            SceneView.RepaintAll();
                        }
                        CableGuiProbe.Mark("fastenrun:" + i);
                        // どの面の区間かを、行でも分かるようにする（「区間 1」だけでは、脚か天板かが押すまで分からなかった）
                        Vector3 faceNormal = cps[end].surfaceNormal;
                        string face = faceNormal.sqrMagnitude < 1e-6f ? "" : faceNormal.y > 0.7f ? L.T("上の面") : faceNormal.y < -0.7f ? L.T("下の面") : L.T("横の面");
                        // 留めた物の名前が分かれば、名前を出す（「区間 1」と面の向きだけでは、脚か天板かが分からなかった）。
                        // 名前は保存せず、その場で面を調べる（物の名前を変えても、消しても、古い名前が残らない）
                        string surfaceName = CableProxyCollider.SurfaceName(cps[end], working.settings);
                        if (surfaceName != null)
                        {
                            GUILayout.Label(new GUIContent(surfaceName, L.F("この区間を留めた物：{0}（{1}）", surfaceName, face)), EditorStyles.miniLabel, GUILayout.MinWidth(40f), GUILayout.MaxWidth(RunLengthShown(cps, section) ? 150f : 230f));
                        }
                        else
                        {
                            GUILayout.Label(new GUIContent(face, L.T("この区間を留めた面の向き。上の面は床や天板の上、横の面は壁や机の脚、縁")), EditorStyles.miniLabel, GUILayout.Width(40f));
                        }
                        GUILayout.Label(new GUIContent(L.F("{0} か所", count), L.T("この区間の留める点の数。上の「数」か「間隔」で変える")), EditorStyles.miniLabel, GUILayout.Width(44f));
                        // まっすぐな区間は、長さを数字で直せる（マウスでは 2 m ちょうどに置きにくい）
                        float runLength = Vector3.Distance(cps[section.runStart].position, cps[end].position);
                        if (runLength >= 0.3f)
                        {
                            GUILayout.Label(new GUIContent(L.T("長さ (m)"), L.T("この区間の長さ。数字を入れると、始まりは動かさずに、終わりの留める点とその先の留める点を同じだけずらす")), EditorStyles.miniLabel, GUILayout.Width(48f));
                            EditorGUI.BeginChangeCheck();
                            float wantedLength = EditorGUILayout.DelayedFloatField(Mathf.Round(runLength * 100f) / 100f, GUILayout.Width(56f));
                            bool lengthChanged = EditorGUI.EndChangeCheck() && Mathf.Abs(wantedLength - runLength) > 0.004f;
                            CableGuiProbe.Mark("fastenlength:" + section.runStart);
                            if (lengthChanged)
                            {
                                ApplyRunLength(new Vector2Int(section.runStart, end), wantedLength);
                                GUIUtility.ExitGUI();
                            }
                        }
                        GUILayout.FlexibleSpace();
                        if (GUILayout.Button(new GUIContent("×", L.T("この区間の留める点を消す")), GUILayout.Width(22f)))
                        {
                            remove = i;
                            removeCount = count;
                        }
                        CableGuiProbe.Mark("fastenremove:" + i);
                    }
                    // 1 か所だけ消す：Scene ビューで選んだ留める点を消す（選んでいるあいだだけ出す）
                    if (inRun && count > 1)
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            GUILayout.Space(56f);
                            if (GUILayout.Button(new GUIContent(L.T("選んだ留める点を消す"), L.T("Scene ビューで選んでいる留める点（矢印が出ている点）を、1 つだけ消す。ほかの点を消すときは、Scene ビューでその点（橙）をクリックして選ぶ")), EditorStyles.miniButton, GUILayout.Width(130f)))
                            {
                                remove = handles.selectedPoint;
                                removeCount = 1;
                            }
                            CableGuiProbe.Mark("fastenone:" + i);
                            GUILayout.FlexibleSpace();
                        }
                    }
                    i = end;
                    continue;
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool selected = handles.selectedPoint == i;
                    bool follow = CableFollow.IsValid(cp);
                    if (GUILayout.Toggle(selected, (follow ? L.T("沿う ") : cp.wrap ? L.T("巻き ") : fastened ? L.T("留め ") : L.T("中間 ")) + i, EditorStyles.miniButton, GUILayout.Width(52f)) && !selected)
                    {
                        handles.selectedPoint = i;
                        SceneView.RepaintAll();
                    }
                    if (follow)
                    {
                        // 沿わせた区間は、元のケーブルの名前と長さだけ。動かせないので、直すときは消して沿わせ直す
                        GUILayout.Label(L.F("「{0}」に沿う {1:0.00} m", cp.followName, CableMath.PolylineLength(cp.followPath, cp.followPath.Length)), EditorStyles.miniLabel);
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
                            if (cp.wrap) GUILayout.Label(new GUIContent(L.T("巻き始めの位置"), L.T("棒の軸の上の、巻き始めの位置")), GUILayout.Width(86f));
                            position = EditorGUILayout.Vector3Field(GUIContent.none, cp.position);
                        }
                        else GUILayout.FlexibleSpace();
                        bool pinned = cp.pinned;
                        // 巻きつけと留める点は必ず通るので、固定の切り替えは出さない
                        if (!cp.wrap && !fastened) pinned = GUILayout.Toggle(cp.pinned, new GUIContent(L.T("固定"), L.T("ON: 必ずここを通る / OFF: 経路を寄せるだけ")), GUILayout.Width(44f));
                        CableGuiProbe.Mark("pin:" + i);
                        if (EditorGUI.EndChangeCheck())
                        {
                            session.Edit("Edit Cable Point", () =>
                            {
                                cp.position = position;
                                cp.pinned = pinned;
                                // 留める点は、面からの位置を取り直す（面の向きはそのまま）
                                if (fastened) cp.surfacePoint = position - CableFasten.Normal(cp) * working.settings.Radius;
                            });
                            session.OnControlPointsChanged();
                        }
                        // 留め具は詳細だけ（かんたんでは「テープで留める」「クリップで留める」で置く）
                        if (detailed && !cp.wrap) DrawFastenerPopup(cp, i);
                        if (detailed && fastened && cp.fastenDirection.sqrMagnitude > 1e-8f &&
                            GUILayout.Button(new GUIContent(L.T("向きを自動に"), L.T("Scene ビューで回した向きをやめて、前後の点から決める向きに戻す")), EditorStyles.miniButton, GUILayout.Width(76f)))
                        {
                            session.Edit("Reset Cable Fastener Direction", () => cp.fastenDirection = Vector3.zero);
                            session.OnControlPointsChanged();
                        }
                    }
                    if (GUILayout.Button(new GUIContent("×", follow ? L.T("沿わせるのをやめる") : cp.wrap ? L.T("この巻きつけを消す") : L.T("この中間点を消す")), GUILayout.Width(22f))) remove = i;
                }
                if (cp.wrap && detailed) DrawWrap(cp, i);
            }
            if (remove >= 0)
            {
                session.Edit("Remove Cable Point", () => cps.RemoveRange(remove, removeCount));
                handles.selectedPoint = -1;
                session.OnControlPointsChanged();
            }
        }

        /// <summary>かんたんの巻きつけの行：巻き数と逆回りだけ（行の中に置く）</summary>
        private void DrawWrapTurns(CableControlPoint cp, int index)
        {
            EditorGUI.BeginChangeCheck();
            float oldLabel = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 44f;
            float turns = EditorGUILayout.Slider(new GUIContent(L.T("巻き数"), L.T("棒のまわりを回る回数。巻く範囲は、Scene ビューで点を選んで動かす")), Mathf.Abs(cp.wrapTurns), 0.25f, 30f);
            EditorGUIUtility.labelWidth = oldLabel;
            CableGuiProbe.Mark("wrapturns:" + index);
            bool reverse = GUILayout.Toggle(cp.wrapTurns < 0f, new GUIContent(L.T("逆回り"), L.T("巻く向きを逆にする")), GUILayout.Width(58f));
            if (EditorGUI.EndChangeCheck())
            {
                session.Edit("Edit Cable Wrap", () => cp.wrapTurns = Mathf.Max(turns, 0.25f) * (reverse ? -1f : 1f));
                session.OnControlPointsChanged();
            }
        }

        /// <summary>巻きつけの中間点の設定（巻き終わりの位置、巻き数、棒の半径など）。詳細だけ</summary>
        private void DrawWrap(CableControlPoint cp, int index)
        {
            using (new EditorGUI.IndentLevelScope())
            {
                EditorGUI.BeginChangeCheck();
                Vector3 end = EditorGUILayout.Vector3Field(new GUIContent(L.T("巻き終わりの位置"), L.T("棒の軸の上の、巻き終わりの位置")), cp.wrapEnd);
                float turns;
                bool reverse;
                using (new EditorGUILayout.HorizontalScope())
                {
                    turns = EditorGUILayout.Slider(new GUIContent(L.T("巻き数"), L.T("棒のまわりを回る回数")), Mathf.Abs(cp.wrapTurns), 0.25f, 30f);
                    CableGuiProbe.Mark("wrapturns:" + index);
                    reverse = GUILayout.Toggle(cp.wrapTurns < 0f, new GUIContent(L.T("逆回り"), L.T("巻く向きを逆にする")), GUILayout.Width(58f));
                }
                float jitter = EditorGUILayout.Slider(new GUIContent(L.T("巻きの不ぞろい"),L.T("0: 等間隔のきれいな螺旋 / 大きいほど、巻きの間隔が不ぞろいになり、ところどころ棒から少し浮く")), cp.wrapJitter, 0f, 1f);
                float radiusMm = EditorGUILayout.FloatField(new GUIContent(L.T("棒の半径 (mm)"), L.T("クリックした所から測った値。巻きが棒にめり込む・浮くときに直す")), cp.wrapRadius * 1000f);
                bool valid = (cp.wrapEnd - cp.position).sqrMagnitude > 1e-6f;
                float angle = valid ? CableWrap.GetStartAngle(cp) : 0f;
                float nextAngle = EditorGUILayout.Slider(new GUIContent(L.T("巻き始めの角度 (度)"), L.T("棒のまわりの、どの角度から巻き始めるか")), angle, -180f, 180f);
                if (EditorGUI.EndChangeCheck())
                {
                    session.Edit("Edit Cable Wrap", () =>
                    {
                        cp.wrapEnd = end;
                        cp.wrapTurns = Mathf.Max(turns, 0.25f) * (reverse ? -1f : 1f);
                        cp.wrapJitter = jitter;
                        cp.wrapRadius = Mathf.Clamp(radiusMm, 0f, 2000f) / 1000f;
                        if (valid && !Mathf.Approximately(nextAngle, angle)) CableWrap.SetStartAngle(cp, nextAngle);
                    });
                    session.OnControlPointsChanged();
                }
            }
        }

        // ---------- 3 置き方 ----------

        // 置き方のボタンの下に出す、3 つの違いの説明
        private static string styleSummary;

        private void DrawStyle()
        {
            Header(L.T("3　置き方"));
            using (new EditorGUILayout.HorizontalScope())
            {
                foreach (CablePresets.Preset style in CablePresets.STYLES)
                {
                    // いまの設定がこの置き方と同じなら、押し込んだ見た目にする（どれを選んでいるかが分かるように）
                    bool chosen = StyleMatches(style);
                    if (GUILayout.Toggle(chosen, new GUIContent(style.ShortLabel, L.F("{0}。蛇行・ループ・巻き癖・広がる範囲をまとめて変える", style.Summary)), GUI.skin.button) != chosen)
                    {
                        session.Edit("Apply Cable Preset", () => style.Apply(working.settings));
                        session.RefreshShape();
                    }
                    CableGuiProbe.Mark("style:" + style.id);
                }
                // 引き直しも同じ行に置く（行を減らして、下の「保存」を窓の中に収める）
                string error;
                bool valid = CableShapeInitializer.Validate(working.settings, working.controlPoints, out error);
                using (new EditorGUI.DisabledScope(!valid || runner.IsRunning))
                {
                    if (GUILayout.Button(new GUIContent(L.T("別の形にする"), L.T("乱数の種を変えて、同じ設定で別の形を作る")))) session.Randomize();
                    CableGuiProbe.Mark("randomize");
                }
            }
            if (styleSummary == null)
            {
                var parts = new System.Collections.Generic.List<string>();
                foreach (CablePresets.Preset style in CablePresets.STYLES) parts.Add(L.F("{0}：{1}", style.ShortLabel, style.Summary));
                styleSummary = string.Join(L.T("　"), parts);
            }
            // 説明は詳細だけ（かんたんでは、ボタンに乗せたときに出る）
            if (!detailed) return;
            EditorGUILayout.LabelField(styleSummary, EditorStyles.wordWrappedMiniLabel);
            Field("settings.seed", L.T("乱数の種"), Change.Shape);
            Field("settings.meanderStrength", L.T("蛇行の強さ"), Change.Shape);
            Field("settings.meanderWavelength", L.T("蛇行の細かさ (m)"), Change.Shape);
            Field("settings.loopAmount", L.T("ループの量"), Change.Shape);
            Field("settings.loopRadius", L.T("ループの半径 (m)"), Change.Shape);
            Field("settings.gatherLoops", L.T("ループを 1 か所に巻く"), Change.Shape);
            Field("settings.curlStrength", L.T("巻き癖の強さ"), Change.Shape);
            Field("settings.spreadWidth", L.T("広がる範囲 (m)"), Change.Shape);
        }

        // ---------- 4 物理・衝突 / 5 メッシュ（詳細だけ） ----------

        private void DrawPhysics()
        {
            EditorGUILayout.Space(6f);
            showPhysics = EditorGUILayout.Foldout(showPhysics, L.T("4　物理・衝突"), true, EditorStyles.foldoutHeader);
            if (!showPhysics) return;
            Field("settings.shapeMemory", L.T("形を保つ強さ"), Change.None);
            Field("settings.gravity", L.T("重力 (m/s²)"), Change.None);
            Field("settings.friction", L.T("摩擦"), Change.None);
            Field("settings.damping", L.T("減衰"), Change.None);
            // 衝突の設定は、初期形状の高さにも関わる
            Field("settings.selfCollision", L.T("ケーブル同士の衝突"), Change.Shape);
            Field("settings.environmentCollision", L.T("シーンとの衝突"), Change.Shape);
            if (working.settings.environmentCollision) Field("settings.collisionMask", L.T("衝突レイヤー"), Change.Shape);
            Field("settings.useFloorPlane", L.T("仮の床を使う"), Change.Shape);
            if (working.settings.useFloorPlane) Field("settings.floorHeight", L.T("仮の床の高さ (m)"), Change.Shape);
            Field("settings.substeps", L.T("サブステップ数"), Change.None);
            Field("settings.maxSteps", L.T("最大ステップ数"), Change.None);
        }

        private void DrawMesh()
        {
            EditorGUILayout.Space(6f);
            showMesh = EditorGUILayout.Foldout(showMesh, L.T("5　メッシュ"), true, EditorStyles.foldoutHeader);
            if (!showMesh) return;
            CableSettings s = working.settings;
            if (s.coil)
            {
                // カールのときは、らせんの点の数と線の分割数で形が決まる（間引きは使わない）
                Field("settings.coilStraightLength", L.T("両端のまっすぐな長さ (m)"), Change.Mesh);
                Field("settings.coilPointsPerTurn", L.T("1 巻きの点の数"), Change.Mesh);
                Field("settings.coilRadialSegments", L.T("線の円周の分割数"), Change.Mesh);
            }
            else
            {
                Field("settings.radialSegments", L.T("円周の分割数"), Change.Mesh);
                Field("settings.simplifyTolerance", L.T("間引きの許容ずれ (m)"), Change.Mesh);
                if (s.simplifyTolerance > 0f) Field("settings.maxBendAngle", L.T("折れの上限 (度)"), Change.Mesh);
                Field("settings.meshSampleSpacing", L.T("サンプル間隔 (m)"), Change.Mesh);
                float effective = s.EffectiveMeshSampleSpacing;
                if (Mathf.Abs(effective - s.meshSampleSpacing) > 1e-6f)
                {
                    EditorGUILayout.LabelField(" ", L.F("実際に使う間隔は {0:0.0} mm です（折れの上限を使うため）。", effective * 1000f), EditorStyles.wordWrappedMiniLabel);
                }
            }
            if (s.tripleCord)
            {
                Field("settings.tripleSplitLength", L.T("分かれる長さ (m)"), Change.Mesh);
                Field("settings.tripleJackPitch", L.T("差し込み口の間隔 (m)"), Change.Mesh);
            }
            // キャップは、端子のない端にだけ付く
            if (s.ResolvedConnector(true) == CableConnectorType.None || s.ResolvedConnector(false) == CableConnectorType.None)
            {
                Field("settings.capRings", L.T("端の丸みの段数"), Change.Mesh);
                if (s.capRings > 0) Field("settings.capHeight", L.T("端の丸みの高さ"), Change.Mesh);
            }
            Field("settings.generateLightmapUv", L.T("ライトマップ UV を作る"), Change.None);
        }

        // ---------- 仕上げ ----------

        private void DrawFinish()
        {
            Header(detailed ? L.T("6　仕上げ") : L.T("4　仕上げ"));
            string error;
            bool valid = CableShapeInitializer.Validate(working.settings, working.controlPoints, out error);

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!valid))
                {
                    if (runner.IsRunning)
                    {
                        if (GUILayout.Button(new GUIContent(L.T("止める"), L.T("重力でなじませるのを止める（形は残る）")), GUILayout.Height(28f))) runner.Stop();
                    }
                    else if (GUILayout.Button(new GUIContent(L.T("重力でなじませる"), L.T("今の形から、重力と衝突を計算して、床や机に沿わせる。両端を置いたら、まずこれを押す")), GUILayout.Height(28f)))
                    {
                        session.StartSimulation();
                    }
                    CableGuiProbe.Mark("simulate");
                }
                ModeToggle(new GUIContent(L.T("点をつまんで直す"), L.T("押してから、Scene ビューでケーブルの気になる所をクリックしてつまみ、矢印で動かす。形の一部だけを直したいときに使う")), CableSceneHandles.Mode.Grab, working.HasShape && !runner.IsRunning, GUILayout.Height(28f), GUILayout.Width(132f));
            }
            // 進み具合の行は、空でも場所を取っておく（なじませ始めたときに下の「保存」がずれて、押し間違えないように）
            // 形ができて、まだなじませていないときは、次に押すボタンを書く（押すまで突き抜けの有無も確かでない）
            string status = session.StatusText;
            if (string.IsNullOrEmpty(status) && working.HasShape && !shapeSettled && !runner.IsRunning)
            {
                bool followed = false;
                foreach (CableControlPoint cp in working.controlPoints) followed |= CableFollow.IsValid(cp);
                // 沿わせた区間がずれると思って、押さずに保存する人がいた
                List<GameObject> offered = session.CurrentOffers();
                status = offered.Count > 0
                    ? L.F("先に、下の「{0}にケーブル用の Collider を付ける」を押してください（このままなじませると、すり抜けて落ちます）", CableEditSession.OfferNames(offered))
                    : followed
                    ? L.T("次は「重力でなじませる」を押してください（物理演算で自然な形にします。沿わせた区間は動きません）")
                    : CableFasten.Any(working.controlPoints)
                        ? L.T("次は「重力でなじませる」を押してください（物理演算で自然な形にします。留めた所は動かず、留めた間が重さで少し緩みます）")
                        : L.T("次は「重力でなじませる」を押してください（物理演算で自然な形にします）");
            }
            EditorGUILayout.LabelField(string.IsNullOrEmpty(status) ? " " : status, EditorStyles.wordWrappedMiniLabel);
            if (handles.mode == CableSceneHandles.Mode.Grab) DrawGrabTools();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(!working.HasShape || handles.mode != CableSceneHandles.Mode.None))
                {
                    bool hide = GUILayout.Toggle(handles.hideOverlay, new GUIContent(L.T("点を隠して仕上がりを見る"), L.T("Scene ビューの点・名札・ハンドルを消して、ケーブルと留め具の仕上がりだけを見る。もう一度押すか、何かを置き始めると戻る")), EditorStyles.miniButton);
                    if (hide != handles.hideOverlay)
                    {
                        handles.hideOverlay = hide;
                        SceneView.RepaintAll();
                    }
                }
                CableGuiProbe.Mark("hideOverlay");
            }

            if (detailed)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!valid || runner.IsRunning))
                    {
                        if (GUILayout.Button(new GUIContent(L.T("形を作り直す"), L.T("初期形状を作り直す（重力でなじませる前の形になる）")))) session.Generate(true);
                        using (new EditorGUI.DisabledScope(!working.HasShape))
                        {
                            if (GUILayout.Button(new GUIContent(L.T("初期形状に戻す"), L.T("重力でなじませる前・つまむ前の形に戻す")))) session.ResetShape();
                        }
                    }
                }
                autoGenerate = EditorGUILayout.ToggleLeft(
                    new GUIContent(L.T("設定や点を変えたら、自動で形を作り直す"), L.T("OFF にすると「形を作り直す」を押すまで形を作り直さない")), autoGenerate);
            }

            EditorGUILayout.Space(4f);
            bakeName = EditorGUILayout.TextField(new GUIContent(L.T("名前"), L.T("アセットとオブジェクトの名前。同じ名前があれば連番を付ける")), bakeName);
            // 新しく保存するとき、同じ名前があれば、付く名前を先に出す（今あるケーブルを上書きするのかと心配になるため）
            if (editingAsset == null) DrawBakeNameNote();
            if (detailed) DrawBakeFolder();

            using (new EditorGUI.DisabledScope(!working.HasShape || runner.IsRunning))
            {
                if (editingAsset != null && editingObject != null)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(new GUIContent(L.T("上書き保存"), L.T("再編集中のケーブルを今の形で更新する")), GUILayout.Height(30f))) session.BakeUpdate();
                        if (GUILayout.Button(new GUIContent(L.T("別名で保存"), L.T("元のケーブルは残して、新しいケーブルとして保存する")), GUILayout.Height(30f), GUILayout.Width(100f))) session.BakeNew();
                    }
                }
                else if (GUILayout.Button(new GUIContent(L.T("保存"), L.T("今の形をメッシュにして、シーンに置く")), GUILayout.Height(30f)))
                {
                    session.BakeNew();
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
            EditorGUILayout.LabelField(" ", L.F("同じ名前のケーブルがあるので、「{0}」として保存します（今あるケーブルは変わりません）。", finalName.Replace(' ', '\u00A0')), EditorStyles.wordWrappedMiniLabel);
        }

        private void DrawBakeFolder()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                bakeFolder = EditorGUILayout.TextField(new GUIContent(L.T("保存先フォルダ")), bakeFolder);
                if (GUILayout.Button("…", GUILayout.Width(26f)))
                {
                    string picked = EditorUtility.OpenFolderPanel(L.T("保存先フォルダ"), bakeFolder, "");
                    if (!string.IsNullOrEmpty(picked))
                    {
                        string dataPath = Application.dataPath.Replace('\\', '/');
                        picked = picked.Replace('\\', '/');
                        if (picked.StartsWith(dataPath)) bakeFolder = "Assets" + picked.Substring(dataPath.Length);
                        else session.ShowMessage(L.T("保存先はこのプロジェクトの Assets フォルダの中から選んでください。"), MessageType.Warning);
                    }
                    GUIUtility.ExitGUI();
                }
            }
        }

        private void DrawGrabTools()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                handles.grabRadius = EditorGUILayout.Slider(new GUIContent(L.T("動かす範囲 (m)"), L.T("つまんだ点と一緒に動く、ケーブルに沿った長さ")), handles.grabRadius, 0.02f, 1f);
                int g = handles.grabbedParticle;
                bool valid = working.HasShape && g >= 0 && g < working.positions.Length;
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!valid || (working.anchorPinned != null && working.anchorPinned[Mathf.Clamp(g, 0, working.anchorPinned.Length - 1)])))
                    {
                        bool pinned = valid && working.userPinned != null && working.userPinned[g];
                        if (GUILayout.Button(pinned ? L.T("つまんだ点の固定を解除") : L.T("つまんだ点を固定")))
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
                    if (GUILayout.Button(L.T("固定をすべて解除")))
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
            // 頂点とポリゴンの数は詳細だけ（全長は「たるみ」の下にも出ている）
            if (!working.HasShape || !detailed) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                float actual = CableMath.PolylineLength(working.positions, working.positions.Length);
                EditorGUILayout.LabelField(L.F("頂点 {0:N0}　ポリゴン {1:N0}　全長 {2:0.00} m", stats.vertexCount, stats.triangleCount, actual), EditorStyles.miniLabel);
                if (detailed)
                {
                    EditorGUILayout.LabelField(L.F("粒子 {0:N0}　設定の全長 {1:0.000} m　最低限必要な長さ {2:0.000} m", working.positions.Length, working.settings.cableLength, CableShapeInitializer.RequiredLength(working.controlPoints, working.settings)), EditorStyles.miniLabel);
                }
            }
        }

        // ---------- メッセージ（スクロールの外。いつも見える） ----------

        /// <summary>区間の行に、長さの欄が出るか（30 cm 以上の区間）</summary>
        private static bool RunLengthShown(List<CableControlPoint> cps, CableFasten.Section section)
        {
            return Vector3.Distance(cps[section.runStart].position, cps[section.end].position) >= 0.3f;
        }

        private void DrawMessages()
        {
            string error;
            // Collider の無い物をクリックしたときは、ケーブル用の Collider を付けるボタンをその場に置く。
            // お知らせの上に置く（お知らせが長いと、下に置いたボタンがウィンドウの外へ切れて、見つけられなかった）
            List<GameObject> offers = session.CurrentOffers();
            if (offers.Count > 0)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent(L.F("{0}にケーブル用の Collider を付ける", CableEditSession.OfferNames(offers)),
                            L.T("この物の子に「Cable Collider」を作り、同じ形の Mesh Collider を付ける。この物そのものは変えない。タグが EditorOnly なので、アップロードしたワールドには入らない。Ctrl+Z で戻せる")), GUILayout.Height(24f)))
                    {
                        session.AddOfferedColliders();
                        GUIUtility.ExitGUI();
                    }
                    CableGuiProbe.Mark("addCableCollider");
                }
            }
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
                    ModeToggle(new GUIContent(handles.mode == CableSceneHandles.Mode.AddPoint ? L.T("中間点の追加を終える") : L.T("中間点を足す"),
                            L.T("押してから、Scene ビューで、赤い印の外側（突き抜けている物の外。手前や上）をクリックする")),
                        CableSceneHandles.Mode.AddPoint, true);
                    CableGuiProbe.Mark("penetrationAddPoint");
                }
            }
        }
    }
}
#endif
