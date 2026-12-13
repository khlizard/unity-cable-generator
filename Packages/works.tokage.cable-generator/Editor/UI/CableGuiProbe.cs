#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ウィンドウのボタンが画面のどこに描かれたかを、外から調べるための記録。
    /// 操作を自動で再現する道具（紹介動画の撮影、画面のテスト）が使う。ふだんは何もしない。
    /// </summary>
    public static class CableGuiProbe
    {
        /// <summary>true の間だけ、描いた位置を記録する</summary>
        public static bool Enabled;

        // 目印の名前 → 画面上の位置（Unity のポイント単位。画素にするには EditorGUIUtility.pixelsPerPoint を掛ける）
        private static readonly Dictionary<string, Rect> rects = new Dictionary<string, Rect>();

        /// <summary>直前に GUILayout で描いたものの位置を、key の名前で記録する。OnGUI の中で、描いた直後に呼ぶ</summary>
        public static void Mark(string key)
        {
            if (!Enabled) return;
            Event e = Event.current;
            if (e == null || e.type != EventType.Repaint) return;
            rects[key] = GUIUtility.GUIToScreenRect(GUILayoutUtility.GetLastRect());
        }

        /// <summary>記録した位置を返す。まだ描かれていなければ false</summary>
        public static bool TryGet(string key, out Rect screenRect)
        {
            return rects.TryGetValue(key, out screenRect);
        }

        /// <summary>記録を消す（画面が切り替わったあと、古い位置を使わないため）</summary>
        public static void Clear()
        {
            rects.Clear();
        }
    }
}
#endif
