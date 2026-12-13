#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 何も編集していないときの画面。新しく作る、シーンのケーブルを選んで編集する、
    /// つなぐ先から離れたケーブルを合わせ直す、直前の保存を元に戻す、の入口をここにまとめる。
    /// </summary>
    public partial class CableGeneratorWindow
    {
        private class HomeRow
        {
            public GameObject cable;
            // つなぐ先から離れている、つなぐ先が見つからない、など。問題がなければ null
            public string note;
            // 合わせ直せる（端を寄せる、または形を作り直す）
            public bool canAlign;
        }

        private static readonly Color NOTE_COLOR = new Color(1f, 0.6f, 0.15f);

        private List<HomeRow> homeRows;
        private bool homeDirty = true;
        private string homeBackup;
        private Vector2 homeScroll;
        // 選んだ種類と違う、ツールのマテリアルを使っているケーブルの数
        private int homeSwitchable;
        // 同じく、同梱の小物（電源タップ、ケーブルリール）
        private List<GameObject> homeSwitchableProps = new List<GameObject>();

        private void MarkHomeDirty()
        {
            homeDirty = true;
            Repaint();
        }

        // 選んでいる物（機材）の位置。動かし終えたら一覧を作り直す
        private Transform homeWatched;
        private Vector3 homeWatchedPosition;
        private Quaternion homeWatchedRotation;
        private Vector3 homeWatchedScale;
        private bool homeWatchedMoving;

        /// <summary>
        /// 最初の画面で、選んでいる物が動いたら一覧を作り直す（機材を動かした直後に「離れている」と合わせ直すボタンが出るように）。
        /// 物を動かしても Unity は階層の変更を知らせないので、ここで見る。作り直すのは、動きが止まってから 1 回だけ
        /// </summary>
        private void WatchSelectionForHome()
        {
            Transform t = Selection.activeTransform;
            if (t == null)
            {
                homeWatched = null;
                homeWatchedMoving = false;
                return;
            }
            bool same = t == homeWatched && t.position == homeWatchedPosition && t.rotation == homeWatchedRotation && t.lossyScale == homeWatchedScale;
            if (!same)
            {
                // 選び直しただけのときは、作り直さない
                homeWatchedMoving = t == homeWatched;
                homeWatched = t;
                homeWatchedPosition = t.position;
                homeWatchedRotation = t.rotation;
                homeWatchedScale = t.lossyScale;
                return;
            }
            if (homeWatchedMoving)
            {
                homeWatchedMoving = false;
                MarkHomeDirty();
            }
        }

        /// <summary>シーンのケーブルを集め、つなぐ先から離れていないかを測る（何も書き換えない）</summary>
        private void RefreshHome()
        {
            homeRows = new List<HomeRow>();
            foreach (MeshFilter filter in FindObjectsOfType<MeshFilter>(true))
            {
                CableData asset;
                if (!CableAssetBaker.TryFindAsset(filter.gameObject, out asset)) continue;
                var row = new HomeRow { cable = filter.gameObject };
                if (CableAutoRouter.CanRegenerate(asset))
                {
                    CableAutoRouter.RegeneratePlan plan = CableAutoRouter.Plan(filter.gameObject);
                    switch (plan.kind)
                    {
                        case CableAutoRouter.RegenerateKind.Fail:
                            row.note = plan.note;
                            break;
                        case CableAutoRouter.RegenerateKind.Nudge:
                        case CableAutoRouter.RegenerateKind.Rebuild:
                            row.note = plan.MaxDistance > CableAutoRouter.END_TOLERANCE
                                ? (plan.MaxDistance >= 0.01f ? L.F("端が {0:0} cm 離れている", plan.MaxDistance * 100f) : L.F("端が {0:0.#} mm 離れている", plan.MaxDistance * 1000f))
                                : L.F("向きが {0:0} 度ずれている", plan.MaxAngle);
                            row.canAlign = true;
                            break;
                    }
                }
                homeRows.Add(row);
            }
            homeRows.Sort((a, b) => string.CompareOrdinal(a.cable.name, b.cable.name));
            homeBackup = CableBackup.Describe();
            homeSwitchable = CableMaterialLibrary.CountSwitchable(HomeCables(), CableMaterialLibrary.Selected);
            homeSwitchableProps = new List<GameObject>();
            foreach (GameObject prop in CableProps.FindInScene())
            {
                if (CableMaterialLibrary.CountSwitchable(new[] { prop }, CableMaterialLibrary.Selected) > 0) homeSwitchableProps.Add(prop);
            }
            homeDirty = false;
        }

        /// <summary>
        /// 保存したケーブルが机や機材を突き抜けていないかを調べ、突き抜けていれば知らせる文を返す（無ければ null）。
        /// 合わせ直したあとに使う（作り直した形は、なじませていないので、突き抜けることがある）
        /// </summary>
        // 合わせ直したあと、机や機材を突き抜けているケーブル。一覧の行に印を出し、直して上書き保存したら外す
        private static readonly HashSet<GameObject> penetratingCables = new HashSet<GameObject>();

        private static string DescribePenetrations(List<GameObject> cables)
        {
            var found = new List<string>();
            foreach (GameObject cable in cables) penetratingCables.Remove(cable);
            foreach (GameObject cable in cables)
            {
                CableData asset;
                if (cable == null || !CableAssetBaker.TryFindAsset(cable, out asset) || !asset.HasShape) continue;
                Matrix4x4 m = cable.transform.localToWorldMatrix;
                var world = new Vector3[asset.positions.Length];
                for (int i = 0; i < world.Length; i++) world[i] = m.MultiplyPoint3x4(asset.positions[i]);
                CableSettings s = asset.settings;
                List<CablePenetrationCheck.Hit> hits = CablePenetrationCheck.Find(world, s,
                    CableShapeInitializer.EndClearance(s, true), CableShapeInitializer.EndClearance(s, false));
                if (hits.Count == 0) continue;
                found.Add(L.F("「{0}」が「{1}」", cable.name, hits[0].objectName));
                penetratingCables.Add(cable);
            }
            if (found.Count == 0) return null;
            return L.F("合わせ直しました。ただし、{0}を突き抜けています。一覧の「編集して直す」で開くと赤い印が出るので、その外側に中間点を足して、「重力でなじませる」を押してください。", string.Join(L.T("、"), found));
        }

        private IEnumerable<GameObject> HomeCables()
        {
            foreach (HomeRow row in homeRows)
            {
                if (row.cable != null) yield return row.cable;
            }
        }

        /// <summary>マテリアルの種類（シェーダー）を選ぶ行と、保存済みのケーブルを切り替えるボタン</summary>
        private void DrawMaterialKind()
        {
            CableMaterialKind selected = CableMaterialLibrary.Selected;
            string label = CableMaterialLibrary.Label(selected);
            if (selected == CableMaterialKind.Auto) label += L.F("（{0}）", CableMaterialLibrary.Label(CableMaterialLibrary.Current));
            else if (!CableMaterialLibrary.IsAvailable(selected)) label += L.T("（シェーダーが無いので Standard）");
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent(L.T("マテリアル"), L.T("新しく作るケーブルに使うマテリアルの種類（シェーダー）。自動は、プロジェクトにあるシェーダーで決める")));
                if (EditorGUILayout.DropdownButton(new GUIContent(label), FocusType.Keyboard))
                {
                    var menu = new GenericMenu();
                    foreach (CableMaterialKind kind in System.Enum.GetValues(typeof(CableMaterialKind)))
                    {
                        CableMaterialKind captured = kind;
                        var content = new GUIContent(CableMaterialLibrary.Label(kind));
                        if (!CableMaterialLibrary.IsAvailable(kind)) menu.AddDisabledItem(content, false);
                        else menu.AddItem(content, kind == selected, () =>
                        {
                            CableMaterialLibrary.Selected = captured;
                            MarkHomeDirty();
                        });
                    }
                    menu.ShowAsContext();
                }
            }
            homeSwitchableProps.RemoveAll(prop => prop == null);
            int propCount = homeSwitchableProps.Count;
            if (homeSwitchable > 0 || propCount > 0)
            {
                CableMaterialKind target = CableMaterialLibrary.Current;
                // 小物が無ければ、今までどおりケーブルだけの文言にする
                string what = propCount == 0 ? L.F("ケーブル {0} 本", homeSwitchable)
                    : homeSwitchable == 0 ? L.F("小物 {0} 個", propCount)
                    : L.F("ケーブル {0} 本と小物 {1} 個", homeSwitchable, propCount);
                string button = propCount == 0 ? L.F("シーンのケーブルのマテリアルを切り替える（{0} 本）", homeSwitchable)
                    : L.F("シーンのケーブルと小物のマテリアルを切り替える（{0} 本・{1} 個）", homeSwitchable, propCount);
                if (GUILayout.Button(new GUIContent(button,
                        L.T("保存済みのケーブルと、同梱の小物（電源タップ、ケーブルリール）のマテリアルを、上で選んだ種類に差し替える。独自のマテリアルを付けたものは変えない"))))
                {
                    // 既定のボタン（Enter）は「やめる」
                    if (!EditorUtility.DisplayDialog(L.T("マテリアルを切り替える"),
                            L.F("シーンの{0}のマテリアルを {1} に切り替えます。\n形は変わりません。Undo で戻せます。", what, CableMaterialLibrary.Label(target)), L.T("やめる"), L.T("切り替える")))
                    {
                        var targets = new List<GameObject>(HomeCables());
                        targets.AddRange(homeSwitchableProps);
                        string log = CableMaterialLibrary.SwitchCables(targets, target);
                        Debug.Log(log);
                    }
                    MarkHomeDirty();
                    GUIUtility.ExitGUI();
                }
                CableGuiProbe.Mark("switch");
            }
        }

        /// <summary>同梱の小物（電源タップ、ケーブルリール）を Scene ビューの注視点に置くボタン</summary>
        private void DrawProps()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent(L.T("小物を置く"), L.T("差し込み口に「つなぐ先」の目印が付いた小物を、Scene ビューの中心に置く。マテリアルは上で選んだ種類になる")));
                foreach (CableProps.Entry entry in CableProps.ENTRIES)
                {
                    if (GUILayout.Button(new GUIContent(L.T(entry.label), L.T(entry.tooltip)), EditorStyles.miniButton))
                    {
                        SceneView view = SceneView.lastActiveSceneView;
                        GameObject placed = CableProps.Place(entry, view != null ? view.pivot : Vector3.zero, CableMaterialLibrary.Selected);
                        if (placed == null) ShowMessage(L.F("{0}のプレハブが見つかりません（{1}）", L.T(entry.label), CableProps.PrefabPath(entry)), MessageType.Warning);
                        else
                        {
                            Selection.activeGameObject = placed;
                            EditorGUIUtility.PingObject(placed);
                        }
                        MarkHomeDirty();
                        GUIUtility.ExitGUI();
                    }
                    CableGuiProbe.Mark("prop:" + entry.prefab);
                }
            }
        }

        /// <summary>自分で用意するもの（差し込み口、登録した端子）のウィンドウを開く行。ケーブルを作るのに要るものではないので、小さく置く</summary>
        private void DrawCustomizeLink()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent(L.T("カスタマイズ"), L.T("自分の機材につなぐ先（差し込み口）を作る、自分のメッシュを端子として登録する。別のウィンドウで行う")));
                if (GUILayout.Button(new GUIContent(L.T("つなぐ先・登録した端子を作る"), L.T("カスタマイズのウィンドウを開く（Tools > TokageWorks > Ports and Custom Connectors）")), EditorStyles.miniButton))
                {
                    CableCustomizeWindow.Open();
                    GUIUtility.ExitGUI();
                }
                CableGuiProbe.Mark("customize");
            }
        }

        private void DrawHome()
        {
            EditorGUILayout.Space(8f);
            if (GUILayout.Button(L.T("＋ 新しいケーブルを作る"), GUILayout.Height(32f)))
            {
                StartNew();
                GUIUtility.ExitGUI();
            }
            CableGuiProbe.Mark("new");

            EditorGUILayout.Space(8f);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(L.F("シーンのケーブル（{0}）", homeRows.Count), EditorStyles.boldLabel);
                CableGuiProbe.Mark("list");
                if (GUILayout.Button(new GUIContent(L.T("更新"), L.T("一覧を作り直す")), EditorStyles.miniButton, GUILayout.Width(44f)))
                {
                    MarkHomeDirty();
                    GUIUtility.ExitGUI();
                }
            }

            var toAlign = new List<GameObject>();
            homeScroll = EditorGUILayout.BeginScrollView(homeScroll);
            foreach (HomeRow row in homeRows)
            {
                if (row.cable == null) continue;
                if (row.canAlign) toAlign.Add(row.cable);
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool selected = Selection.Contains(row.cable);
                    if (GUILayout.Toggle(selected, new GUIContent(row.cable.name, L.T("Scene でこのケーブルを選ぶ")), EditorStyles.miniButtonLeft) && !selected)
                    {
                        Selection.activeGameObject = row.cable;
                        EditorGUIUtility.PingObject(row.cable);
                    }
                    if (row.note != null)
                    {
                        Color old = GUI.contentColor;
                        GUI.contentColor = NOTE_COLOR;
                        GUILayout.Label(row.note, EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
                        GUI.contentColor = old;
                    }
                    bool penetrating = penetratingCables.Contains(row.cable);
                    if (penetrating)
                    {
                        Color old = GUI.contentColor;
                        GUI.contentColor = NOTE_COLOR;
                        GUILayout.Label(new GUIContent(L.T("突き抜けている"), L.T("合わせ直した形が、机や機材を突き抜けている。右のボタンで開いて直す")), EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
                        GUI.contentColor = old;
                    }
                    if (GUILayout.Button(penetrating ? L.T("編集して直す") : L.T("編集"), EditorStyles.miniButtonRight, GUILayout.Width(penetrating ? 84f : 44f)))
                    {
                        Selection.activeGameObject = row.cable;
                        LoadSelected(row.cable);
                        GUIUtility.ExitGUI();
                    }
                }
            }
            EditorGUILayout.EndScrollView();

            if (toAlign.Count > 0)
            {
                if (GUILayout.Button(new GUIContent(L.F("離れているケーブルを合わせ直す（{0} 本）", toAlign.Count),
                        L.T("つなぐ先（機材）を動かしたあとに使う。ケーブルの端をつなぐ先へ合わせて、上書き保存する")), GUILayout.Height(26f)))
                {
                    CableAutoRouter.Report report = CableAutoRouter.RegenerateAllReport(toAlign);
                    string log = report.text;
                    Debug.Log(log);
                    bool failed = !report.Ok;
                    // 作り直した形が机や機材を突き抜けていても、一覧からは見えない。ここで調べて知らせる
                    string penetration = failed ? null : DescribePenetrations(toAlign);
                    ShowMessage(failed ? log.TrimEnd() : penetration, MessageType.Warning);
                    MarkHomeDirty();
                    GUIUtility.ExitGUI();
                }
                CableGuiProbe.Mark("align");
            }

            EditorGUILayout.Space(4f);
            DrawMaterialKind();
            DrawProps();
            DrawCustomizeLink();

            if (homeBackup != null)
            {
                EditorGUILayout.Space(4f);
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField(L.F("直前の保存：{0}", homeBackup), EditorStyles.wordWrappedMiniLabel);
                    if (GUILayout.Button(new GUIContent(L.T("元に戻す"), L.T("この保存の前の状態に、ケーブルを戻す")), GUILayout.Width(70f)))
                    {
                        // 既定のボタン（Enter）は「やめる」
                        if (!EditorUtility.DisplayDialog(L.T("元に戻す"), L.F("{0}\n\nこの保存の前の状態に、ケーブルを戻します。", homeBackup), L.T("やめる"), L.T("戻す")))
                        {
                            Debug.Log(CableBackup.RestoreLast());
                            ShowMessage(null, MessageType.None);
                        }
                        MarkHomeDirty();
                        GUIUtility.ExitGUI();
                    }
                }
            }
        }
    }
}
#endif
