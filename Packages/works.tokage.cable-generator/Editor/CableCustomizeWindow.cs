#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 自分で用意するもの（機材の差し込み口、登録した端子）を作る・直すウィンドウ。
    /// ケーブルを作るのに必ず要るものではないので、ケーブル生成ウィンドウとは分けてある。
    /// </summary>
    public class CableCustomizeWindow : EditorWindow
    {
        public const string MENU_PATH = "Tools/TokageWorks/Ports and Custom Connectors";
        private const string PREF_TAB = "TokageWorks.CableCustomize.Tab";
        private const string PREF_TAG = "TokageWorks.CableCustomize.Tag";
        private const string NO_TAG = "決めない";

        private static readonly string[] TABS = { "差し込み口（つなぐ先）", "登録した端子" };
        private static readonly Color PORT_COLOR = new Color(0.3f, 0.85f, 1f, 1f);
        private static readonly Color PORT_FILL = new Color(0.3f, 0.85f, 1f, 0.18f);
        private static readonly Color UP_COLOR = new Color(1f, 0.85f, 0.2f, 1f);

        private int tab;
        private Vector2 scroll;
        private string message;
        private MessageType messageType;

        // ---- 差し込み口 ----
        private List<Transform> ports = new List<Transform>();
        private bool portsDirty = true;
        private Transform selectedPort;
        private bool placing;
        // 新しく作る差し込み口の「合う端子」（[ ] の中の名前。空なら決めない）
        private string newTag = string.Empty;
        private string[] tagNames;
        private string[] tagChoices;
        // マウスの下の面（置く所の見本）
        private bool hoverValid;
        private Vector3 hoverPoint;
        private Vector3 hoverNormal;
        private Transform hoverOwner;

        // ---- 登録した端子 ----
        private List<CableConnectorDefinition> definitions = new List<CableConnectorDefinition>();
        private bool definitionsDirty = true;
        private CableConnectorDefinition selectedDefinition;
        private Editor definitionEditor;

        [MenuItem(MENU_PATH, false, 120)]
        public static void Open()
        {
            var window = GetWindow<CableCustomizeWindow>();
            window.titleContent = new GUIContent("Ports and Custom Connectors");
            window.minSize = new Vector2(360f, 420f);
            window.Show();
        }

        /// <summary>登録した端子のタブを開く（ケーブル生成ウィンドウの「端子の定義」の欄から）</summary>
        public static void OpenConnectors(CableConnectorDefinition select = null)
        {
            Open();
            var window = GetWindow<CableCustomizeWindow>();
            window.SetTab(1);
            if (select != null) window.selectedDefinition = select;
        }

        /// <summary>差し込み口を置いている最中か（ケーブル生成ウィンドウが、同じクリックで端を置かないようにするため）</summary>
        public static bool IsPlacing { get; private set; }

        private void OnEnable()
        {
            tab = Mathf.Clamp(EditorPrefs.GetInt(PREF_TAB, 0), 0, TABS.Length - 1);
            newTag = EditorPrefs.GetString(PREF_TAG, string.Empty);
            tagNames = CablePort.TagNames();
            tagChoices = new string[tagNames.Length + 1];
            tagChoices[0] = NO_TAG;
            tagNames.CopyTo(tagChoices, 1);
            SceneView.duringSceneGui += OnSceneGUI;
            EditorApplication.hierarchyChanged += MarkPortsDirty;
            EditorApplication.projectChanged += MarkDefinitionsDirty;
            Undo.undoRedoPerformed += MarkPortsDirty;
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= OnSceneGUI;
            EditorApplication.hierarchyChanged -= MarkPortsDirty;
            EditorApplication.projectChanged -= MarkDefinitionsDirty;
            Undo.undoRedoPerformed -= MarkPortsDirty;
            SetPlacing(false);
            if (definitionEditor != null) DestroyImmediate(definitionEditor);
            SceneView.RepaintAll();
        }

        private void MarkPortsDirty()
        {
            portsDirty = true;
            Repaint();
        }

        private void MarkDefinitionsDirty()
        {
            definitionsDirty = true;
            Repaint();
        }

        private void SetTab(int value)
        {
            if (tab == value) return;
            tab = value;
            EditorPrefs.SetInt(PREF_TAB, tab);
            if (tab != 0) SetPlacing(false);
            ShowMessage(null, MessageType.None);
            SceneView.RepaintAll();
        }

        private void SetPlacing(bool value)
        {
            placing = value;
            IsPlacing = value;
            hoverValid = false;
            SceneView.RepaintAll();
        }

        private void ShowMessage(string text, MessageType type)
        {
            message = text;
            messageType = type;
            Repaint();
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(4f);
            int picked = GUILayout.Toolbar(tab, TABS, GUILayout.Height(24f));
            CableGuiProbe.Mark("customize:tabs");
            if (picked != tab) SetTab(picked);
            EditorGUILayout.Space(4f);

            if (tab == 0) DrawPorts();
            else DrawConnectors();

            if (!string.IsNullOrEmpty(message))
            {
                EditorGUILayout.Space(2f);
                EditorGUILayout.HelpBox(message, messageType);
            }
        }

        // =====================================================================
        // 差し込み口
        // =====================================================================

        private void RefreshPorts()
        {
            ports = CablePort.FindInScene();
            if (selectedPort != null && !ports.Contains(selectedPort)) selectedPort = null;
            portsDirty = false;
        }

        private void DrawPorts()
        {
            if (portsDirty) RefreshPorts();

            EditorGUILayout.LabelField(
                "機材の差し込み口に目印（空のオブジェクト）を置いておくと、ケーブルの端を置くときに、クリックでそこへつながります。" +
                "目印が無くてもケーブルは作れます。", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space(4f);

            // 作る
            int tagIndex = Mathf.Max(System.Array.IndexOf(tagNames, newTag), -1) + 1;
            int tagPicked = EditorGUILayout.Popup(new GUIContent("合う端子",
                "これから作る差し込み口に合う端子。決めておくと、違う端子のケーブルをつないだときに知らせる。名前の [ ] に入る。あとから変えられる"), tagIndex, tagChoices);
            CableGuiProbe.Mark("customize:newTag");
            if (tagPicked != tagIndex)
            {
                newTag = tagPicked > 0 ? tagNames[tagPicked - 1] : string.Empty;
                EditorPrefs.SetString(PREF_TAG, newTag);
            }

            Color old = GUI.backgroundColor;
            if (placing) GUI.backgroundColor = new Color(0.55f, 0.85f, 1f);
            if (GUILayout.Button(placing ? "作るのを終える" : "Scene でクリックして作る", GUILayout.Height(30f)))
            {
                SetPlacing(!placing);
                ShowMessage(null, MessageType.None);
                if (placing && SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.Focus();
                GUIUtility.ExitGUI();
            }
            GUI.backgroundColor = old;
            CableGuiProbe.Mark("customize:place");
            if (placing)
            {
                EditorGUILayout.LabelField("Scene ビューで、機材の差し込み口の所をクリックします。続けていくつでも作れます。Esc か上のボタンで終わります。",
                    EditorStyles.wordWrappedMiniLabel);
            }

            // 一覧
            EditorGUILayout.Space(8f);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"シーンの差し込み口（{ports.Count}）", EditorStyles.boldLabel);
                CableGuiProbe.Mark("customize:portList");
                if (GUILayout.Button(new GUIContent("更新", "一覧を作り直す"), EditorStyles.miniButton, GUILayout.Width(44f)))
                {
                    MarkPortsDirty();
                    GUIUtility.ExitGUI();
                }
            }
            if (ports.Count == 0)
            {
                EditorGUILayout.LabelField("まだありません。名前が Port で始まる空のオブジェクトが、ここに出ます。", EditorStyles.wordWrappedMiniLabel);
            }

            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (Transform port in ports)
            {
                if (port == null) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool selected = selectedPort == port;
                    string owner = port.parent != null ? port.parent.name + " の " : string.Empty;
                    if (GUILayout.Toggle(selected, new GUIContent(owner + CablePort.BaseName(port.name), CableAutoRouter.GetPath(port)), EditorStyles.miniButton) && !selected)
                    {
                        SelectPort(port, true);
                    }
                    string label;
                    GUILayout.Label(CablePort.TryExpected(port, null, out label) ? label : "―", EditorStyles.miniLabel, GUILayout.Width(96f));
                }
            }
            EditorGUILayout.EndScrollView();

            if (selectedPort != null) DrawSelectedPort();
        }

        private void SelectPort(Transform port, bool frame)
        {
            selectedPort = port;
            Selection.activeGameObject = port.gameObject;
            EditorGUIUtility.PingObject(port.gameObject);
            ShowMessage(null, MessageType.None);
            if (frame && SceneView.lastActiveSceneView != null)
            {
                SceneView view = SceneView.lastActiveSceneView;
                // 口の向きが見える大きさまで寄る（空のオブジェクトなので、Frame Selected では寄りすぎる）
                view.LookAt(port.position, view.rotation, Mathf.Min(view.size, 0.6f));
            }
            SceneView.RepaintAll();
        }

        private void DrawSelectedPort()
        {
            Transform port = selectedPort;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                bool nameFixed = CablePort.IsNameFixed(port);
                string path = CableAutoRouter.GetPath(port);
                int users = CablePort.CablesUsing(path).Count;

                using (new EditorGUI.DisabledScope(nameFixed))
                {
                    string baseName = CablePort.BaseName(port.name);
                    string typed = EditorGUILayout.DelayedTextField(new GUIContent("名前", "何の口か分かる名前（例：Port_Power）。Port で始める"), baseName);
                    CableGuiProbe.Mark("customize:name");
                    if (typed != baseName && typed.Trim().Length > 0)
                    {
                        typed = typed.Replace("[", "(").Replace("]", ")").Trim();
                        string note = null;
                        if (!typed.StartsWith(CablePort.NAME, System.StringComparison.Ordinal))
                        {
                            typed = CablePort.NAME + "_" + typed;
                            note = $"名前の頭に「{CablePort.NAME}_」を付けました（この一覧は、名前が Port で始まるものを出します）。";
                        }
                        string tag = CablePort.TagText(port.name);
                        int rewritten = CablePort.Rename(port, tag.Length > 0 ? typed + " [" + tag + "]" : typed);
                        ShowRenamed(port, rewritten, note);
                        MarkPortsDirty();
                        GUIUtility.ExitGUI();
                    }

                    // 手で書いた [ ]（「RCA, フォーン」など）は、一覧に無いのでそのまま見せる
                    string current = CablePort.TagText(port.name);
                    int index = System.Array.IndexOf(tagNames, current) + 1;
                    bool handWritten = current.Length > 0 && index == 0;
                    string[] choices = tagChoices;
                    if (handWritten)
                    {
                        choices = new string[tagChoices.Length + 1];
                        tagChoices.CopyTo(choices, 0);
                        choices[choices.Length - 1] = current;
                        index = choices.Length - 1;
                    }
                    int pickedTag = EditorGUILayout.Popup(new GUIContent("合う端子", "違う端子のケーブルをつないだときに知らせる。名前の [ ] に入る"), index, choices);
                    CableGuiProbe.Mark("customize:tag");
                    if (pickedTag != index)
                    {
                        int rewritten = CablePort.SetExpected(port, pickedTag == 0 ? null : choices[pickedTag]);
                        ShowRenamed(port, rewritten, null);
                        MarkPortsDirty();
                        GUIUtility.ExitGUI();
                    }
                }
                if (nameFixed)
                {
                    EditorGUILayout.LabelField("同梱の小物の差し込み口です。名前と合う端子（電源プラグ）は変えられません。", EditorStyles.wordWrappedMiniLabel);
                }
                EditorGUILayout.LabelField("使っているケーブル", users > 0 ? $"{users} 本" : "なし");
                EditorGUILayout.LabelField("Scene ビューの黄色い輪を回すと、端子の上の向きを変えられます（HDMI や USB など、上下のある端子のとき）。位置は、ふつうの移動ツールで動かせます。",
                    EditorStyles.wordWrappedMiniLabel);
            }
        }

        private void ShowRenamed(Transform port, int rewritten, string note)
        {
            string text = $"名前を「{port.name}」にしました。";
            if (rewritten > 0) text += $"このつなぐ先を使っているケーブル {rewritten} 本の記録も書き換えました。";
            if (note != null) text += note;
            ShowMessage(text, MessageType.Info);
        }

        // ---- Scene ビュー ----

        private void OnSceneGUI(SceneView view)
        {
            if (tab != 0) return;
            DrawPortMarks();
            if (selectedPort != null) DrawUpHandle(selectedPort);
            if (placing) HandlePlacing(view);
        }

        /// <summary>シーンの差し込み口に丸を描く（どこにあるかを見せる）</summary>
        private void DrawPortMarks()
        {
            if (Event.current.type != EventType.Repaint) return;
            foreach (Transform port in ports)
            {
                if (port == null) continue;
                bool selected = port == selectedPort;
                Handles.color = selected ? UP_COLOR : PORT_COLOR;
                Handles.DrawWireDisc(port.position, port.forward, CableSceneHandles.TERMINAL_SNAP_DISTANCE, selected ? 3f : 2f);
                if (selected)
                {
                    // 端子の上（+Y）
                    Handles.DrawLine(port.position, port.position + port.up * CableSceneHandles.TERMINAL_SNAP_DISTANCE * 1.6f, 3f);
                    Handles.Label(port.position + port.up * CableSceneHandles.TERMINAL_SNAP_DISTANCE * 1.9f, "上");
                }
            }
        }

        /// <summary>選んだ差し込み口の、端子の上の向きを回す輪（ケーブルの出る向きを軸に回す）</summary>
        private static void DrawUpHandle(Transform port)
        {
            float size = Mathf.Max(HandleUtility.GetHandleSize(port.position) * 0.9f, CableSceneHandles.TERMINAL_SNAP_DISTANCE * 1.5f);
            Handles.color = UP_COLOR;
            EditorGUI.BeginChangeCheck();
            Quaternion rotated = Handles.Disc(port.rotation, port.position, port.forward, size, false, 15f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(port, "Rotate Cable Port");
                port.rotation = rotated;
            }
        }

        private void HandlePlacing(SceneView view)
        {
            Event e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (e.GetTypeForControl(id))
            {
                case EventType.Layout:
                    HandleUtility.AddDefaultControl(id);
                    break;
                case EventType.MouseMove:
                case EventType.MouseDrag:
                    UpdateHover(e.mousePosition);
                    view.Repaint();
                    break;
                case EventType.KeyDown:
                    if (e.keyCode == KeyCode.Escape)
                    {
                        SetPlacing(false);
                        Repaint();
                        e.Use();
                    }
                    break;
                case EventType.MouseDown:
                    // Alt は視点の操作、右と中のボタンも視点の操作
                    if (e.button != 0 || e.alt) break;
                    UpdateHover(e.mousePosition);
                    if (!hoverValid)
                    {
                        ShowMessage("ここには何もありません。機材の面をクリックしてください。", MessageType.Warning);
                    }
                    else
                    {
                        Transform port = PlaceAt(hoverOwner, hoverPoint, hoverNormal, view.camera != null ? view.camera.transform.forward : Vector3.forward);
                        ShowMessage($"「{hoverOwner.name}」に「{port.name}」を作りました。ケーブルの端を置くときに、この近くをクリックするとつながります。", MessageType.Info);
                    }
                    e.Use();
                    break;
                case EventType.Repaint:
                    if (hoverValid) DrawHover();
                    break;
            }
        }

        private void UpdateHover(Vector2 mousePosition)
        {
            GameObject target;
            hoverValid = CableSceneHandles.TryPickSurface(mousePosition, out target, out hoverPoint, out hoverNormal);
            hoverOwner = hoverValid ? target.transform : null;
        }

        private void DrawHover()
        {
            Quaternion rotation = CablePort.Orientation(hoverNormal, SceneView.currentDrawingSceneView != null
                ? SceneView.currentDrawingSceneView.camera.transform.forward : (Vector3?)null);
            float r = CableSceneHandles.TERMINAL_SNAP_DISTANCE;
            Handles.color = PORT_FILL;
            Handles.DrawSolidDisc(hoverPoint, hoverNormal, r);
            Handles.color = PORT_COLOR;
            Handles.DrawWireDisc(hoverPoint, hoverNormal, r, 2f);
            // ケーブルの出る向きと、端子の上
            Handles.DrawLine(hoverPoint, hoverPoint + hoverNormal * r * 2f, 2f);
            Handles.color = UP_COLOR;
            Handles.DrawLine(hoverPoint, hoverPoint + rotation * Vector3.up * r * 1.6f, 3f);
            Handles.Label(hoverPoint + hoverNormal * r * 2.2f, hoverOwner != null ? $"{hoverOwner.name} に作る" : string.Empty);
        }

        /// <summary>
        /// owner（クリックした Collider の持ち主）の子に、差し込み口を作って選ぶ。viewForward は Scene ビューのカメラの向き
        /// （上を向いた面で、端子の上を「見て奥」にするため）
        /// </summary>
        public Transform PlaceAt(Transform owner, Vector3 point, Vector3 normal, Vector3 viewForward)
        {
            Transform port = CablePort.Create(owner, point, normal, CablePort.TypeOfTag(newTag), viewForward);
            RefreshPorts();
            selectedPort = port;
            Selection.activeGameObject = port.gameObject;
            Repaint();
            return port;
        }

        // =====================================================================
        // 登録した端子
        // =====================================================================

        /// <summary>プロジェクトにある端子の定義（名前の順）</summary>
        public static List<CableConnectorDefinition> FindDefinitions()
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

        /// <summary>端子の定義を path に作る（同じ名前があれば、重ならない名前にする）</summary>
        public static CableConnectorDefinition CreateDefinition(string path)
        {
            var definition = CreateInstance<CableConnectorDefinition>();
            AssetDatabase.CreateAsset(definition, AssetDatabase.GenerateUniqueAssetPath(path));
            AssetDatabase.SaveAssets();
            return definition;
        }

        private void DrawConnectors()
        {
            if (definitionsDirty)
            {
                definitions = FindDefinitions();
                if (selectedDefinition != null && !definitions.Contains(selectedDefinition)) selectedDefinition = null;
                definitionsDirty = false;
            }

            EditorGUILayout.LabelField(
                "自分で用意したメッシュを、ケーブルの端子として使えます。ここで登録したものは、ケーブル生成ウィンドウの「端子」で「登録した端子」を選び、" +
                "すぐ下の「端子の定義」に入れて使います。", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space(4f);

            if (GUILayout.Button("＋ 新しい端子を登録する", GUILayout.Height(30f)))
            {
                string path = EditorUtility.SaveFilePanelInProject("端子の定義を保存する", "CableConnector", "asset", "端子の定義を置く場所と名前を決めます。");
                if (!string.IsNullOrEmpty(path))
                {
                    selectedDefinition = CreateDefinition(path);
                    definitionsDirty = true;
                    EditorGUIUtility.PingObject(selectedDefinition);
                    ShowMessage("定義を作りました。下の「メッシュ」に端子のメッシュを入れ、プレビューを見ながら向きと位置を合わせます。", MessageType.Info);
                }
                GUIUtility.ExitGUI();
            }
            CableGuiProbe.Mark("customize:newConnector");

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField($"プロジェクトの登録した端子（{definitions.Count}）", EditorStyles.boldLabel);
            if (definitions.Count == 0)
            {
                EditorGUILayout.LabelField("まだありません。", EditorStyles.wordWrappedMiniLabel);
            }
            foreach (CableConnectorDefinition definition in definitions)
            {
                if (definition == null) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool selected = selectedDefinition == definition;
                    string note = definition.IsUsable ? string.Empty : "（メッシュが入っていない）";
                    if (GUILayout.Toggle(selected, new GUIContent(definition.Label + note, AssetDatabase.GetAssetPath(definition)), EditorStyles.miniButtonLeft) && !selected)
                    {
                        selectedDefinition = definition;
                        ShowMessage(null, MessageType.None);
                    }
                    if (GUILayout.Button(new GUIContent("場所", "Project ウィンドウで、このアセットを示す"), EditorStyles.miniButtonRight, GUILayout.Width(44f)))
                    {
                        EditorGUIUtility.PingObject(definition);
                    }
                }
            }

            if (selectedDefinition == null) return;
            EditorGUILayout.Space(6f);
            Editor.CreateCachedEditor(selectedDefinition, null, ref definitionEditor);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(selectedDefinition.Label, EditorStyles.boldLabel);
                definitionEditor.OnInspectorGUI();
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
#endif
