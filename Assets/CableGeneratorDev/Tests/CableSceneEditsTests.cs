#if UNITY_EDITOR
using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// Scene ビューでの書き換え（CableSceneEdits）を、Scene ビューなしで直接呼ぶテスト。
    /// どれも、書き換わることと、1 回の Undo で元に戻ることを確かめる。
    /// </summary>
    public class CableSceneEditsTests
    {
        private static readonly Vector3 START = new Vector3(70f, 0.3f, 70f);
        private static readonly Vector3 END = new Vector3(71.5f, 0.3f, 70f);

        private CableData data;
        private GameObject marker;

        [SetUp]
        public void SetUp()
        {
            marker = new GameObject("__CableSceneEditsMarker");
            data = ScriptableObject.CreateInstance<CableData>();
            data.hideFlags = HideFlags.DontSave;
            data.autoLength = true;
            data.controlPoints.Add(new CableControlPoint { position = START, pinned = true, useDirection = true, direction = Vector3.right });
            data.controlPoints.Add(new CableControlPoint { position = END, pinned = true, useDirection = true, direction = Vector3.left });
            data.ApplyAutoLength();
            string message;
            Assert.IsTrue(CablePipeline.Generate(data, out message), message);
        }

        [TearDown]
        public void TearDown()
        {
            if (data != null) UnityEngine.Object.DestroyImmediate(data);
            if (marker != null) UnityEngine.Object.DestroyImmediate(marker);
        }

        /// <summary>act で書き換わり、Undo の名前が name で、1 回の Undo で元に戻ること</summary>
        private void CheckUndo(string name, Action act)
        {
            // 操作が何も記録しなかったときに分かるよう、先に目印の記録を作っておく
            Undo.RecordObject(marker, "(none)");
            marker.name += "_";
            Undo.FlushUndoRecordObjects();
            Undo.IncrementCurrentGroup();
            string before = EditorJsonUtility.ToJson(data);
            act();
            Undo.FlushUndoRecordObjects();
            Assert.AreEqual(name, Undo.GetCurrentGroupName());
            Assert.AreNotEqual(before, EditorJsonUtility.ToJson(data), "書き換わっていない");
            Undo.PerformUndo();
            Assert.AreEqual(before, EditorJsonUtility.ToJson(data), "1 回の Undo で元に戻らない");
        }

        [Test]
        public void MovePoint_MovesOnlyTheCableEnd_AndTellsThatALinkedEndLeft()
        {
            var port = new GameObject("__CableSceneEditsPort").transform;
            try
            {
                port.position = END;
                bool? told = null;
                Vector3 moved = END + Vector3.forward * 0.3f;
                CheckUndo("Move Cable Point", () =>
                    Assert.IsTrue(CableSceneEdits.MovePoint(data, 1, moved, true, true, isStart => told = isStart)));
                Assert.AreEqual(false, told, "つないだ終点を動かしたら、終点が離れたと知らせる");
                Assert.AreEqual(END, port.position, "端を動かしても、つなぐ先は動かない");
                Assert.IsFalse(CableSceneEdits.MovePoint(data, 5, moved, false, false, null), "無い点は動かせない");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(port.gameObject);
            }
        }

        [Test]
        public void RotateEnd_TurnsTheDirection()
        {
            CableControlPoint cp = data.controlPoints[0];
            CheckUndo("Rotate Cable End", () => Assert.IsTrue(CableSceneEdits.RotateEnd(data, cp, cp.position + Vector3.forward)));
            Assert.IsFalse(CableSceneEdits.RotateEnd(data, data.controlPoints[0], data.controlPoints[0].position), "同じ所へは向けられない");
        }

        [Test]
        public void RollConnector_TurnsOnlyThatEnd()
        {
            float end = data.settings.endConnectorRoll;
            CheckUndo("Roll Cable Connector", () => CableSceneEdits.RollConnector(data, true, 45f));
            CableSceneEdits.RollConnector(data, true, 45f);
            Assert.AreEqual(45f, data.settings.startConnectorRoll);
            Assert.AreEqual(end, data.settings.endConnectorRoll);
        }

        [Test]
        public void PlacePoint_PlacesStartThenEndThenMiddle()
        {
            data.controlPoints.Clear();
            data.ClearShape();
            Assert.AreEqual(0, CableSceneEdits.PlacePoint(data, CableSceneEdits.PlaceKind.Start, START, Vector3.up));
            Assert.AreEqual(1, CableSceneEdits.PlacePoint(data, CableSceneEdits.PlaceKind.End, END, Vector3.up));
            Assert.AreEqual(2, data.controlPoints.Count);
            Vector3 middle = (START + END) * 0.5f + Vector3.forward * 0.2f;
            int index = -1;
            CheckUndo("Place Cable Point", () => index = CableSceneEdits.PlacePoint(data, CableSceneEdits.PlaceKind.AddPoint, middle, Vector3.up));
            Assert.AreEqual(1, index, "中間点は、始点と終点のあいだに入る");
            Assert.AreEqual(2, data.controlPoints.Count, "Undo で、足した点が消える");
        }

        [Test]
        public void AddWrap_AddsAWrapPoint()
        {
            Vector3 a = new Vector3(70.7f, 0f, 70f);
            Vector3 b = new Vector3(70.7f, 0.6f, 70f);
            int index = -1;
            CheckUndo("Add Cable Wrap", () => index = CableSceneEdits.AddWrap(data, a, b, 0.02f));
            index = CableSceneEdits.AddWrap(data, a, b, 0.02f);
            Assert.IsTrue(data.controlPoints[index].wrap);
        }

        [Test]
        public void MoveWrapEnd_MovesTheEndOfTheWrap()
        {
            int index = CableSceneEdits.AddWrap(data, new Vector3(70.7f, 0f, 70f), new Vector3(70.7f, 0.6f, 70f), 0.02f);
            Undo.FlushUndoRecordObjects();
            CableControlPoint cp = data.controlPoints[index];
            Vector3 moved = cp.wrapEnd + Vector3.up * 0.1f;
            CheckUndo("Move Cable Wrap", () => CableSceneEdits.MoveWrapEnd(data, data.controlPoints[index], moved));
        }

        [Test]
        public void MoveShape_DragsTheShape_ButNotALinkedEnd()
        {
            int middle = data.positions.Length / 2;
            float segment = Vector3.Distance(data.positions[0], data.positions[1]);
            Vector3 first = data.positions[0];
            CheckUndo("Move Cable", () => CableSceneEdits.MoveShape(data, middle, Vector3.up * 0.1f, segment, 0.15f, true, true));
            CableSceneEdits.MoveShape(data, middle, Vector3.up * 0.1f, segment, 0.15f, true, true);
            Assert.Greater(data.positions[middle].y, 0.3f);
            Assert.AreEqual(first, data.positions[0], "つないだ端は動かない");
        }
    }
}
#endif
