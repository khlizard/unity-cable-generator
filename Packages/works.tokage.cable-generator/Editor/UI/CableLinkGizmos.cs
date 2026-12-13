#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ケーブルと「つなぐ先」（機材の側に置く目印）のつながりを、Scene ビューに描く。
    /// ケーブルを選ぶと、両端のつなぐ先に印と名前を出す。つなぐ先（空のオブジェクト）を選ぶと、どのケーブルのどちらの端かを出す。
    /// 端とつなぐ先がずれていれば、線で結んでずれの量を出す。見せるだけで、何も書き換えない。
    /// </summary>
    [InitializeOnLoad]
    public static class CableLinkGizmos
    {
        private class Link
        {
            public GameObject cable;
            public CableData asset;
            public bool isStart;
            public Transform target;
        }

        private static readonly Color LINKED_COLOR = new Color(0.3f, 0.85f, 1f, 1f);
        private static readonly Color OFF_COLOR = new Color(1f, 0.55f, 0.1f, 1f);

        private static readonly List<Link> shown = new List<Link>();
        // シーンにある全ケーブルのつながり。つなぐ先を選んだときにだけ作り、階層が変わったら作り直す
        private static List<Link> index;
        private static GUIStyle labelStyle;

        static CableLinkGizmos()
        {
            Selection.selectionChanged += Refresh;
            EditorApplication.hierarchyChanged += OnHierarchyChanged;
            SceneView.duringSceneGui += OnSceneGui;
            EditorApplication.delayCall += Refresh;
        }

        private static void OnHierarchyChanged()
        {
            index = null;
            Refresh();
        }

        private static void Refresh()
        {
            shown.Clear();
            foreach (GameObject go in Selection.gameObjects)
            {
                if (go == null || !go.scene.IsValid()) continue;
                CableData asset;
                if (CableAssetBaker.TryFindAsset(go, out asset))
                {
                    AddLinks(shown, go, asset);
                }
                else if (go.GetComponents<Component>().Length == 1)
                {
                    // Transform だけの空のオブジェクト。どれかのケーブルのつなぐ先かもしれない
                    if (index == null) index = BuildIndex();
                    foreach (Link link in index)
                    {
                        if (link.target == go.transform) shown.Add(link);
                    }
                }
            }
            SceneView.RepaintAll();
        }

        private static void AddLinks(List<Link> list, GameObject cable, CableData asset)
        {
            Transform from = CableAutoRouter.FindTerminal(cable.transform, asset.fromPath, CableAutoRouter.EndWorld(asset, cable, true));
            Transform to = CableAutoRouter.FindTerminal(cable.transform, asset.toPath, CableAutoRouter.EndWorld(asset, cable, false));
            if (from != null) list.Add(new Link { cable = cable, asset = asset, isStart = true, target = from });
            if (to != null) list.Add(new Link { cable = cable, asset = asset, isStart = false, target = to });
        }

        private static List<Link> BuildIndex()
        {
            var list = new List<Link>();
            foreach (MeshFilter filter in Object.FindObjectsOfType<MeshFilter>(true))
            {
                CableData asset;
                if (CableAssetBaker.TryFindAsset(filter.gameObject, out asset)) AddLinks(list, filter.gameObject, asset);
            }
            return list;
        }

        private static void OnSceneGui(SceneView view)
        {
            if (shown.Count == 0 || Event.current.type != EventType.Repaint) return;
            if (labelStyle == null)
            {
                // 明るい床の上でも読めるよう、暗い地を敷く
                var background = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                background.SetPixel(0, 0, new Color(0.08f, 0.08f, 0.08f, 0.85f));
                background.Apply();
                labelStyle = new GUIStyle(EditorStyles.label) { fontSize = 12, padding = new RectOffset(6, 6, 3, 3) };
                labelStyle.normal.background = background;
                labelStyle.normal.textColor = Color.white;
            }
            foreach (Link link in shown)
            {
                if (link.cable == null || link.asset == null || link.target == null) continue;
                Vector3[] positions = link.asset.positions;
                if (positions == null || positions.Length == 0) continue;
                Vector3 end;
                // ウィンドウで編集中のケーブルは、作業中の形がつなぐ先に付いていく。保存済みの形と比べると、動かしたとたんに「ずれ」に見える
                bool editing = CableGeneratorWindow.TryGetEditingEnd(link.cable, link.isStart, out end);
                if (!editing) end = link.cable.transform.TransformPoint(link.isStart ? positions[0] : positions[positions.Length - 1]);
                Vector3 target = link.target.position;
                float distance = Vector3.Distance(end, target);
                bool off = distance > CableAutoRouter.END_TOLERANCE;
                float size = HandleUtility.GetHandleSize(target) * 0.16f;

                Handles.color = off ? OFF_COLOR : LINKED_COLOR;
                Handles.DrawWireDisc(target, view.camera.transform.forward, size);
                // ケーブルが出ていく向き（つなぐ先の +Z）
                Handles.DrawLine(target, target + link.target.forward * size * 2.5f);
                string text = link.target.name;
                if (off)
                {
                    Handles.DrawDottedLine(end, target, 4f);
                    Handles.DrawWireDisc(end, view.camera.transform.forward, size * 0.6f);
                    text += distance >= 0.01f ? L.F("　ケーブルの端と {0:0} cm", distance * 100f) : L.F("　ケーブルの端と {0:0.#} mm", distance * 1000f);
                }
                labelStyle.normal.textColor = off ? OFF_COLOR : LINKED_COLOR;
                Handles.Label(target + view.camera.transform.up * size * 3f + view.camera.transform.right * size * 1.5f, text, labelStyle);
            }
        }
    }
}
#endif
