#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TokageWorks
{
    /// <summary>
    /// つなぐ先に合わせた、ケーブルの作り直し。
    /// 公開の入口は CableAutoRouter に残してあり、ここへ転送する。
    /// </summary>
    public static class CableRegenerator
    {
        /// <summary>作り直せるケーブルか（スクリプトの記録か、つなぐ先の記録がある）</summary>
        public static bool CanRegenerate(CableData asset)
        {
            return asset != null && (HasScriptRecord(asset) || asset.HasTerminalLink);
        }

        private static bool HasScriptRecord(CableData asset)
        {
            return asset.autoRouted && !string.IsNullOrEmpty(asset.routeJson);
        }

        /// <summary>端と端子のずれを測る（data はワールド座標）。端子が null なら、ずれなし</summary>
        public static CableAutoRouter.EndOffset MeasureEnd(CableData data, bool isStart, Transform terminal)
        {
            var offset = new CableAutoRouter.EndOffset { terminal = terminal };
            if (data == null || terminal == null || data.controlPoints.Count < 2) return offset;
            CableControlPoint cp = data.controlPoints[isStart ? 0 : data.controlPoints.Count - 1];
            offset.distance = Vector3.Distance(cp.position, terminal.position);
            // つなぐ先に従う端は、向き指定の ON/OFF に関係なく、つなぐ先の向きを記録している
            offset.angle = cp.direction.sqrMagnitude > 1e-8f ? Vector3.Angle(cp.direction, terminal.forward) : 0f;
            return offset;
        }

        /// <summary>
        /// つなぐ先を、ケーブルの端へ移す（ケーブルは変えない。data はワールド座標）。
        /// 向き指定を使う端では、端子の +Z もケーブルの出ていく向きに合わせる。Undo できる。
        /// </summary>
        public static void MoveTerminalToEnd(CableData data, bool isStart, Transform terminal)
        {
            if (data == null || terminal == null || data.controlPoints.Count < 2) return;
            CableControlPoint cp = data.controlPoints[isStart ? 0 : data.controlPoints.Count - 1];
            Undo.RecordObject(terminal, "Move Cable Terminal");
            terminal.position = cp.position;
            if (cp.useDirection && cp.direction.sqrMagnitude > 1e-8f && Vector3.Angle(cp.direction, terminal.forward) > 0.01f)
            {
                // 端子の上（+Y）がなるべく変わらないよう、今の向きからいちばん小さい回転で合わせる
                terminal.rotation = Quaternion.FromToRotation(terminal.forward, cp.direction) * terminal.rotation;
            }
        }

        /// <summary>
        /// 形を残したまま、端を端子へ寄せる（data はワールド座標）。端に近い粒子ほど大きく、離れるほど小さく動かす。
        /// 途中に固定した粒子があれば、そこから先は動かさない。
        /// </summary>
        public static void NudgeEnd(CableData data, bool isStart, Transform terminal)
        {
            if (data == null || terminal == null || data.controlPoints.Count < 2) return;
            CableControlPoint cp = data.controlPoints[isStart ? 0 : data.controlPoints.Count - 1];
            Vector3 delta = terminal.position - cp.position;
            CableTerminalService.ApplyTerminal(data, isStart, terminal);
            if (!data.HasShape || delta.sqrMagnitude < 1e-12f) return;
            int count = data.positions.Length;
            float length = 0f;
            for (int i = 1; i < count; i++) length += Vector3.Distance(data.positions[i - 1], data.positions[i]);
            float segLen = Mathf.Max(length / (count - 1), 1e-4f);
            float range = Mathf.Max(0.15f, delta.magnitude * 4f);
            bool moveInitial = data.initialPositions != null && data.initialPositions.Length == count;
            for (int k = 0; k < count; k++)
            {
                int index = isStart ? k : count - 1 - k;
                if (k > 0 && data.IsPinned(index)) break;
                float d = k * segLen / range;
                if (d > 2f) break;
                float w = Mathf.Exp(-2f * d * d);
                data.positions[index] += delta * w;
                // 曲げの静止形状も一緒に寄せる（なじませ直したときに、元の位置へ戻ろうとしないように）
                if (moveInitial) data.initialPositions[index] += delta * w;
            }
        }

        /// <summary>
        /// 作り直す前に、端がどれだけ動くかを測って、何をするかを決める。何も書き換えない。
        /// つなぐ先が動いていなければ何もしない。ずれが小さければ形を残して端だけ寄せ、大きければ形を作り直す。
        /// </summary>
        public static CableAutoRouter.RegeneratePlan Plan(GameObject bakedCable)
        {
            var plan = new CableAutoRouter.RegeneratePlan { cable = bakedCable, kind = CableAutoRouter.RegenerateKind.Skip };
            if (bakedCable == null || !CableAssetBaker.TryFindAsset(bakedCable, out plan.asset))
            {
                plan.note = L.T("Bake 済みのケーブルではありません。");
                return plan;
            }
            CableData asset = plan.asset;
            if (!CanRegenerate(asset))
            {
                plan.note = L.T("つなぐ先の記録がありません。");
                return plan;
            }
            string fromPath = asset.fromPath;
            string toPath = asset.toPath;
            if (HasScriptRecord(asset))
            {
                CableConnection c = JsonUtility.FromJson<CableConnection>(asset.routeJson);
                if (c == null)
                {
                    plan.note = L.T("記録を読めませんでした。");
                    return plan;
                }
                fromPath = c.fromPath;
                toPath = c.toPath;
            }
            plan.kind = CableAutoRouter.RegenerateKind.Fail;
            if (!string.IsNullOrEmpty(fromPath))
            {
                plan.from = CableTerminalService.FindTerminal(bakedCable.transform, fromPath, CableTerminalService.EndWorld(asset, bakedCable, true));
                if (plan.from == null)
                {
                    plan.note = L.F("始点のつなぐ先が見つかりません: {0}", fromPath);
                    return plan;
                }
            }
            if (!string.IsNullOrEmpty(toPath))
            {
                plan.to = CableTerminalService.FindTerminal(bakedCable.transform, toPath, CableTerminalService.EndWorld(asset, bakedCable, false));
                if (plan.to == null)
                {
                    plan.note = L.F("終点のつなぐ先が見つかりません: {0}", toPath);
                    return plan;
                }
            }

            // 保存した端（オブジェクトのローカル座標）をワールドへ出して、端子と比べる
            CableData world = ScriptableObject.CreateInstance<CableData>();
            try
            {
                CableAssetBaker.LoadToWorking(asset, bakedCable, world);
                if (world.controlPoints.Count < 2)
                {
                    plan.note = L.T("制御点がありません。");
                    return plan;
                }
                plan.start = MeasureEnd(world, true, plan.from);
                plan.end = MeasureEnd(world, false, plan.to);
            }
            finally
            {
                Object.DestroyImmediate(world);
            }
            plan.handEdited = asset.shapeEdited;
            if (asset.userPinned != null)
            {
                foreach (bool pinned in asset.userPinned) plan.handEdited |= pinned;
            }
            if (plan.start.Matches && plan.end.Matches) plan.kind = CableAutoRouter.RegenerateKind.Unchanged;
            else if (asset.HasShape && plan.MaxDistance <= CableAutoRouter.NUDGE_DISTANCE && plan.MaxAngle <= CableAutoRouter.NUDGE_ANGLE) plan.kind = CableAutoRouter.RegenerateKind.Nudge;
            else plan.kind = CableAutoRouter.RegenerateKind.Rebuild;
            return plan;
        }

        /// <summary>
        /// Bake 済みケーブルを、今の端子の位置に合わせてアセットを上書きする。
        /// つなぐ先が動いていなければ何もしない。端が 1 cm 以上動くとき（形を作り直すときも）は、何も変えずに止まる。
        /// 動かしてよいと分かっているときは、allowMove を true にして呼ぶ。
        /// </summary>
        public static string Regenerate(GameObject bakedCable, out string message)
        {
            return Regenerate(bakedCable, out message, false);
        }

        /// <param name="allowMove">true なら、端が大きく動く場合や形を作り直す場合も実行する</param>
        public static string Regenerate(GameObject bakedCable, out string message, bool allowMove)
        {
            CableAutoRouter.Result result = RegenerateReport(bakedCable, allowMove);
            message = result.message;
            return result.line;
        }

        /// <summary>Regenerate と同じことをして、結果を返す</summary>
        public static CableAutoRouter.Result RegenerateReport(GameObject bakedCable, bool allowMove)
        {
            CableAutoRouter.RegeneratePlan plan = Plan(bakedCable);
            if (plan.NeedsConfirm && !allowMove)
            {
                return CableAutoRouter.Make(plan.cable, CableAutoRouter.ResultKind.Held, L.F("{0}: 止めた → {1}", plan.Label, plan.Describe()), L.T("確認が要る変更なので、何も変えていません。"));
            }
            if (plan.kind == CableAutoRouter.RegenerateKind.Nudge || plan.kind == CableAutoRouter.RegenerateKind.Rebuild) CableBackup.Begin(L.F("作り直し: {0}", plan.Label));
            return Execute(plan);
        }

        /// <summary>見立てのとおりに実行する。上書きの前に、アセットを控えに加える（控えを始めるのは呼び出し側）</summary>
        private static CableAutoRouter.Result Execute(CableAutoRouter.RegeneratePlan plan)
        {
            string message = plan.note;
            string label = plan.Label;
            if (plan.kind == CableAutoRouter.RegenerateKind.Skip) return CableAutoRouter.Make(plan.cable, CableAutoRouter.ResultKind.Skipped, L.F("{0}: スキップ → {1}", label, message), message);
            if (plan.kind == CableAutoRouter.RegenerateKind.Fail) return CableAutoRouter.Make(plan.cable, CableAutoRouter.ResultKind.Failed, L.F("{0}: 失敗 → {1}", label, message), message);
            if (plan.kind == CableAutoRouter.RegenerateKind.Unchanged)
            {
                return CableAutoRouter.Make(plan.cable, CableAutoRouter.ResultKind.Unchanged, L.F("{0}: 変更なし（つなぐ先は動いていません）", label), L.T("つなぐ先は動いていません。"));
            }

            CableData asset = plan.asset;
            CableData working;
            if (plan.kind == CableAutoRouter.RegenerateKind.Nudge)
            {
                working = ScriptableObject.CreateInstance<CableData>();
                CableAssetBaker.LoadToWorking(asset, plan.cable, working);
                NudgeEnd(working, true, plan.from);
                NudgeEnd(working, false, plan.to);
                message = null;
            }
            else if (HasScriptRecord(asset))
            {
                CableConnection c = JsonUtility.FromJson<CableConnection>(asset.routeJson);
                // 経路の途中に自分自身が入らないよう、解くあいだは今のメッシュの衝突は考えない（コライダーを付けていないので影響しない）
                working = CableAutoRouter.Solve(c, asset, out message, plan.from, plan.to);
            }
            else
            {
                working = CableAutoRouter.SolveFromAsset(asset, plan.cable, out message);
            }
            if (working == null) return CableAutoRouter.Make(plan.cable, CableAutoRouter.ResultKind.Failed, L.F("{0}: 失敗 → {1}", label, message), message);
            try
            {
                // 端の位置は端子の 1 か所だけで決める。ずれたままでは保存しない
                if (!MeasureEnd(working, true, plan.from).Matches || !MeasureEnd(working, false, plan.to).Matches)
                {
                    message = L.T("端をつなぐ先に合わせられませんでした。");
                    return CableAutoRouter.Make(plan.cable, CableAutoRouter.ResultKind.Failed, L.F("{0}: 失敗 → {1}", label, message), message);
                }
                CableBackup.Add(asset);
                if (!CableAssetBaker.BakeUpdate(working, asset, plan.cable))
                {
                    message = L.T("BakeUpdate に失敗しました。");
                    return CableAutoRouter.Make(plan.cable, CableAutoRouter.ResultKind.Failed, L.F("{0}: 失敗 → {1}", label, message), message);
                }
                string done = plan.kind == CableAutoRouter.RegenerateKind.Nudge ? L.T("端だけ寄せた") : L.T("作り直した");
                return CableAutoRouter.Make(plan.cable, plan.kind == CableAutoRouter.RegenerateKind.Nudge ? CableAutoRouter.ResultKind.Nudged : CableAutoRouter.ResultKind.Rebuilt,
                    L.F("{0}: {1} 全長 {2:0.00} m{3}", label, done, asset.settings.cableLength, (string.IsNullOrEmpty(message) ? "" : " | " + message)), message);
            }
            finally
            {
                Object.DestroyImmediate(working);
            }
        }

        /// <summary>
        /// 端子を別の親へ移したあと、記録の端子パスの先頭 oldPrefix を newPrefix に置き換える。形は作り直さない。
        /// 置き換えた後のパスが見つからなければ警告を返す（記録は書き換える）。
        /// exact が true なら、パスの全体が oldPrefix と同じ端だけを置き換える（つなぐ先の名前を変えたとき。「Port」が「Port (1)」に当たらないように）。
        /// </summary>
        public static string RewritePaths(GameObject bakedCable, string oldPrefix, string newPrefix, bool exact = false)
        {
            return RewritePathsReport(bakedCable, oldPrefix, newPrefix, exact).line;
        }

        /// <summary>RewritePaths と同じことをして、結果を返す</summary>
        public static CableAutoRouter.Result RewritePathsReport(GameObject bakedCable, string oldPrefix, string newPrefix, bool exact = false)
        {
            string label = bakedCable != null ? bakedCable.name : "(null)";
            CableData asset;
            if (bakedCable == null || !CableAssetBaker.TryFindAsset(bakedCable, out asset)) return CableAutoRouter.Make(bakedCable, CableAutoRouter.ResultKind.Skipped, L.F("{0}: スキップ → Bake 済みのケーブルではありません。", label), L.T("Bake 済みのケーブルではありません。"));
            if (!CanRegenerate(asset)) return CableAutoRouter.Make(bakedCable, CableAutoRouter.ResultKind.Skipped, L.F("{0}: スキップ → つなぐ先の記録がありません。", label), L.T("つなぐ先の記録がありません。"));
            bool script = HasScriptRecord(asset);
            CableConnection c = script
                ? JsonUtility.FromJson<CableConnection>(asset.routeJson)
                : new CableConnection { fromPath = asset.fromPath, toPath = asset.toPath };
            if (c == null) return CableAutoRouter.Make(bakedCable, CableAutoRouter.ResultKind.Skipped, L.F("{0}: スキップ → 記録を読めませんでした。", label), L.T("記録を読めませんでした。"));

            bool changed = false;
            string Replace(string path)
            {
                if (string.IsNullOrEmpty(path) || !path.StartsWith(oldPrefix, StringComparison.Ordinal)) return path;
                if (exact && path.Length != oldPrefix.Length) return path;
                changed = true;
                return newPrefix + path.Substring(oldPrefix.Length);
            }
            c.fromPath = Replace(c.fromPath);
            c.toPath = Replace(c.toPath);
            if (!changed) return CableAutoRouter.Make(bakedCable, CableAutoRouter.ResultKind.Unchanged, L.F("{0}: 変更なし", label));

            Undo.RecordObject(asset, "Rewrite Cable Paths");
            asset.fromPath = c.fromPath;
            asset.toPath = c.toPath;
            if (script) asset.routeJson = JsonUtility.ToJson(c);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);

            var sb = new StringBuilder($"{label}: {c.fromPath} → {c.toPath}");
            if (!string.IsNullOrEmpty(c.fromPath) && CableTerminalService.FindTerminal(bakedCable.transform, c.fromPath) == null) sb.Append(L.T(" | 始点が見つかりません"));
            if (!string.IsNullOrEmpty(c.toPath) && CableTerminalService.FindTerminal(bakedCable.transform, c.toPath) == null) sb.Append(L.T(" | 終点が見つかりません"));
            return CableAutoRouter.Make(bakedCable, CableAutoRouter.ResultKind.Rewritten, sb.ToString());
        }

        /// <summary>
        /// parent（とその子孫）にある Bake 済みケーブルを、端子の位置に合わせる。1 本 1 行で返す。
        /// 端が 1 cm 以上動くものがあれば、先にダイアログで確かめる。
        /// </summary>
        public static string RegenerateUnder(Transform parent)
        {
            return RegenerateUnder(parent, ConfirmByDialog);
        }

        /// <param name="confirm">確かめる内容を受け取り、進めてよければ true を返す。null なら、確認の要る変更があれば何もしない</param>
        public static string RegenerateUnder(Transform parent, Func<string, bool> confirm)
        {
            return RegenerateUnderReport(parent, confirm).text;
        }

        /// <summary>RegenerateUnder と同じことをして、1 本ごとの結果を返す</summary>
        public static CableAutoRouter.Report RegenerateUnderReport(Transform parent, Func<string, bool> confirm)
        {
            if (parent == null) return new CableAutoRouter.Report { text = L.T("parent が null です。") };
            // 作り直しでメッシュを書き換えるので、先に対象を集めておく
            var targets = new List<GameObject>();
            foreach (MeshFilter filter in parent.GetComponentsInChildren<MeshFilter>(true))
            {
                CableData asset;
                if (CableAssetBaker.TryFindAsset(filter.gameObject, out asset) && CanRegenerate(asset)) targets.Add(filter.gameObject);
            }
            if (targets.Count == 0) return new CableAutoRouter.Report { text = L.F("{0}: つなぐ先を記録したケーブルがありません。", parent.name) };
            return RegenerateAllReport(targets, confirm);
        }

        /// <summary>roots とその子孫から、作り直せる Bake 済みケーブルを集める（重複なし）</summary>
        public static List<GameObject> CollectRegenerable(GameObject[] roots)
        {
            var result = new List<GameObject>();
            if (roots == null) return result;
            var done = new HashSet<int>();
            foreach (GameObject root in roots)
            {
                if (root == null) continue;
                foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!done.Add(filter.gameObject.GetInstanceID())) continue;
                    CableData asset;
                    if (CableAssetBaker.TryFindAsset(filter.gameObject, out asset) && CanRegenerate(asset)) result.Add(filter.gameObject);
                }
            }
            return result;
        }

        /// <summary>
        /// まとめて端子の位置に合わせる（進み具合を表示する）。1 本 1 行で返す。
        /// 端が 1 cm 以上動くものがあれば、先にダイアログで確かめる。作り直しの入口は、すべてここを通る。
        /// </summary>
        public static string RegenerateAll(List<GameObject> targets)
        {
            return RegenerateAll(targets, ConfirmByDialog);
        }

        /// <param name="confirm">確かめる内容を受け取り、進めてよければ true を返す。null なら、確認の要る変更があれば何もしない</param>
        public static string RegenerateAll(List<GameObject> targets, Func<string, bool> confirm)
        {
            return RegenerateAllReport(targets, confirm).text;
        }

        /// <summary>RegenerateAll と同じことをして、1 本ごとの結果を返す。確認の既定はダイアログ</summary>
        public static CableAutoRouter.Report RegenerateAllReport(List<GameObject> targets)
        {
            return RegenerateAllReport(targets, ConfirmByDialog);
        }

        /// <param name="confirm">確かめる内容を受け取り、進めてよければ true を返す。null なら、確認の要る変更があれば何もしない</param>
        public static CableAutoRouter.Report RegenerateAllReport(List<GameObject> targets, Func<string, bool> confirm)
        {
            var report = new CableAutoRouter.Report();
            // 先に全部を見立てる。ここでは何も書き換えない
            var plans = new List<CableAutoRouter.RegeneratePlan>();
            var ask = new StringBuilder();
            bool anyChange = false;
            foreach (GameObject target in targets)
            {
                if (target == null) continue;
                CableAutoRouter.RegeneratePlan plan = Plan(target);
                plans.Add(plan);
                anyChange |= plan.kind == CableAutoRouter.RegenerateKind.Nudge || plan.kind == CableAutoRouter.RegenerateKind.Rebuild;
                if (plan.NeedsConfirm) ask.AppendLine(plan.Describe());
            }
            if (ask.Length > 0 && (confirm == null || !confirm(ask.ToString().TrimEnd())))
            {
                report.cancelled = true;
                report.text = L.F("やめました。何も変えていません。\n{0}", ask);
                return report;
            }

            var sb = new StringBuilder();
            if (anyChange) CableBackup.Begin(L.F("作り直し {0} 本", plans.Count));
            try
            {
                for (int i = 0; i < plans.Count; i++)
                {
                    if (anyChange) EditorUtility.DisplayProgressBar(L.T("ケーブルを作り直しています"), plans[i].Label, (float)i / plans.Count);
                    CableAutoRouter.Result result = Execute(plans[i]);
                    report.results.Add(result);
                    sb.AppendLine(result.line);
                }
            }
            finally
            {
                if (anyChange) EditorUtility.ClearProgressBar();
                report.text = sb.ToString();
            }
            return report;
        }

        /// <summary>何が動くかを見せて確かめる。既定のボタン（Enter）は「やめる」</summary>
        private static bool ConfirmByDialog(string changes)
        {
            if (Application.isBatchMode) return false;
            // 題は、押したボタン（離れているケーブルを合わせ直す）と同じ言葉にする
            bool cancel = EditorUtility.DisplayDialog(L.T("離れているケーブルを合わせ直す"),
                L.F("保存済みのケーブルを、次のように上書きします。\n\n{0}", changes),
                L.T("やめる"), L.T("上書きする"));
            return !cancel;
        }

        /// <summary>
        /// 開いているシーンの全ケーブルで、端と端子のずれを測って一覧にする。何も直さない。
        /// ずれているケーブルは 1 本ずつ Console に出す（行を押すと、そのケーブルが選ばれる）。
        /// </summary>
        public static string InspectAll()
        {
            var sb = new StringBuilder();
            int total = 0;
            int off = 0;
            foreach (MeshFilter filter in Object.FindObjectsOfType<MeshFilter>(true))
            {
                CableData asset;
                if (!CableAssetBaker.TryFindAsset(filter.gameObject, out asset) || !CanRegenerate(asset)) continue;
                total++;
                CableAutoRouter.RegeneratePlan plan = Plan(filter.gameObject);
                if (plan.kind == CableAutoRouter.RegenerateKind.Unchanged) continue;
                off++;
                string line = plan.Describe();
                sb.AppendLine(line);
                Debug.LogWarning(L.F("ケーブルの点検: {0}", line), filter.gameObject);
            }
            string summary = L.F("つなぐ先を記録したケーブル {0} 本のうち、つなぐ先とずれているのは {1} 本です。", total, off);
            return off > 0 ? summary + "\n" + sb : summary;
        }
    }
}
#endif
