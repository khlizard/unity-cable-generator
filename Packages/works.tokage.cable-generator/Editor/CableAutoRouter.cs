#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TokageWorks
{
    /// <summary>
    /// つなぐ先に合わせてケーブルを作る・作り直す窓口。
    /// スクリプトからは Connect / ConnectAll で、端子 Transform の位置と向きから生成 → シミュレーション → Bake まで行う。
    /// ウィンドウでつなぐ先を指定して Bake したケーブルも、同じ Regenerate で作り直せる。
    /// 記録は CableData に残るので、機材を動かしたあとに作り直せる。
    /// </summary>
    public static class CableAutoRouter
    {
        /// <summary>ケーブル 1 本に何をしたか。成否は、返した文の中の言葉ではなく、これで見分ける</summary>
        public enum ResultKind
        {
            // 新しく作った（Connect）
            Made,
            // 形を作り直した
            Rebuilt,
            // 形を残して、端だけ寄せた
            Nudged,
            // 記録のパスを書き換えた（形はそのまま）
            Rewritten,
            // 変えるものが無かった
            Unchanged,
            // 対象外（Bake 済みでない、記録が無い）
            Skipped,
            // できなかった
            Failed,
            // 確認が要る変更なので、何も変えずに止めた
            Held,
        }

        /// <summary>ケーブル 1 本の結果</summary>
        public class Result
        {
            public GameObject cable;
            public ResultKind kind;
            /// <summary>1 行の文（これまで文字列で返していたものと同じ）</summary>
            public string line;
            /// <summary>理由や警告（無ければ null）</summary>
            public string message;

            public bool Failed => kind == ResultKind.Failed;
            /// <summary>ケーブルか記録を書き換えたか</summary>
            public bool Changed => kind == ResultKind.Made || kind == ResultKind.Rebuilt || kind == ResultKind.Nudged || kind == ResultKind.Rewritten;
            public override string ToString() => line;
        }

        /// <summary>まとめて実行した結果</summary>
        public class Report
        {
            public readonly List<Result> results = new List<Result>();
            /// <summary>確認で「やめる」を選んだ（または確かめる手段が無かった）ので、何も変えていない</summary>
            public bool cancelled;
            /// <summary>全部の文（これまで文字列で返していたものと同じ）</summary>
            public string text = "";

            public bool AnyFailed
            {
                get
                {
                    foreach (Result r in results) if (r.Failed) return true;
                    return false;
                }
            }
            /// <summary>やめておらず、失敗も無い</summary>
            public bool Ok => !cancelled && !AnyFailed;
            public override string ToString() => text;
        }

        private static Result Make(GameObject cable, ResultKind kind, string line, string message = null)
        {
            return new Result { cable = cable, kind = kind, line = line, message = message };
        }

        // ---------------------------------------------------------------
        // 接続
        // ---------------------------------------------------------------

        /// <summary>1 本つなぐ。失敗したら null を返し、message に理由を入れる（成功時の message は警告）。</summary>
        public static GameObject Connect(CableConnection c, string folder, Transform parent, out string message)
        {
            CableData working = Solve(c, null, out message);
            if (working == null) return null;
            try
            {
                string name = !string.IsNullOrEmpty(c.name) ? c.name : CableAssetBaker.DEFAULT_NAME;
                CableData asset;
                GameObject go = CableAssetBaker.BakeNew(working, folder, name, out asset);
                if (go == null)
                {
                    message = L.T("Bake できませんでした（フォルダを作れないか、形状がありません）。");
                    return null;
                }
                // BakeNew は working を丸ごと写して保存するので、記録も asset に入っている。念のため確かめて書き足す
                if (!asset.autoRouted || asset.routeJson != working.routeJson)
                {
                    asset.fromPath = working.fromPath;
                    asset.toPath = working.toPath;
                    asset.autoRouted = true;
                    asset.routeJson = working.routeJson;
                    EditorUtility.SetDirty(asset);
                    AssetDatabase.SaveAssetIfDirty(asset);
                }
                if (parent != null) go.transform.SetParent(parent, true);
                return go;
            }
            finally
            {
                Object.DestroyImmediate(working);
            }
        }

        /// <summary>
        /// 順につなぐ。collideWithPrevious が true なら、同じ呼び出しで作ったケーブルに一時的な MeshCollider を付け、
        /// 次のケーブルの衝突相手にする（終わったら必ず外す）。結果は 1 本 1 行で返す。
        /// </summary>
        public static string ConnectAll(CableConnection[] list, string folder, Transform parent, bool collideWithPrevious)
        {
            return ConnectAllReport(list, folder, parent, collideWithPrevious).text;
        }

        /// <summary>ConnectAll と同じことをして、1 本ごとの結果を返す</summary>
        public static Report ConnectAllReport(CableConnection[] list, string folder, Transform parent, bool collideWithPrevious)
        {
            var report = new Report();
            var sb = new StringBuilder();
            void Add(Result r)
            {
                report.results.Add(r);
                sb.AppendLine(r.line);
            }
            if (list == null)
            {
                report.results.Add(Make(null, ResultKind.Failed, L.T("list が null です。")));
                report.text = L.T("list が null です。");
                return report;
            }
            var colliders = new List<MeshCollider>();
            var layerBackups = new List<KeyValuePair<GameObject, int>>();
            // collideWithPrevious が false のときは、同じ呼び出しで作ったケーブルを、ほかのケーブルとの衝突の相手にもしない
            var ignoredHere = new List<GameObject>();
            try
            {
                for (int i = 0; i < list.Length; i++)
                {
                    CableConnection c = list[i];
                    string label = c != null && !string.IsNullOrEmpty(c.name) ? c.name : "#" + i;
                    if (c == null)
                    {
                        Add(Make(null, ResultKind.Failed, L.F("{0}: 指定が null です。", label)));
                        continue;
                    }
                    string message;
                    GameObject go;
                    try
                    {
                        go = Connect(c, folder, parent, out message);
                    }
                    catch (Exception e)
                    {
                        Add(Make(null, ResultKind.Failed, L.F("{0}: 例外 {1}: {2}", label, e.GetType().Name, e.Message), e.Message));
                        continue;
                    }
                    if (go == null)
                    {
                        Add(Make(null, ResultKind.Failed, L.F("{0}: 失敗 → {1}", label, message), message));
                        continue;
                    }

                    CableData asset;
                    float length = 0f;
                    if (CableAssetBaker.TryFindAsset(go, out asset)) length = asset.settings.cableLength;
                    var filter = go.GetComponent<MeshFilter>();
                    int verts = filter != null && filter.sharedMesh != null ? filter.sharedMesh.vertexCount : 0;
                    Add(Make(go, ResultKind.Made, L.F("{0}: 全長 {1:0.00} m, 頂点 {2}{3}", go.name, length, verts, (string.IsNullOrEmpty(message) ? "" : " | " + message)), message));

                    if (!collideWithPrevious && CableNeighbors.ignored.Add(go)) ignoredHere.Add(go);
                    if (collideWithPrevious && filter != null && filter.sharedMesh != null)
                    {
                        // 衝突レイヤーに入っていなければ、一時的に入っているレイヤーへ移す
                        int mask = new CableSettings().collisionMask;
                        if ((mask & (1 << go.layer)) == 0)
                        {
                            for (int layer = 0; layer < 32; layer++)
                            {
                                if ((mask & (1 << layer)) == 0) continue;
                                layerBackups.Add(new KeyValuePair<GameObject, int>(go, go.layer));
                                go.layer = layer;
                                break;
                            }
                        }
                        var col = go.AddComponent<MeshCollider>();
                        col.sharedMesh = filter.sharedMesh;
                        colliders.Add(col);
                        Physics.SyncTransforms();
                    }
                }
            }
            finally
            {
                foreach (MeshCollider col in colliders)
                {
                    if (col != null) Object.DestroyImmediate(col);
                }
                foreach (var pair in layerBackups)
                {
                    if (pair.Key != null) pair.Key.layer = pair.Value;
                }
                foreach (GameObject made in ignoredHere) CableNeighbors.ignored.Remove(made);
                if (colliders.Count > 0) Physics.SyncTransforms();
                report.text = sb.ToString();
            }
            return report;
        }

        // ---------------------------------------------------------------
        // 作り直し
        // ---------------------------------------------------------------

        /// <summary>作り直せるケーブルか（スクリプトの記録か、つなぐ先の記録がある）</summary>
        public static bool CanRegenerate(CableData asset)
        {
            return asset != null && (HasScriptRecord(asset) || asset.HasTerminalLink);
        }

        private static bool HasScriptRecord(CableData asset)
        {
            return asset.autoRouted && !string.IsNullOrEmpty(asset.routeJson);
        }

        // 端と端子のずれの見方（m・度）
        /// <summary>これ以下なら、端は端子に一致しているとみなす</summary>
        public const float END_TOLERANCE = 0.001f;
        public const float END_ANGLE_TOLERANCE = 1f;
        /// <summary>これ以上動く作り直しは、先に確認する</summary>
        public const float CONFIRM_DISTANCE = 0.01f;
        /// <summary>ここまでのずれは、形を残して端だけ寄せる。これを超えたら形を作り直す</summary>
        public const float NUDGE_DISTANCE = 0.05f;
        public const float NUDGE_ANGLE = 10f;

        /// <summary>ケーブルの端と、つなぐ先のずれ</summary>
        public class EndOffset
        {
            public Transform terminal;
            // ケーブルの端から端子までの距離 (m)
            public float distance;
            // 向きの差（度）。向き指定を使わない端では 0
            public float angle;
            /// <summary>端子がないか、端が端子に一致している</summary>
            public bool Matches => terminal == null || (distance <= END_TOLERANCE && angle <= END_ANGLE_TOLERANCE);
        }

        /// <summary>端と端子のずれを測る（data はワールド座標）。端子が null なら、ずれなし</summary>
        public static EndOffset MeasureEnd(CableData data, bool isStart, Transform terminal)
        {
            var offset = new EndOffset { terminal = terminal };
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
            ApplyTerminal(data, isStart, terminal);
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

        /// <summary>作り直しで何をするか</summary>
        public enum RegenerateKind
        {
            // 対象外（Bake 済みでない、端子の記録がない）
            Skip,
            // できない（端子が見つからない、など）
            Fail,
            // 端子が動いていないので、何もしない
            Unchanged,
            // ずれが小さいので、形を残して端だけ寄せる
            Nudge,
            // 形を作り直す
            Rebuild,
        }

        /// <summary>ケーブル 1 本を作り直す前の見立て。何も書き換えない</summary>
        public class RegeneratePlan
        {
            public GameObject cable;
            public CableData asset;
            public RegenerateKind kind;
            public Transform from;
            public Transform to;
            public EndOffset start = new EndOffset();
            public EndOffset end = new EndOffset();
            // つまんで直した形や、手で固定した点がある
            public bool handEdited;
            public string note;

            public string Label => cable != null ? cable.name : "(null)";
            public float MaxDistance => Mathf.Max(start.distance, end.distance);
            public float MaxAngle => Mathf.Max(start.angle, end.angle);
            /// <summary>実行の前に、人に確かめるべき変更か（形を作り直す、または端が 1 cm 以上動く）</summary>
            public bool NeedsConfirm => kind == RegenerateKind.Rebuild || (kind == RegenerateKind.Nudge && MaxDistance >= CONFIRM_DISTANCE);

            /// <summary>何が起きるかを 1 行で書く（確認のダイアログと点検の一覧に使う）</summary>
            public string Describe()
            {
                if (kind == RegenerateKind.Skip || kind == RegenerateKind.Fail) return L.F("{0}：{1}", Label, note);
                if (kind == RegenerateKind.Unchanged) return L.F("{0}：つなぐ先は動いていません", Label);
                var parts = new List<string>();
                DescribeEnd(parts, L.T("始点"), start);
                DescribeEnd(parts, L.T("終点"), end);
                string effect = kind == RegenerateKind.Nudge
                    ? L.T("形は残して、端だけ寄せます")
                    : (handEdited ? L.T("形を作り直します。手で直した形と固定は消えます") : L.T("形を作り直します"));
                return L.F("{0}：{1}（{2}）", Label, string.Join(L.T("、"), parts), effect);
            }

            private static void DescribeEnd(List<string> parts, string name, EndOffset offset)
            {
                if (offset.Matches) return;
                if (offset.distance > END_TOLERANCE)
                {
                    parts.Add(offset.distance >= 0.01f ? L.F("{0}が {1:0} cm 動きます", name, offset.distance * 100f) : L.F("{0}が {1:0.#} mm 動きます", name, offset.distance * 1000f));
                }
                if (offset.angle > END_ANGLE_TOLERANCE) parts.Add(L.F("{0}の向きが {1:0} 度変わります", name, offset.angle));
            }
        }

        /// <summary>
        /// 作り直す前に、端がどれだけ動くかを測って、何をするかを決める。何も書き換えない。
        /// つなぐ先が動いていなければ何もしない。ずれが小さければ形を残して端だけ寄せ、大きければ形を作り直す。
        /// </summary>
        public static RegeneratePlan Plan(GameObject bakedCable)
        {
            var plan = new RegeneratePlan { cable = bakedCable, kind = RegenerateKind.Skip };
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
            plan.kind = RegenerateKind.Fail;
            if (!string.IsNullOrEmpty(fromPath))
            {
                plan.from = FindTerminal(bakedCable.transform, fromPath, EndWorld(asset, bakedCable, true));
                if (plan.from == null)
                {
                    plan.note = L.F("始点のつなぐ先が見つかりません: {0}", fromPath);
                    return plan;
                }
            }
            if (!string.IsNullOrEmpty(toPath))
            {
                plan.to = FindTerminal(bakedCable.transform, toPath, EndWorld(asset, bakedCable, false));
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
            if (plan.start.Matches && plan.end.Matches) plan.kind = RegenerateKind.Unchanged;
            else if (asset.HasShape && plan.MaxDistance <= NUDGE_DISTANCE && plan.MaxAngle <= NUDGE_ANGLE) plan.kind = RegenerateKind.Nudge;
            else plan.kind = RegenerateKind.Rebuild;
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
            Result result = RegenerateReport(bakedCable, allowMove);
            message = result.message;
            return result.line;
        }

        /// <summary>Regenerate と同じことをして、結果を返す</summary>
        public static Result RegenerateReport(GameObject bakedCable, bool allowMove)
        {
            RegeneratePlan plan = Plan(bakedCable);
            if (plan.NeedsConfirm && !allowMove)
            {
                return Make(plan.cable, ResultKind.Held, L.F("{0}: 止めた → {1}", plan.Label, plan.Describe()), L.T("確認が要る変更なので、何も変えていません。"));
            }
            if (plan.kind == RegenerateKind.Nudge || plan.kind == RegenerateKind.Rebuild) CableBackup.Begin(L.F("作り直し: {0}", plan.Label));
            return Execute(plan);
        }

        /// <summary>見立てのとおりに実行する。上書きの前に、アセットを控えに加える（控えを始めるのは呼び出し側）</summary>
        private static Result Execute(RegeneratePlan plan)
        {
            string message = plan.note;
            string label = plan.Label;
            if (plan.kind == RegenerateKind.Skip) return Make(plan.cable, ResultKind.Skipped, L.F("{0}: スキップ → {1}", label, message), message);
            if (plan.kind == RegenerateKind.Fail) return Make(plan.cable, ResultKind.Failed, L.F("{0}: 失敗 → {1}", label, message), message);
            if (plan.kind == RegenerateKind.Unchanged)
            {
                return Make(plan.cable, ResultKind.Unchanged, L.F("{0}: 変更なし（つなぐ先は動いていません）", label), L.T("つなぐ先は動いていません。"));
            }

            CableData asset = plan.asset;
            CableData working;
            if (plan.kind == RegenerateKind.Nudge)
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
                working = Solve(c, asset, out message, plan.from, plan.to);
            }
            else
            {
                working = SolveFromAsset(asset, plan.cable, out message);
            }
            if (working == null) return Make(plan.cable, ResultKind.Failed, L.F("{0}: 失敗 → {1}", label, message), message);
            try
            {
                // 端の位置は端子の 1 か所だけで決める。ずれたままでは保存しない
                if (!MeasureEnd(working, true, plan.from).Matches || !MeasureEnd(working, false, plan.to).Matches)
                {
                    message = L.T("端をつなぐ先に合わせられませんでした。");
                    return Make(plan.cable, ResultKind.Failed, L.F("{0}: 失敗 → {1}", label, message), message);
                }
                CableBackup.Add(asset);
                if (!CableAssetBaker.BakeUpdate(working, asset, plan.cable))
                {
                    message = L.T("BakeUpdate に失敗しました。");
                    return Make(plan.cable, ResultKind.Failed, L.F("{0}: 失敗 → {1}", label, message), message);
                }
                string done = plan.kind == RegenerateKind.Nudge ? L.T("端だけ寄せた") : L.T("作り直した");
                return Make(plan.cable, plan.kind == RegenerateKind.Nudge ? ResultKind.Nudged : ResultKind.Rebuilt,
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
        public static Result RewritePathsReport(GameObject bakedCable, string oldPrefix, string newPrefix, bool exact = false)
        {
            string label = bakedCable != null ? bakedCable.name : "(null)";
            CableData asset;
            if (bakedCable == null || !CableAssetBaker.TryFindAsset(bakedCable, out asset)) return Make(bakedCable, ResultKind.Skipped, L.F("{0}: スキップ → Bake 済みのケーブルではありません。", label), L.T("Bake 済みのケーブルではありません。"));
            if (!CanRegenerate(asset)) return Make(bakedCable, ResultKind.Skipped, L.F("{0}: スキップ → つなぐ先の記録がありません。", label), L.T("つなぐ先の記録がありません。"));
            bool script = HasScriptRecord(asset);
            CableConnection c = script
                ? JsonUtility.FromJson<CableConnection>(asset.routeJson)
                : new CableConnection { fromPath = asset.fromPath, toPath = asset.toPath };
            if (c == null) return Make(bakedCable, ResultKind.Skipped, L.F("{0}: スキップ → 記録を読めませんでした。", label), L.T("記録を読めませんでした。"));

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
            if (!changed) return Make(bakedCable, ResultKind.Unchanged, L.F("{0}: 変更なし", label));

            Undo.RecordObject(asset, "Rewrite Cable Paths");
            asset.fromPath = c.fromPath;
            asset.toPath = c.toPath;
            if (script) asset.routeJson = JsonUtility.ToJson(c);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);

            var sb = new StringBuilder($"{label}: {c.fromPath} → {c.toPath}");
            if (!string.IsNullOrEmpty(c.fromPath) && FindTerminal(bakedCable.transform, c.fromPath) == null) sb.Append(L.T(" | 始点が見つかりません"));
            if (!string.IsNullOrEmpty(c.toPath) && FindTerminal(bakedCable.transform, c.toPath) == null) sb.Append(L.T(" | 終点が見つかりません"));
            return Make(bakedCable, ResultKind.Rewritten, sb.ToString());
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
        public static Report RegenerateUnderReport(Transform parent, Func<string, bool> confirm)
        {
            if (parent == null) return new Report { text = L.T("parent が null です。") };
            // 作り直しでメッシュを書き換えるので、先に対象を集めておく
            var targets = new List<GameObject>();
            foreach (MeshFilter filter in parent.GetComponentsInChildren<MeshFilter>(true))
            {
                CableData asset;
                if (CableAssetBaker.TryFindAsset(filter.gameObject, out asset) && CanRegenerate(asset)) targets.Add(filter.gameObject);
            }
            if (targets.Count == 0) return new Report { text = L.F("{0}: つなぐ先を記録したケーブルがありません。", parent.name) };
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
        public static Report RegenerateAllReport(List<GameObject> targets)
        {
            return RegenerateAllReport(targets, ConfirmByDialog);
        }

        /// <param name="confirm">確かめる内容を受け取り、進めてよければ true を返す。null なら、確認の要る変更があれば何もしない</param>
        public static Report RegenerateAllReport(List<GameObject> targets, Func<string, bool> confirm)
        {
            var report = new Report();
            // 先に全部を見立てる。ここでは何も書き換えない
            var plans = new List<RegeneratePlan>();
            var ask = new StringBuilder();
            bool anyChange = false;
            foreach (GameObject target in targets)
            {
                if (target == null) continue;
                RegeneratePlan plan = Plan(target);
                plans.Add(plan);
                anyChange |= plan.kind == RegenerateKind.Nudge || plan.kind == RegenerateKind.Rebuild;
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
                    Result result = Execute(plans[i]);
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
                RegeneratePlan plan = Plan(filter.gameObject);
                if (plan.kind == RegenerateKind.Unchanged) continue;
                off++;
                string line = plan.Describe();
                sb.AppendLine(line);
                Debug.LogWarning(L.F("ケーブルの点検: {0}", line), filter.gameObject);
            }
            string summary = L.F("つなぐ先を記録したケーブル {0} 本のうち、つなぐ先とずれているのは {1} 本です。", total, off);
            return off > 0 ? summary + "\n" + sb : summary;
        }

        // ---------------------------------------------------------------
        // つなぐ先
        // ---------------------------------------------------------------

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
            float roll = CableConnectorBuilder.ComputeRoll(-terminal.forward, terminal.up);
            CableConnectorType connector = s.ResolvedConnector(isStart);
            float currentRoll = isStart ? s.startConnectorRoll : s.endConnectorRoll;
            // L字のプラグ（DC・ミニプラグ）は丸いので、差し込み口の回転に決まりはない。回転（ケーブルの出る向き）は使う人が決める
            bool rollChanged = connector != CableConnectorType.None && !CableConnectorBuilder.IsLShaped(connector) &&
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

        // ---------------------------------------------------------------
        // パスの解決
        // ---------------------------------------------------------------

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

        // ---------------------------------------------------------------
        // 内部
        // ---------------------------------------------------------------

        /// <summary>
        /// 接続指定から作業用の CableData を作り、生成とシミュレーションまで進める。失敗したら null。
        /// 戻り値の CableData は呼び出し側が DestroyImmediate する。existing があればマテリアルを引き継ぐ。
        /// </summary>
        private static CableData Solve(CableConnection c, CableData existing, out string message)
        {
            return Solve(c, existing, out message, null, null);
        }

        /// <param name="knownFrom">つなぐ先が分かっているとき（保存したケーブルから探した結果）。null なら階層パスで探す</param>
        private static CableData Solve(CableConnection c, CableData existing, out string message, Transform knownFrom, Transform knownTo)
        {
            if (c == null)
            {
                message = L.T("指定が null です。");
                return null;
            }
            Transform from = knownFrom != null ? knownFrom : FindByPath(c.fromPath);
            if (from == null)
            {
                message = L.F("始点のつなぐ先が見つかりません: {0}", c.fromPath);
                return null;
            }
            Transform to = knownTo != null ? knownTo : FindByPath(c.toPath);
            if (to == null)
            {
                message = L.F("終点のつなぐ先が見つかりません: {0}", c.toPath);
                return null;
            }

            var warnings = new List<string>();
            CableData data = ScriptableObject.CreateInstance<CableData>();
            bool ok = false;
            try
            {
                CableSettings s;
                if (existing != null)
                {
                    // 作り直すときは、前に作ったときの設定（太さ・硬さ・端子・色など）をそのまま使い、経路と長さだけ決め直す。
                    // プリセットは作るときに読み込むだけ。ツールの更新でプリセットの中身が変わっても、作ったケーブルは変わらない
                    data.settings = existing.settings.Clone();
                    s = data.settings;
                }
                else
                {
                    s = data.settings;
                    // プリセット → 個別の上書きの順
                    if (!string.IsNullOrEmpty(c.preset))
                    {
                        CablePresets.Preset found = CablePresets.Find(c.preset);
                        if (found == null)
                        {
                            message = L.F("プリセットが見つかりません: {0}", c.preset);
                            return null;
                        }
                        found.Apply(s);
                    }
                    s.seed = c.seed;
                    if (c.diameter > 0f) s.diameter = c.diameter;
                    CableConnectorType type;
                    if (!string.IsNullOrEmpty(c.startConnector))
                    {
                        if (Enum.TryParse(c.startConnector, true, out type)) s.startConnector = type;
                        else warnings.Add(L.F("startConnector を読めません: {0}", c.startConnector));
                    }
                    if (!string.IsNullOrEmpty(c.endConnector))
                    {
                        if (Enum.TryParse(c.endConnector, true, out type)) s.endConnector = type;
                        else warnings.Add(L.F("endConnector を読めません: {0}", c.endConnector));
                    }
                    if (!string.IsNullOrEmpty(c.startCustomConnector))
                    {
                        CableConnectorDefinition definition = CableConnectorDefinition.Load(c.startCustomConnector);
                        if (definition != null) { s.startConnector = CableConnectorType.Custom; s.startCustomConnector = definition; }
                        else warnings.Add(L.F("startCustomConnector が見つかりません: {0}", c.startCustomConnector));
                    }
                    if (!string.IsNullOrEmpty(c.endCustomConnector))
                    {
                        CableConnectorDefinition definition = CableConnectorDefinition.Load(c.endCustomConnector);
                        if (definition != null) { s.endConnector = CableConnectorType.Custom; s.endCustomConnector = definition; }
                        else warnings.Add(L.F("endCustomConnector が見つかりません: {0}", c.endCustomConnector));
                    }
                    if (!string.IsNullOrEmpty(c.connectorColor))
                    {
                        CableConnectorColor color;
                        if (Enum.TryParse(c.connectorColor, true, out color)) s.connectorColor = color;
                        else warnings.Add(L.F("connectorColor を読めません: {0}", c.connectorColor));
                    }
                    if (!string.IsNullOrEmpty(c.color))
                    {
                        CableColor color;
                        if (Enum.TryParse(c.color, true, out color) && Enum.IsDefined(typeof(CableColor), color)) s.color = color;
                        else warnings.Add(L.F("color を読めません: {0}", c.color));
                    }
                    if (c.tripleCord) s.tripleCord = true;
                    if (c.tripleJackPitch > 0f) s.tripleJackPitch = c.tripleJackPitch;
                }
                s.Validate();

                // ---- 制御点 ----
                // 端点の向きは Transform の +Z（ケーブルが機材から出ていく向き）。
                // CableShapeInitializer.BuildSpans は direction を「端点から伸びていく向き」として使う
                var start = new CableControlPoint
                {
                    position = from.position,
                    pinned = true,
                    useDirection = c.useFromDirection,
                    direction = from.forward,
                };
                var end = new CableControlPoint
                {
                    position = to.position,
                    pinned = true,
                    useDirection = c.useToDirection,
                    direction = to.forward,
                };
                data.controlPoints.Add(start);
                if (c.waypoints != null)
                {
                    for (int i = 0; i < c.waypoints.Length; i++)
                    {
                        bool pinned = c.waypointPinned != null && i < c.waypointPinned.Length && c.waypointPinned[i];
                        CableFastenerType fastener = CableFastenerType.None;
                        if (c.waypointFastener != null && i < c.waypointFastener.Length && !string.IsNullOrEmpty(c.waypointFastener[i])
                            && !Enum.TryParse(c.waypointFastener[i], true, out fastener))
                        {
                            warnings.Add(L.F("waypointFastener[{0}] の「{1}」は使えません（Tape か Clip）。留めない中間点にしました。", i, c.waypointFastener[i]));
                        }
                        if (fastener != CableFastenerType.None)
                        {
                            Vector3 normal = c.waypointNormal != null && i < c.waypointNormal.Length ? c.waypointNormal[i] : Vector3.zero;
                            data.controlPoints.Add(CableFasten.Create(c.waypoints[i], normal, s.Radius, fastener));
                            continue;
                        }
                        data.controlPoints.Add(new CableControlPoint { position = c.waypoints[i], pinned = pinned });
                    }
                }
                data.controlPoints.Add(end);

                // 端子の roll。CableMeshBuilder.AddConnector は軸を「切った位置 → 端点」とするので、
                // 始点・終点とも軸 = 端点へ入っていく向き = -direction。
                if (s.ResolvedConnector(true) != CableConnectorType.None)
                    s.startConnectorRoll = CableConnectorBuilder.ComputeRoll(-from.forward, from.up);
                if (s.ResolvedConnector(false) != CableConnectorType.None)
                    s.endConnectorRoll = CableConnectorBuilder.ComputeRoll(-to.forward, to.up);

                // ---- 全長 ----
                float route = CableShapeInitializer.RouteLength(data.controlPoints, s);
                float wanted = route * (1f + Mathf.Max(0f, c.slack));
                // 留める点があれば、たるみは留めていない所にだけ足す（ウィンドウの「長さを自動で決める」と同じ決め方）
                if (CableFasten.Any(data.controlPoints)) wanted = CableShapeInitializer.AutoLength(s, data.controlPoints, c.slack);
                float minimum = CableShapeInitializer.MinimumLength(s, data.controlPoints);
                float lengthValue = wanted;
                if (c.length > 0f)
                {
                    lengthValue = c.length;
                    if (lengthValue < route)
                        warnings.Add(L.F("length {0:0.00} m が経路 {1:0.00} m より短いので引き上げました。", c.length, route));
                }
                if (lengthValue < minimum)
                {
                    if (c.length > 0f && lengthValue >= route)
                        warnings.Add(L.F("length {0:0.00} m は向き指定に足りないので {1:0.00} m に引き上げました。", c.length, minimum));
                    lengthValue = minimum;
                }
                s.cableLength = lengthValue;
                s.Validate();

                data.material = existing != null && existing.material != null ? existing.material : CableAssetBaker.GetDefaultMaterial();
                if (existing != null) data.connectorMaterial = existing.connectorMaterial;

                // 記録（BakeNew / BakeUpdate が CopyTo で asset へ写す）
                data.fromPath = c.fromPath;
                data.toPath = c.toPath;
                data.autoRouted = true;
                data.routeJson = JsonUtility.ToJson(c);

                string genMessage;
                if (!CablePipeline.Generate(data, out genMessage))
                {
                    message = L.F("生成できません: {0}", genMessage);
                    return null;
                }
                if (!string.IsNullOrEmpty(genMessage)) warnings.Add(genMessage);
                // 重い同期処理。1 本につき 1 回だけ呼ぶ
                CablePipeline.SimulateBlocking(data, -1, existing);
                ok = true;
                message = string.Join(" / ", warnings);
                return data;
            }
            finally
            {
                if (!ok) Object.DestroyImmediate(data);
            }
        }

        /// <summary>
        /// ウィンドウで作ったケーブルを、保存した設定と中間点のまま、両端だけ今の端子の位置に合わせて作り直す。
        /// 戻り値の CableData（ワールド座標）は呼び出し側が DestroyImmediate する。失敗したら null。
        /// </summary>
        private static CableData SolveFromAsset(CableData asset, GameObject bakedCable, out string message)
        {
            Transform from = null;
            Transform to = null;
            if (!string.IsNullOrEmpty(asset.fromPath))
            {
                from = FindTerminal(bakedCable != null ? bakedCable.transform : null, asset.fromPath, EndWorld(asset, bakedCable, true));
                if (from == null)
                {
                    message = L.F("始点のつなぐ先が見つかりません: {0}", asset.fromPath);
                    return null;
                }
            }
            if (!string.IsNullOrEmpty(asset.toPath))
            {
                to = FindTerminal(bakedCable != null ? bakedCable.transform : null, asset.toPath, EndWorld(asset, bakedCable, false));
                if (to == null)
                {
                    message = L.F("終点のつなぐ先が見つかりません: {0}", asset.toPath);
                    return null;
                }
            }

            CableData data = ScriptableObject.CreateInstance<CableData>();
            bool ok = false;
            try
            {
                CableAssetBaker.LoadToWorking(asset, bakedCable, data);
                if (data.controlPoints.Count < 2)
                {
                    message = L.T("制御点がありません。");
                    return null;
                }
                if (from != null) ApplyTerminal(data, true, from);
                if (to != null) ApplyTerminal(data, false, to);
                data.ApplyAutoLength();
                float lengthBefore;
                bool lengthened = EnsureLengthForTerminals(data, out lengthBefore);

                string genMessage;
                if (!CablePipeline.Generate(data, out genMessage))
                {
                    message = L.F("生成できません: {0}", genMessage);
                    return null;
                }
                CablePipeline.SimulateBlocking(data, -1, bakedCable);
                ok = true;
                message = genMessage;
                if (lengthened)
                {
                    string note = L.F("つなぐ先の向きに出すため、全長を {0:0.00} m から {1:0.00} m に延ばしました。", lengthBefore, data.settings.cableLength);
                    message = string.IsNullOrEmpty(message) ? note : note + " " + message;
                }
                return data;
            }
            finally
            {
                if (!ok) Object.DestroyImmediate(data);
            }
        }
    }
}
#endif
