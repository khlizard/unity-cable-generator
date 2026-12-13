#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// テストから、ケーブル生成ウィンドウの操作を呼び、状態を読むための受け口。
    /// ウィンドウの中身（どの項目がどこにあるか）を知っているのはここだけにして、
    /// 中身を移しても、テストの確かめる内容は変えずに済むようにする。
    /// </summary>
    public sealed class CableWindowDriver : IDisposable
    {
        private const BindingFlags FLAGS = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        public readonly CableGeneratorWindow window;

        public CableWindowDriver()
        {
            window = ScriptableObject.CreateInstance<CableGeneratorWindow>();
        }

        public void Dispose()
        {
            if (window == null) return;
            // 待機に戻して（隠したオブジェクトを戻して）から消す
            Call("ExitToIdle");
            UnityEngine.Object.DestroyImmediate(window);
        }

        // ---- 状態 ----

        public CableData Working => Get<CableData>("working");
        public string Stage => GetRaw("stage").ToString();
        public Transform StartTerminal => Get<Transform>("startTerminal");
        public Transform EndTerminal => Get<Transform>("endTerminal");
        public bool HoldStart => Get<bool>("holdStart");
        public bool HoldEnd => Get<bool>("holdEnd");
        public bool Changed => Get<bool>("changed");
        public CableSceneHandles Handles => Get<CableSceneHandles>("handles");
        public string Message => Get<string>("message");

        // ---- 操作 ----

        public void StartNew() { Call("StartNew"); }
        public void LoadSelected(GameObject cable) { Call("LoadSelected", cable); }
        public void SetTerminal(bool isStart, Transform terminal) { Call("SetTerminal", isStart, terminal); }
        public void SwapEnds() { Call("SwapEnds"); }
        public void ResolveHeldEnd(bool isStart, bool moveTerminal) { Call("ResolveHeldEnd", isStart, moveTerminal); }
        public void Generate(bool recordUndo) { Call("Generate", recordUndo); }
        public void ResetShape() { Call("ResetShape"); }
        public void Randomize() { Call("Randomize"); }
        public void PrepareRecord() { Call("PrepareRecord"); }
        public void ExitToIdle() { Call("ExitToIdle"); }
        public void Edit(string undoName, Action action) { Call("Edit", undoName, action); }
        public void ControlPointsChanged() { Call("OnControlPointsChanged"); }

        /// <summary>なじませを始めて、すぐ止める（計算は進めない）</summary>
        public void StartAndStopSimulation()
        {
            Call("StartSimulation");
            Get<CableSimulationRunner>("runner").Stop();
        }

        /// <summary>Scene ビューで、点を矢印で動かしたのと同じ</summary>
        public void MovePoint(int index, Vector3 moved)
        {
            Handles.MovePoint(Working, index, moved);
        }

        /// <summary>始点と終点を置いて、形を作る（つなぐ先なし）</summary>
        public void PlaceEnds(Vector3 start, Vector3 end)
        {
            CableData working = Working;
            working.controlPoints.Clear();
            working.controlPoints.Add(new CableControlPoint { position = start, pinned = true });
            working.controlPoints.Add(new CableControlPoint { position = end, pinned = true });
            ControlPointsChanged();
        }

        // ---- 写し（1 回の Undo で何が戻るかを比べるため） ----

        [Serializable]
        private class Points
        {
            public List<CableControlPoint> list;
        }

        /// <summary>いまの状態を、項目ごとの文字にする。watched は、位置と向きも見るオブジェクト（つなぐ先など）</summary>
        public Dictionary<string, string> Snapshot(params Transform[] watched)
        {
            var s = new Dictionary<string, string>();
            s["段階"] = Stage;
            s["種類の番号"] = GetRaw("typeIndex").ToString();
            s["始点の保留"] = HoldStart.ToString();
            s["終点の保留"] = HoldEnd.ToString();
            s["変更あり"] = Changed.ToString();
            s["保存する名前"] = Get<string>("bakeName");
            s["保存先"] = Get<string>("bakeFolder");
            s["始点のつなぐ先"] = Name(StartTerminal);
            s["終点のつなぐ先"] = Name(EndTerminal);
            s["編集中のオブジェクト"] = Name(Get<GameObject>("editingObject"));
            s["編集中のアセット"] = Name(Get<CableData>("editingAsset"));
            CableData w = Working;
            s["点"] = JsonUtility.ToJson(new Points { list = w.controlPoints });
            s["設定"] = JsonUtility.ToJson(w.settings);
            s["形"] = Vectors(w.positions) + "|" + Vectors(w.initialPositions) + "|" + Bools(w.anchorPinned) + "|" + Bools(w.userPinned);
            s["つなぐ先の記録"] = w.fromPath + " → " + w.toPath;
            s["スクリプトの指定"] = w.autoRouted + "/" + (string.IsNullOrEmpty(w.routeJson) ? "なし" : "あり");
            s["長さの自動"] = w.autoLength + "/" + w.lengthSlack.ToString("0.000", CultureInfo.InvariantCulture);
            s["手で直した印"] = w.shapeEdited.ToString();
            s["マテリアル"] = Name(w.material) + "/" + Name(w.connectorMaterial);
            for (int i = 0; i < watched.Length; i++)
            {
                Transform t = watched[i];
                s["見ている物" + (i + 1)] = t == null ? "(無し)" : Vector(t.position) + Vector(t.rotation.eulerAngles);
            }
            return s;
        }

        /// <summary>a と b で値の違う項目の名前（項目の並びの順）</summary>
        public static string Differences(Dictionary<string, string> a, Dictionary<string, string> b)
        {
            var names = new List<string>();
            foreach (var pair in a)
            {
                string other;
                if (!b.TryGetValue(pair.Key, out other) || other != pair.Value) names.Add(pair.Key);
            }
            return names.Count == 0 ? "なし" : string.Join("、", names.ToArray());
        }

        private static string Name(UnityEngine.Object o)
        {
            return o == null ? "(無し)" : o.name;
        }

        private static string Vector(Vector3 v)
        {
            return "(" + v.x.ToString("0.000", CultureInfo.InvariantCulture) + "," + v.y.ToString("0.000", CultureInfo.InvariantCulture) + "," +
                   v.z.ToString("0.000", CultureInfo.InvariantCulture) + ")";
        }

        private static string Vectors(Vector3[] values)
        {
            // Undo で戻すと、null の配列は空の配列になる。同じものとして扱う
            if (values == null) return "0:";
            var text = new StringBuilder();
            text.Append(values.Length).Append(':');
            foreach (Vector3 v in values) text.Append(Vector(v));
            return text.ToString();
        }

        private static string Bools(bool[] values)
        {
            if (values == null) return "";
            var text = new StringBuilder();
            foreach (bool b in values) text.Append(b ? '1' : '0');
            return text.ToString();
        }

        // ---- ウィンドウの中身への行き方 ----

        private object GetRaw(string name)
        {
            // 編集の状態と操作（runner を含む）は CableEditSession に、画面の部品（handles など）はウィンドウにある
            FieldInfo state = typeof(CableEditSession).GetField(name, FLAGS);
            if (state != null) return state.GetValue(window.Session);
            FieldInfo field = typeof(CableGeneratorWindow).GetField(name, FLAGS);
            if (field == null) throw new MissingFieldException("CableGeneratorWindow." + name);
            return field.GetValue(window);
        }

        private T Get<T>(string name)
        {
            return (T)GetRaw(name);
        }

        private void Call(string name, params object[] args)
        {
            MethodInfo method = typeof(CableEditSession).GetMethod(name, FLAGS);
            if (method == null) throw new MissingMethodException("CableEditSession." + name);
            try
            {
                method.Invoke(window.Session, args);
            }
            catch (TargetInvocationException e)
            {
                throw e.InnerException ?? e;
            }
        }
    }
}
#endif
