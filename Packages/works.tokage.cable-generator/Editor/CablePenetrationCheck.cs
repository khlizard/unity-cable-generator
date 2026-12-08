#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ケーブルの中心線が、机や機材などの Collider を突き抜けていないかを調べる。
    /// なじませる計算は、物の中に入った点を近い側へ押し出すので、薄い天板を突き抜けた形はそのまま落ち着くことがある。
    /// 形は直さず、突き抜けている所を知らせるだけ（直すのは使う人：中間点を足すか、端を置き直す）。
    /// </summary>
    public static class CablePenetrationCheck
    {
        /// <summary>突き抜けている 1 か所</summary>
        public struct Hit
        {
            public Vector3 position;   // 突き抜けている区間の真ん中
            public string objectName;  // 突き抜けている物の名前
        }

        // 調べる点の数の上限（長いケーブルでも重くならないように）
        private const int MAX_SAMPLES = 4000;
        private static readonly Collider[] buffer = new Collider[8];

        /// <summary>
        /// 中心線を半径ごとに調べ、物の中に深く入っている区間を返す（続いている区間は 1 か所にまとめる）。
        /// 中心から半径の半分の球が物に触れたら、突き抜けとみなす（面に載っているだけなら、中心は面から半径ぶん離れている）。
        /// 両端の excludeStart・excludeEnd (m) は調べない（端子は機材の面に挿さっているのが正しい）
        /// </summary>
        public static List<Hit> Find(Vector3[] positions, CableSettings settings, float excludeStart, float excludeEnd)
        {
            var hits = new List<Hit>();
            if (positions == null || positions.Length < 2 || settings == null || settings.collisionMask == 0) return hits;
            float radius = settings.Radius;
            float total = 0f;
            for (int i = 1; i < positions.Length; i++) total += Vector3.Distance(positions[i - 1], positions[i]);
            if (total <= excludeStart + excludeEnd) return hits;
            float step = Mathf.Max(radius, total / MAX_SAMPLES, 0.001f);
            float probe = Mathf.Max(radius * 0.5f, 0.0005f);

            Physics.SyncTransforms();
            bool inside = false;
            float runStart = 0f;
            string runName = null;
            float travelled = 0f;
            for (int i = 1; i < positions.Length; i++)
            {
                Vector3 a = positions[i - 1];
                Vector3 b = positions[i];
                float length = Vector3.Distance(a, b);
                int count = Mathf.Max(1, Mathf.CeilToInt(length / step));
                for (int k = (i == 1 ? 0 : 1); k <= count; k++)
                {
                    float t = (float)k / count;
                    float s = travelled + length * t;
                    string name = null;
                    if (s >= excludeStart && s <= total - excludeEnd)
                    {
                        int found = Physics.OverlapSphereNonAlloc(Vector3.Lerp(a, b, t), probe, buffer, settings.collisionMask, QueryTriggerInteraction.Ignore);
                        if (found > 0) name = buffer[0].name;
                    }
                    if (name != null && !inside)
                    {
                        inside = true;
                        runStart = s;
                        runName = name;
                    }
                    else if (name == null && inside)
                    {
                        inside = false;
                        hits.Add(new Hit { position = PointAt(positions, (runStart + s) * 0.5f), objectName = runName });
                    }
                }
                travelled += length;
            }
            if (inside) hits.Add(new Hit { position = PointAt(positions, (runStart + total) * 0.5f), objectName = runName });
            return hits;
        }

        /// <summary>中心線の、始点から s (m) の位置</summary>
        private static Vector3 PointAt(Vector3[] positions, float s)
        {
            for (int i = 1; i < positions.Length; i++)
            {
                float length = Vector3.Distance(positions[i - 1], positions[i]);
                if (s <= length) return Vector3.Lerp(positions[i - 1], positions[i], length > 0f ? s / length : 0f);
                s -= length;
            }
            return positions[positions.Length - 1];
        }

        /// <summary>知らせる文。突き抜けが無ければ null</summary>
        public static string Describe(List<Hit> hits)
        {
            if (hits == null || hits.Count == 0) return null;
            var names = new List<string>();
            foreach (Hit hit in hits)
            {
                if (!names.Contains(hit.objectName)) names.Add(hit.objectName);
            }
            string what = names.Count == 1 ? $"「{names[0]}」" : $"「{names[0]}」など";
            return $"ケーブルが{what}を突き抜けています（{hits.Count} か所。Scene ビューの赤い印）。" +
                   "突き抜けている物の外側に中間点を足すか、端を置き直してください。";
        }
    }
}
#endif
