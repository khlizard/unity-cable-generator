#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 自分で用意するもの（機材のつなぐ先、登録した端子）を作る・直すウィンドウ。
    /// ケーブルを作るのに必ず要るものではないので、ケーブル生成ウィンドウとは分けてある。
    /// </summary>
    public class CableCustomizeWindow : EditorWindow
    {
        public const string MENU_PATH = "Tools/TokageWorks/Ports and Custom Connectors";
        private const string PREF_TAB = "TokageWorks.CableCustomize.Tab";
        private const string PREF_TAG = "TokageWorks.CableCustomize.Tag";
        private const string NO_TAG = "決めない";

        private static readonly string[] TABS = { L.N("つなぐ先（差し込み口）"), L.N("登録した端子"), L.N("ケーブル用の Collider") };
        private static readonly Color PORT_COLOR = new Color(0.3f, 0.85f, 1f, 1f);
        private static readonly Color PORT_FILL = new Color(0.3f, 0.85f, 1f, 0.18f);
        private static readonly Color UP_COLOR = new Color(1f, 0.85f, 0.2f, 1f);

        private int tab;
        private Vector2 portScroll;
        private Vector2 connectorScroll;
        private string message;
        private MessageType messageType;

        // ---- 差し込み口 ----
        private List<Transform> ports = new List<Transform>();
        private bool portsDirty = true;
        private Transform selectedPort;
        private bool placing;
        // 新しく作るつなぐ先の「合う端子」（[ ] の中の名前。空なら決めない）
        private string newTag = string.Empty;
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
            // タブに収まるよう、題は短くする（メニューの名前は Ports and Custom Connectors）
            window.titleContent = new GUIContent("Ports & Connectors");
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
            window.Repaint();
        }

        /// <summary>つなぐ先を置いている最中か（ケーブル生成ウィンドウが、同じクリックで端を置かないようにするため）</summary>
        public static bool IsPlacing { get; private set; }

        private void OnEnable()
        {
            tab = Mathf.Clamp(EditorPrefs.GetInt(PREF_TAB, 0), 0, TABS.Length - 1);
            newTag = EditorPrefs.GetString(PREF_TAG, string.Empty);
            SceneView.duringSceneGui += OnSceneGUI;
            EditorApplication.hierarchyChanged += MarkPortsDirty;
            EditorApplication.projectChanged += MarkDefinitionsDirty;
            Undo.undoRedoPerformed += MarkPortsDirty;
            Selection.selectionChanged += OnSelectionChanged;
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= OnSceneGUI;
            EditorApplication.hierarchyChanged -= MarkPortsDirty;
            EditorApplication.projectChanged -= MarkDefinitionsDirty;
            Undo.undoRedoPerformed -= MarkPortsDirty;
            Selection.selectionChanged -= OnSelectionChanged;
            SetPlacing(false);
            if (definitionEditor != null) DestroyImmediate(definitionEditor);
            SceneView.RepaintAll();
        }

        private void MarkPortsDirty()
        {
            portsDirty = true;
            Repaint();
        }

        /// <summary>Hierarchy や Scene でつなぐ先を選んだら、一覧でも選ぶ（ほかの物を選んでも、一覧の選択は残す）</summary>
        private void OnSelectionChanged()
        {
            // 「ケーブル用の Collider」は、選んでいる物の数を出している
            if (tab == 2) Repaint();
            Transform active = Selection.activeTransform;
            if (active == null || active == selectedPort || !CablePort.IsPort(active)) return;
            if (portsDirty || !ports.Contains(active)) RefreshPorts();
            if (!ports.Contains(active)) return;
            selectedPort = active;
            Repaint();
            SceneView.RepaintAll();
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
            // ケーブル生成ウィンドウに「つなぐ先を作っている最中」の知らせを出す・消す
            foreach (CableGeneratorWindow window in Resources.FindObjectsOfTypeAll<CableGeneratorWindow>()) window.Repaint();
        }

        private void ShowMessage(string text, MessageType type)
        {
            mismatchNotice = false;
            message = text;
            messageType = type;
            Repaint();
        }

        private static void Header(string title)
        {
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        }

        private void OnGUI()
        {
            // 欄の幅は、ケーブル生成ウィンドウと同じにする
            EditorGUIUtility.wideMode = true;
            EditorGUIUtility.labelWidth = 132f;
            EditorGUILayout.Space(4f);
            int picked = GUILayout.Toolbar(tab, L.Each(TABS), GUILayout.Height(24f));
            CableGuiProbe.Mark("customize:tabs");
            if (picked != tab) SetTab(picked);
            EditorGUILayout.Space(4f);

            if (tab == 0) DrawPorts();
            else if (tab == 1) DrawConnectors();
            else DrawColliders();

            if (!string.IsNullOrEmpty(message))
            {
                EditorGUILayout.Space(2f);
                EditorGUILayout.HelpBox(message, messageType);
            }
        }

        // =====================================================================
        // ケーブル用の Collider
        // =====================================================================

        private Vector2 colliderScroll;

        private void DrawColliders()
        {
            EditorGUILayout.LabelField(
                L.F("ケーブルを置けるのも、ケーブルが乗るのも、Collider のある物だけです。Collider を付けていない机や機材には、ここでケーブル用の Collider を付けます。物そのものは変えず、子に「{0}」（同じ形の Mesh Collider）を作ります。タグが EditorOnly なのでアップロードしたワールドには入らず、レイヤーが Walkthrough なのでプレイヤーは乗り上げません。", CableProxyCollider.NAME), EditorStyles.wordWrappedMiniLabel);

            Header(L.T("選んだ物に付ける・外す"));
            GameObject[] selected = Selection.gameObjects;
            int meshes = 0, attached = 0;
            foreach (GameObject go in selected)
            {
                foreach (MeshFilter filter in go.GetComponentsInChildren<MeshFilter>())
                {
                    if (filter.sharedMesh == null || CableProxyCollider.IsProxy(filter.gameObject)) continue;
                    meshes++;
                    if (CableProxyCollider.FindProxy(filter.gameObject) != null) attached++;
                }
            }
            EditorGUILayout.LabelField(selected.Length == 0
                ? L.T("ヒエラルキーか Scene ビューで、机や機材を選んでください（親を選ぶと、子のメッシュにもまとめて付きます）。")
                : L.F("選んでいる物：{0} 個（メッシュ {1} 個、うち {2} 個に付いています）", selected.Length, meshes, attached), EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(meshes == 0))
                {
                    if (GUILayout.Button(new GUIContent(L.T("ケーブル用の Collider を付ける"), L.T("選んでいる物と、その子のメッシュに付ける。すでに Collider のあるメッシュと、ケーブルには付けない")), GUILayout.Height(24f)))
                    {
                        int added = 0;
                        foreach (GameObject go in selected) added += CableProxyCollider.Add(go, CableSettings.DEFAULT_COLLISION_MASK);
                        ShowMessage(added > 0 ? L.F("ケーブル用の Collider を {0} 個付けました。", added) : L.T("付ける所がありませんでした（すでに Collider があるか、メッシュがありません）。"), MessageType.Info);
                    }
                    CableGuiProbe.Mark("customize:addCollider");
                }
                using (new EditorGUI.DisabledScope(attached == 0))
                {
                    if (GUILayout.Button(new GUIContent(L.T("外す"), L.T("選んでいる物と、その子に付いているケーブル用の Collider を外す")), GUILayout.Height(24f), GUILayout.Width(60f)))
                    {
                        int removed = 0;
                        foreach (GameObject go in selected) removed += CableProxyCollider.Remove(go);
                        ShowMessage(L.F("ケーブル用の Collider を {0} 個外しました。", removed), MessageType.Info);
                    }
                    CableGuiProbe.Mark("customize:removeCollider");
                }
            }

            List<GameObject> proxies = CableProxyCollider.FindAll();
            Header(L.F("シーンのケーブル用の Collider（{0}）", proxies.Count));
            if (proxies.Count == 0)
            {
                EditorGUILayout.LabelField(L.T("まだありません。"), EditorStyles.miniLabel);
                return;
            }
            colliderScroll = EditorGUILayout.BeginScrollView(colliderScroll);
            foreach (GameObject proxy in proxies)
            {
                Transform owner = proxy.transform.parent;
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent(owner != null ? CablePenetrationCheck.DisplayName(owner) : proxy.name, L.T("ヒエラルキーで、この物を選ぶ")), EditorStyles.miniButton))
                    {
                        Selection.activeGameObject = owner != null ? owner.gameObject : proxy;
                        EditorGUIUtility.PingObject(Selection.activeGameObject);
                    }
                    if (GUILayout.Button(new GUIContent("×", L.T("このケーブル用の Collider を外す")), GUILayout.Width(22f)))
                    {
                        Undo.DestroyObjectImmediate(proxy);
                        Physics.SyncTransforms();
                        GUIUtility.ExitGUI();
                    }
                }
            }
            EditorGUILayout.EndScrollView();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent(L.T("すべて外す"), L.T("シーンにあるケーブル用の Collider を、すべて外す")), GUILayout.Width(90f)) &&
                    EditorUtility.DisplayDialog(L.T("ケーブル用の Collider をすべて外す"), L.F("シーンにあるケーブル用の Collider（{0} 個）を、すべて外します。", proxies.Count), L.T("外す"), L.T("やめる")))
                {
                    foreach (GameObject proxy in proxies) Undo.DestroyObjectImmediate(proxy);
                    Physics.SyncTransforms();
                    GUIUtility.ExitGUI();
                }
            }
        }

        // =====================================================================
        // つなぐ先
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
                L.T("機材の差し込み口に「つなぐ先」を作っておくと、ケーブルの端を置くときにクリックでつながり、機材を動かしたあとも合わせ直せます。" +
                "つなぐ先が無くても、ケーブルは作れます。"), EditorStyles.wordWrappedMiniLabel);

            // 作る
            Header(L.T("新しく作る"));
            string pickedNew;
            bool newPicked = TagDropdown("new", new GUIContent(L.T("合う端子"),
                L.T("これから作るつなぐ先に挿す端子。決めておくと、違う端子のケーブルをつないだときに知らせる。決めなくても作れて、あとから変えられる")), newTag, out pickedNew);
            CableGuiProbe.Mark("customize:newTag");
            if (newPicked)
            {
                newTag = pickedNew;
                EditorPrefs.SetString(PREF_TAG, newTag);
            }
            EditorGUILayout.LabelField(string.IsNullOrEmpty(newTag)
                // どちらも 1 行に収める（行が増えると、下の作るボタンが動いて押し間違える）
                ? L.T("ここに挿す端子。決めなくても作れて、あとから変えられます。")
                : L.T("ここに挿す端子。ほかの端子のケーブルをつなぐと、違うと知らせます。"),
                EditorStyles.wordWrappedMiniLabel);

            // ケーブル生成ウィンドウの「点を足す」と同じに、押しているあいだは押し込んだ見た目にする
            bool next = GUILayout.Toggle(placing, new GUIContent(L.T("Scene でクリックして作る"),
                L.T("押してから、Scene ビューで機材の差し込み口の所をクリックする。クリックした物の子に、つなぐ先ができる")), "Button", GUILayout.Height(30f));
            CableGuiProbe.Mark("customize:place");
            if (next != placing)
            {
                SetPlacing(next);
                ShowMessage(null, MessageType.None);
                if (placing && SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.Focus();
                GUIUtility.ExitGUI();
            }
            if (placing)
            {
                EditorGUILayout.LabelField(L.T("Scene\u00A0ビューで、機材の差し込み口の所をクリックします。続けていくつでも作れます。終えるときは、上のボタンをもう一度押すか、Esc\u00A0を押します。"),
                    EditorStyles.wordWrappedMiniLabel);
            }

            // 一覧
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope()) Header(L.F("シーンのつなぐ先（{0}）", ports.Count));
                CableGuiProbe.Mark("customize:portList");
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(44f)))
                {
                    EditorGUILayout.Space(6f);
                    if (GUILayout.Button(new GUIContent(L.T("更新"), L.T("一覧を作り直す")), EditorStyles.miniButton, GUILayout.Width(44f)))
                    {
                        MarkPortsDirty();
                        GUIUtility.ExitGUI();
                    }
                }
            }
            if (ports.Count == 0)
            {
                EditorGUILayout.LabelField(L.T("まだありません。上の「Scene でクリックして作る」で作れます。"), EditorStyles.wordWrappedMiniLabel);
            }

            // 一覧のすぐ下に「選んだつなぐ先」の枠が来るよう、行の数までの高さにする（多ければスクロール）
            portScroll = EditorGUILayout.BeginScrollView(portScroll, GUILayout.MaxHeight(ports.Count * 21f + 4f));
            foreach (Transform port in ports)
            {
                if (port == null) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool selected = selectedPort == port;
                    string owner = port.parent != null ? L.F("{0} の ", CablePort.OwnerName(port.parent)) : string.Empty;
                    bool pressed = GUILayout.Toggle(selected, new GUIContent(owner + CablePort.BaseName(port.name), CableAutoRouter.GetPath(port)), EditorStyles.miniButton);
                    if (pressed && !selected) SelectPort(port, true);
                    else if (!pressed && selected)
                    {
                        // 選んだ行をもう一度押すと、選ぶのをやめる
                        selectedPort = null;
                        SceneView.RepaintAll();
                    }
                    string label;
                    GUILayout.Label(CablePort.TryExpected(port, null, out label) ? label : L.T("決めない"), EditorStyles.miniLabel, GUILayout.Width(96f));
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
            if (frame) Frame(port);
            SceneView.RepaintAll();
        }

        private static void Frame(Transform port)
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) return;
            // 口の向きが見える大きさまで寄る（空のオブジェクトなので、Frame Selected では寄りすぎる）
            view.LookAt(port.position, view.rotation, Mathf.Min(view.size, 0.6f));
        }

        private void DrawSelectedPort()
        {
            Transform port = selectedPort;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                bool nameFixed = CablePort.IsNameFixed(port);
                List<GameObject> users = CablePort.CablesUsing(port);
                EditorGUILayout.LabelField(L.T("選んだつなぐ先"), EditorStyles.boldLabel);

                using (new EditorGUI.DisabledScope(nameFixed))
                {
                    string baseName = CablePort.BaseName(port.name);
                    string typed = EditorGUILayout.DelayedTextField(new GUIContent(L.T("名前"), L.T("何の口か分かる名前（例：Port_Power）。入力して Enter で決まる。Port で始める")), baseName);
                    CableGuiProbe.Mark("customize:name");
                    if (typed != baseName && typed.Trim().Length > 0)
                    {
                        typed = typed.Replace("[", "(").Replace("]", ")").Trim();
                        string note = null;
                        if (!typed.StartsWith(CablePort.NAME, System.StringComparison.Ordinal))
                        {
                            typed = CablePort.NAME + "_" + typed;
                            note = L.F("名前の頭に「{0}_」を付けました（この一覧は、名前が Port で始まるものを出します）。", CablePort.NAME);
                        }
                        string tag = CablePort.TagText(port.name);
                        int rewritten = CablePort.Rename(port, tag.Length > 0 ? typed + " [" + tag + "]" : typed);
                        ShowRenamed(port, rewritten, note);
                        MarkPortsDirty();
                        GUIUtility.ExitGUI();
                    }

                    // 手で書いた [ ]（「RCA, フォーン」など）は、一覧に無いのでそのまま見せる
                    string pickedTag;
                    bool tagPicked = TagDropdown("selected", new GUIContent(L.T("合う端子"), L.T("このつなぐ先に挿す端子。違う端子のケーブルをつないだときに知らせる。名前の [ ] に入る")),
                        CablePort.TagText(port.name), out pickedTag);
                    CableGuiProbe.Mark("customize:tag");
                    if (tagPicked)
                    {
                        string tag = pickedTag;
                        CablePort.SetExpected(port, tag);
                        int wrong = CablePort.MismatchedCables(port).Count;
                        ShowMessage(TagChangedText(tag, users.Count, wrong), wrong > 0 ? MessageType.Warning : MessageType.Info);
                        mismatchNotice = wrong > 0;
                        MarkPortsDirty();
                        GUIUtility.ExitGUI();
                    }
                }
                if (nameFixed)
                {
                    EditorGUILayout.LabelField(L.T("同梱の小物のつなぐ先です。名前と合う端子（電源プラグ）は変えられません。"), EditorStyles.wordWrappedMiniLabel);
                }
                else
                {
                    EditorGUILayout.LabelField(L.T("名前は、入力して Enter で決まります。ここで変えれば、つないであるケーブルはつながったままです。"), EditorStyles.wordWrappedMiniLabel);
                }
                EditorGUILayout.LabelField(L.T("つないであるケーブル"), DescribeUsers(users), EditorStyles.wordWrappedLabel);
                if (Event.current.type == EventType.Layout)
                {
                    selectedWrong = users.Count > 0 ? CablePort.MismatchedCables(port) : null;
                    // ケーブルの側を直して保存したら、「端子の違うケーブルがあります」の知らせも消す（古い知らせを残さない）
                    if (mismatchNotice && (selectedWrong == null || selectedWrong.Count == 0))
                    {
                        mismatchNotice = false;
                        message = null;
                    }
                }
                if (selectedWrong != null && selectedWrong.Count > 0)
                {
                    EditorGUILayout.HelpBox(L.T("ここに挿す端子が、合う端子と違うケーブルがあります。ケーブルの端子の形は、ここを変えても変わりません。" +
                                            "ケーブルを開いて端子を選び直し、上書き保存すると、この知らせは消えます。"), MessageType.Warning);
                    foreach (GameObject cable in selectedWrong)
                    {
                        if (cable == null) continue;
                        if (GUILayout.Button(new GUIContent(L.F("「{0}」を編集する", cable.name), L.T("Cable Generator のウィンドウで、このケーブルを開く。端の枠に、合う端子に変えるボタンが出る")), EditorStyles.miniButton))
                        {
                            CableGeneratorWindow.OpenAndEdit(cable);
                            GUIUtility.ExitGUI();
                        }
                    }
                }
                EditorGUILayout.LabelField(L.F("水色の矢印が出ている側が、端子を挿す側です。Scene\u00A0ビューの黄色い輪を回すと、端子の上の向き（黄色い線）を変えられます。HDMI や USB のように、上下のある端子のときに合わせます。{0}", (CableGeneratorWindow.UnityToolsHidden
                        ? L.T("位置は、Unity の移動ツールで動かせます（いまはケーブルの編集中なので、移動ツールは隠れています。編集を閉じると出ます）。")
                        : L.T("位置は、Unity の移動ツールで動かせます。"))), EditorStyles.wordWrappedMiniLabel);

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent(L.T("Scene で見る"), L.T("Scene ビューで、このつなぐ先に寄る")), EditorStyles.miniButtonLeft))
                    {
                        SelectPort(port, true);
                    }
                    CableGuiProbe.Mark("customize:frame");
                    using (new EditorGUI.DisabledScope(nameFixed))
                    {
                        if (GUILayout.Button(new GUIContent(L.T("消す"), L.T("このつなぐ先を消す（Undo で戻せる）")), EditorStyles.miniButtonRight, GUILayout.Width(60f)))
                        {
                            // 既定のボタン（Enter）は「やめる」
                            bool go = users.Count == 0 || !EditorUtility.DisplayDialog(L.T("つなぐ先を消す"),
                                L.F("「{0}」には、ケーブルが {1} 本つないであります（{2}）。\n消すと、そのケーブルは形を保ったまま残りますが、機材を動かしたあとに合わせ直せなくなります。", port.name, users.Count, DescribeUsers(users)), L.T("やめる"), L.T("消す"));
                            if (go)
                            {
                                string name = port.name;
                                CablePort.Delete(port);
                                selectedPort = null;
                                ShowMessage(L.F("「{0}」を消しました。Unity の Undo（Ctrl+Z）で戻せます。", name), MessageType.Info);
                                MarkPortsDirty();
                            }
                            GUIUtility.ExitGUI();
                        }
                        CableGuiProbe.Mark("customize:delete");
                    }
                }
            }
        }

        /// <summary>つないであるケーブルの名前（3 本まで。多ければ「ほか N 本」）</summary>
        private List<GameObject> selectedWrong;
        // 下の知らせが「端子の違うケーブルがあります」のあいだ true
        private bool mismatchNotice;

        public static string DescribeUsers(List<GameObject> users)
        {
            if (users == null || users.Count == 0) return L.T("なし");
            var names = new List<string>();
            for (int i = 0; i < users.Count && i < 3; i++) names.Add(users[i].name);
            string text = string.Join(L.T("、"), names.ToArray());
            return users.Count > 3 ? L.F("{0}、ほか {1} 本", text, users.Count - 3) : text;
        }

        /// <summary>合う端子を変えたときの知らせ。つないであるケーブルの端子は変わらないことを書く</summary>
        public static string TagChangedText(string tag, int users, int wrong = 0)
        {
            string text = string.IsNullOrEmpty(tag) ? L.T("合う端子を「決めない」にしました。") : L.F("合う端子を「{0}」にしました。", tag);
            if (users <= 0) return text;
            text += L.F("つないであるケーブル {0} 本は、つながったままです。", users);
            if (string.IsNullOrEmpty(tag)) return text;
            // 直し方は「選んだつなぐ先」の枠に、ケーブルごとのボタンと一緒に出す（同じ文を 2 か所に出さない）
            return text + (wrong > 0 ? L.F("端子の違うケーブルが {0} 本あります（上の枠の知らせ）。", wrong) : L.T("どのケーブルの端子も合っています。"));
        }

        /// <summary>
        /// 「合う端子」の欄。分類（音響・映像・PC・電源・照明）から選ぶ。選ばれたら true で、picked に [ ] の中の名前（決めないなら空）を入れる。
        /// 欄には名前だけを出したいので、Popup ではなくメニューを自分で開く（ケーブル生成ウィンドウの「プリセット」と同じ作法）。
        /// </summary>
        private bool TagDropdown(string key, GUIContent label, string current, out string picked)
        {
            Rect row = EditorGUILayout.GetControlRect();
            Rect field = EditorGUI.PrefixLabel(row, label);
            current = current ?? string.Empty;
            if (EditorGUI.DropdownButton(field, new GUIContent(current.Length > 0 ? CablePort.TagLabel(current) : L.T(NO_TAG)), FocusType.Keyboard, EditorStyles.popup))
            {
                CablePort.TagMenu(menuItems, menuTags);
                var menu = new GenericMenu();
                menu.AddItem(new GUIContent(L.T(NO_TAG)), current.Length == 0, () => { pendingKey = key; pendingTag = string.Empty; Repaint(); });
                for (int i = 0; i < menuItems.Count; i++)
                {
                    string tag = menuTags[i];
                    menu.AddItem(new GUIContent(menuItems[i]), tag == current, () => { pendingKey = key; pendingTag = tag; Repaint(); });
                }
                // 手で書いた [ ]（「RCA, フォーン」など）は、選んだままにできるよう最後に出す
                if (current.Length > 0 && !menuTags.Contains(current))
                {
                    string kept = current;
                    menu.AddItem(new GUIContent(kept.Replace("/", "／")), true, () => { });
                }
                menu.DropDown(field);
            }
            picked = null;
            if (pendingKey != key) return false;
            picked = pendingTag;
            pendingKey = null;
            return picked != current;
        }

        private readonly List<string> menuItems = new List<string>();
        private readonly List<string> menuTags = new List<string>();
        private string pendingKey;
        private string pendingTag;

        private void ShowRenamed(Transform port, int rewritten, string note)
        {
            string text = L.F("名前を「{0}」にしました。", port.name);
            if (rewritten > 0) text += L.F("つないであるケーブル {0} 本は、つながったままです。", rewritten);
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
                // 丸は水色（ケーブル生成ウィンドウで出る丸と同じ色）。黄色は「端子の上」だけに使う
                Handles.color = PORT_COLOR;
                Handles.DrawWireDisc(port.position, port.forward, CableSceneHandles.TERMINAL_SNAP_DISTANCE, selected ? 4f : 2f);
                if (selected)
                {
                    Handles.color = UP_COLOR;
                    // 端子の上（+Y）
                    Handles.DrawLine(port.position, port.position + port.up * CableSceneHandles.TERMINAL_SNAP_DISTANCE * 1.6f, 3f);
                    Handles.Label(port.position + port.up * CableSceneHandles.TERMINAL_SNAP_DISTANCE * 1.9f, L.T("上"));
                    // 端子を挿す側（+Z。ケーブルが出ていく向き）
                    Handles.color = PORT_COLOR;
                    // 移動ツールの矢印（同じ向きに出ることが多い）より先まで伸ばす
                    float reach = Mathf.Max(CableSceneHandles.TERMINAL_SNAP_DISTANCE * 3f, HandleUtility.GetHandleSize(port.position) * 1.3f);
                    Handles.DrawLine(port.position, port.position + port.forward * reach, 3f);
                    Handles.ConeHandleCap(0, port.position + port.forward * reach, Quaternion.LookRotation(port.forward),
                        CableSceneHandles.TERMINAL_SNAP_DISTANCE * 0.7f, EventType.Repaint);
                    Handles.Label(port.position + port.forward * reach * 1.2f + port.up * CableSceneHandles.TERMINAL_SNAP_DISTANCE, L.T("挿す側"));
                }
            }
        }

        /// <summary>選んだ差し込み口の、端子の上の向きを回す輪（ケーブルの出る向きを軸に回す）</summary>
        private static void DrawUpHandle(Transform port)
        {
            // 移動ツールの矢印より内側に収まる大きさ
            float size = Mathf.Max(HandleUtility.GetHandleSize(port.position) * 0.55f, CableSceneHandles.TERMINAL_SNAP_DISTANCE * 1.5f);
            Handles.color = UP_COLOR;
            EditorGUI.BeginChangeCheck();
            Quaternion rotated = Handles.Disc(port.rotation, port.position, port.forward, size, false, 15f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(port, "Rotate Cable Port");
                port.rotation = rotated;
            }
        }

        /// <summary>置いているあいだ、Scene ビューの左上に案内を出す（ケーブル生成ウィンドウの案内と同じ場所・同じ見た目）</summary>
        private static void DrawPlacingHint()
        {
            Handles.BeginGUI();
            var content = new GUIContent(L.T("Port: 機材の差し込み口の所をクリックして、つなぐ先を作る（続けて作れる。Esc で終了）"));
            // Repaint のときだけ呼ぶので、GUILayout は使わない（Layout を通らない GUILayout は、Scene ビューのほかの表示まで消す）
            float width = Mathf.Max(380f, GUI.skin.label.CalcSize(content).x + 16f);
            var area = new Rect(50f, 8f, width, 24f);
            GUI.Box(area, GUIContent.none, EditorStyles.helpBox);
            GUI.Label(new Rect(area.x + 6f, area.y + 3f, area.width - 12f, area.height - 6f), content);
            Handles.EndGUI();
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
                        ShowMessage(L.T("ここには何もありません。機材の面をクリックしてください。"), MessageType.Warning);
                    }
                    else
                    {
                        Transform port = PlaceAt(hoverOwner, hoverPoint, hoverNormal, view.camera != null ? view.camera.transform.forward : Vector3.forward);
                        ShowMessage(L.F("「{0}」に「{1}」を作りました。水色の線が出ている側が、端子を挿す側です。続けてクリックすると、もう 1 つ作ります。終えるときは「Scene でクリックして作る」をもう一度押します。\nケーブルは、Cable Generator のウィンドウで端を置くときに、ここをクリックするとつながります。違う物に付いたときは、Undo（Ctrl+Z）で消せます。", CablePort.OwnerName(hoverOwner), port.name), MessageType.Info);
                    }
                    e.Use();
                    break;
                case EventType.Repaint:
                    if (hoverValid) DrawHover();
                    DrawPlacingHint();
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
            if (hoverOwner == null) return;
            // 札は、丸に重ならないよう右上へずらし、暗い機材の上でも読めるよう地を付ける（GUILayout は使わない）
            string owner = CablePort.OwnerName(hoverOwner);
            var content = new GUIContent(L.F("{0} に作る", owner));
            Vector2 at = HandleUtility.WorldToGUIPoint(hoverPoint);
            if (hoverLabelStyle == null)
                hoverLabelStyle = new GUIStyle(EditorStyles.helpBox) { wordWrap = false, fontSize = 12, clipping = TextClipping.Overflow, padding = new RectOffset(7, 7, 4, 4) };
            // CalcSize は日本語の字の幅を数えないことがある（Scene ビューで地が短くなった）。全角の字は字の大きさで数える
            int wide = 0;
            var narrow = new System.Text.StringBuilder();
            foreach (char c in content.text)
            {
                if (c > 0x7f) wide++;
                else narrow.Append(c);
            }
            Vector2 size = hoverLabelStyle.CalcSize(new GUIContent(narrow.ToString()));
            size.x += wide * hoverLabelStyle.fontSize;
            Handles.BeginGUI();
            GUI.Label(new Rect(at.x + 16f, at.y - size.y - 18f, size.x + 4f, size.y), content, hoverLabelStyle);
            Handles.EndGUI();
        }

        private static GUIStyle hoverLabelStyle;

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

        /// <summary>端子の定義を path に作る（フォルダが無ければ作り、同じ名前があれば重ならない名前にする）</summary>
        public static CableConnectorDefinition CreateDefinition(string path)
        {
            string folder = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            if (!CableAssetBaker.EnsureFolder(folder)) return null;
            var definition = CreateInstance<CableConnectorDefinition>();
            AssetDatabase.CreateAsset(definition, AssetDatabase.GenerateUniqueAssetPath(path));
            AssetDatabase.SaveAssets();
            return definition;
        }

        /// <summary>端子の定義を、はじめの場所（Assets/CableGenerator/CustomConnectors）に作る。保存先を聞かないのは、ケーブルの保存と同じ</summary>
        public static CableConnectorDefinition CreateDefinition()
        {
            return CreateDefinition(CablePaths.CustomConnectorFolder + "/CableConnector.asset");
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
                L.T("一覧に無い端子は、自分で用意したメッシュを登録して使えます。登録したものは、ケーブル生成ウィンドウの「端子」で「登録した端子」を選び、" +
                "すぐ下の「端子の定義」に入れます。"), EditorStyles.wordWrappedMiniLabel);

            Header(L.T("新しく登録する"));
            if (GUILayout.Button(new GUIContent(L.T("＋ 新しい端子を登録する"), L.F("端子の定義を {0} に作る", CablePaths.CustomConnectorFolder)), GUILayout.Height(30f)))
            {
                CableConnectorDefinition created = CreateDefinition();
                if (created == null) ShowMessage(L.F("定義を作れませんでした（{0}）。", CablePaths.CustomConnectorFolder), MessageType.Warning);
                else
                {
                    selectedDefinition = created;
                    definitionsDirty = true;
                    EditorGUIUtility.PingObject(created);
                    ShowMessage(L.F("「{0}」を作りました。下の「メッシュ」に端子のメッシュを入れ、プレビューを見ながら向きと位置を合わせます。", AssetDatabase.GetAssetPath(created)), MessageType.Info);
                }
                GUIUtility.ExitGUI();
            }
            CableGuiProbe.Mark("customize:newConnector");

            Header(L.F("プロジェクトの登録した端子（{0}）", definitions.Count));
            if (definitions.Count == 0)
            {
                EditorGUILayout.LabelField(L.T("まだありません。上の「＋ 新しい端子を登録する」で作れます。"), EditorStyles.wordWrappedMiniLabel);
            }
            foreach (CableConnectorDefinition definition in definitions)
            {
                if (definition == null) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool selected = selectedDefinition == definition;
                    string note = definition.IsUsable ? string.Empty : L.T("（メッシュがまだ無い）");
                    bool pressed = GUILayout.Toggle(selected, new GUIContent(definition.Label + note, AssetDatabase.GetAssetPath(definition)), EditorStyles.miniButtonLeft);
                    if (pressed && !selected)
                    {
                        selectedDefinition = definition;
                        ShowMessage(null, MessageType.None);
                    }
                    else if (!pressed && selected) selectedDefinition = null;
                    if (GUILayout.Button(new GUIContent(L.T("Project で見る"), L.T("Project ウィンドウで、このアセットを示す")), EditorStyles.miniButtonRight, GUILayout.Width(96f)))
                    {
                        EditorGUIUtility.PingObject(definition);
                    }
                }
            }

            if (selectedDefinition == null) return;
            EditorGUILayout.Space(6f);
            Editor.CreateCachedEditor(selectedDefinition, null, ref definitionEditor);
            connectorScroll = EditorGUILayout.BeginScrollView(connectorScroll);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(L.F("選んだ端子：{0}", selectedDefinition.Label), EditorStyles.boldLabel);
                // 「通せるケーブルの太さ (mm)」の名前が切れない幅にする
                float keep = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 168f;
                definitionEditor.OnInspectorGUI();
                EditorGUIUtility.labelWidth = keep;
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
#endif
