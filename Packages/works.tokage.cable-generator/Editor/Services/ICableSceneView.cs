#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>編集の操作が、Scene ビューの側に頼むこと（選択を外す、置くモードを変える、知らせを出す、印を出す）</summary>
    internal interface ICableSceneView
    {
        /// <summary>始点か終点を置いている途中か</summary>
        bool IsPlacingEnd { get; }
        /// <summary>終点を置いている途中か</summary>
        bool IsPlacingLastEnd { get; }
        /// <summary>始点を置くモードにする</summary>
        void PlaceStart();
        /// <summary>終点を置くモードにする</summary>
        void PlaceLastEnd();
        /// <summary>置くモードを終える（何も置いていない状態）</summary>
        void StopPlacing();
        void ClearSelection();      // selectedPoint = -1
        void ClearGrab();           // grabbedParticle = -1
        void ShowNotice(string text);
        List<Vector3> Penetrations { get; }
        List<string> PenetrationNames { get; }
        List<Vector3> Floats { get; }
    }
}
#endif
