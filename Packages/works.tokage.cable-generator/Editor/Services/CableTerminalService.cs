#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TokageWorks
{
    /// <summary>
    /// ケーブルの端とつなぐ先（端子）の対応づけと、記録したパスの解決。
    /// 公開の入口は CableAutoRouter に残してあり、ここへ転送する。
    /// </summary>
    public static class CableTerminalService
    {
        /// <summary>
        /// 端点をつなぐ先に合わせる（位置＝端点、+Z＝ケーブルが出ていく向き、+Y＝端子の上）。
        /// つなぐ先に従う端は、必ずつなぐ先の向きに出す（向き指定を ON にする。これだけでは「変わった」に数えない）。
        /// 位置・向き・回転のどれかが変わったら true。
        /// </summary>
        public static bool ApplyTerminal(CableData data, bool isStart, Transform terminal)
        {
            if (data == null || terminal == null) return false;
            // 始点は点が 1 つあれば、終点は 2 つ以上あれば合わせられる
            if (data.controlPoints.Count < (isStart ? 1 : 2)) return false;
            CableControlPoint cp = data.controlPoints[isStart ? 0 : data.controlPoints.Count - 1];
            CableSettings s = data.settings;
            // 古いケーブルには、向き指定が OFF のまま記録された端がある。OFF だと、つなぐ先を回しても形が変わらない
            cp.useDirection = true;
            Vector3 position = terminal.position;
            Vector3 direction = terminal.forward;
            // 端子の軸は「端点へ入っていく向き」= -direction（CableMeshBuilder.AddConnector と同じ規則）
            CableConnectorType connector = s.ResolvedConnector(isStart);
            float roll = CableConnectorBuilder.PortRoll(connector, -terminal.forward, terminal.up);
            float currentRoll = isStart ? s.startConnectorRoll : s.endConnectorRoll;
            // L字のプラグ（DC・ミニプラグ）は丸いので、差し込み口の回転に決まりはない。回転（ケーブルの出る向き）は使う人が決める。
            // AC アダプターは刃があるので、差し込み口の向きで決まる
            bool free = CableConnectorBuilder.IsLShaped(connector) && !CableConnectorBuilder.LExitFollowsPort(connector);
            bool rollChanged = connector != CableConnectorType.None && !free &&
                               Mathf.Abs(Mathf.DeltaAngle(currentRoll, roll)) > 0.01f;
            bool changed = (cp.position - position).sqrMagnitude > 1e-10f || Vector3.Angle(cp.direction, direction) > 0.01f || rollChanged;
            if (!changed) return false;
            cp.position = position;
            cp.direction = direction;
            if (rollChanged)
            {
                if (isStart) s.startConnectorRoll = roll;
                else s.endConnectorRoll = roll;
            }
            return true;
        }

        /// <summary>
        /// つなぐ先の向きにケーブルを出せるだけの全長があるか確かめ、足りなければ必要なぶんだけ延ばす（1 cm 単位に切り上げ）。
        /// 足りないままだと、生成は向きを使わずに形を作るので、つなぐ先を回しても何も変わらない。延ばしたら true。
        /// </summary>
        public static bool EnsureLengthForTerminals(CableData data, out float before)
        {
            before = data != null ? data.settings.cableLength : 0f;
            if (data == null || data.controlPoints.Count < 2) return false;
            if (CableShapeInitializer.DirectionShortage(data.settings, data.controlPoints) <= 0f) return false;
            float length = CableShapeInitializer.MinimumLength(data.settings, data.controlPoints);
            length = Mathf.Ceil(length * 100f - 1e-3f) / 100f;
            if (length <= data.settings.cableLength) return false;
            data.settings.cableLength = length;
            data.settings.Validate();
            return true;
        }

        /// <summary>シーンのルートからの階層パス（FindByPath で引ける形。同名の兄弟がいれば 名前[1] のように添字を付ける）</summary>
        public static string GetPath(Transform target)
        {
            if (target == null) return null;
            var parts = new List<string>();
            for (Transform t = target; t != null; t = t.parent)
            {
                int index = 0;
                if (t.parent != null)
                {
                    for (int i = 0; i < t.parent.childCount; i++)
                    {
                        Transform sibling = t.parent.GetChild(i);
                        if (sibling == t) break;
                        if (sibling.name == t.name) index++;
                    }
                }
                else
                {
                    foreach (GameObject root in t.gameObject.scene.GetRootGameObjects())
                    {
                        if (root.transform == t) break;
                        if (root.name == t.name) index++;
                    }
                }
                parts.Add(index > 0 ? $"{t.name}[{index}]" : t.name);
            }
            parts.Reverse();
            return string.Join("/", parts);
        }

        /// <summary>シーンのルートからパスをたどる（非アクティブも探す）。同名の兄弟は 名前[2] のように 0 始まりで選ぶ。</summary>
        public static Transform FindByPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string[] parts = path.Split('/');
            var candidates = new List<Transform>();
            for (int s = 0; s < SceneManager.sceneCount; s++)
            {
                Scene scene = SceneManager.GetSceneAt(s);
                if (!scene.isLoaded) continue;
                foreach (GameObject root in scene.GetRootGameObjects()) candidates.Add(root.transform);
            }
            Transform current = Pick(candidates, parts[0]);
            for (int i = 1; current != null && i < parts.Length; i++)
            {
                candidates.Clear();
                for (int k = 0; k < current.childCount; k++) candidates.Add(current.GetChild(k));
                current = Pick(candidates, parts[i]);
            }
            return current;
        }

        /// <summary>
        /// 保存したケーブルから見て、記録したつなぐ先を探す。
        /// 先に、ケーブルの親をさかのぼりながら、その下に記録の後ろの部分（「機材/差し込み口」など）があるかを見る。
        /// 機材とケーブルをまとめた親ごと、別の親の下へ移す・名前を変える・複製する、をしても、同じまとまりの中のつなぐ先が見つかる。
        /// 無ければ、シーンのいちばん上からの階層パスで探す（FindByPath）。
        /// 両方で別の物が見つかったときは、ケーブルの端（endWorld）に近いほうにする。端が分からなければ、まとまりの中のほう。
        /// cable が null なら FindByPath と同じ。
        /// </summary>
        public static Transform FindTerminal(Transform cable, string path, Vector3? endWorld = null)
        {
            if (string.IsNullOrEmpty(path)) return null;
            Transform absolute = FindByPath(path);
            Transform near = FindNear(cable, path);
            if (near == null || near == absolute) return absolute;
            if (absolute == null || endWorld == null) return near;
            Vector3 end = endWorld.Value;
            return (absolute.position - end).sqrMagnitude < (near.position - end).sqrMagnitude ? absolute : near;
        }

        /// <summary>保存したケーブルの端の位置（ワールド）。分からなければ null</summary>
        public static Vector3? EndWorld(CableData asset, GameObject cable, bool isStart)
        {
            if (asset == null || cable == null || asset.controlPoints == null || asset.controlPoints.Count < 2) return null;
            CableControlPoint cp = asset.controlPoints[isStart ? 0 : asset.controlPoints.Count - 1];
            return cable.transform.TransformPoint(cp.position);
        }

        /// <summary>ケーブルの親をさかのぼり、その下に path の後ろの部分があるかを見る。長く合うものを先に、近い親を先に探す</summary>
        private static Transform FindNear(Transform cable, string path)
        {
            if (cable == null || cable.parent == null) return null;
            string[] parts = path.Split('/');
            var candidates = new List<Transform>();
            for (int skip = 0; skip < parts.Length; skip++)
            {
                for (Transform ancestor = cable.parent; ancestor != null; ancestor = ancestor.parent)
                {
                    Transform current = ancestor;
                    for (int i = skip; current != null && i < parts.Length; i++)
                    {
                        candidates.Clear();
                        for (int k = 0; k < current.childCount; k++) candidates.Add(current.GetChild(k));
                        current = Pick(candidates, parts[i]);
                    }
                    if (current != null && current != cable && !current.IsChildOf(cable)) return current;
                }
            }
            return null;
        }

        private static Transform Pick(List<Transform> siblings, string segment)
        {
            string baseName = segment;
            int index = 0;
            Match m = Regex.Match(segment, @"^(.*)\[(\d+)\]$");
            if (m.Success)
            {
                baseName = m.Groups[1].Value;
                index = int.Parse(m.Groups[2].Value);
            }
            int count = 0;
            foreach (Transform t in siblings)
            {
                if (t.name != baseName) continue;
                if (count == index) return t;
                count++;
            }
            // 名前そのものが「xxx[1]」の場合に備え、添字なしの完全一致でも探す
            if (m.Success)
            {
                foreach (Transform t in siblings)
                {
                    if (t.name == segment) return t;
                }
            }
            return null;
        }
    }
}
#endif
