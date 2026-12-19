#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// 画面が聞くこと（押せるか・出す文）と、欄からの書き換え。
    /// ウィンドウの描画（CableGeneratorWindow.Gui.cs）は、ここへ聞いて、押されたらここを呼ぶ。
    /// ビューの状態（選んでいる点、置くモード、つまんだ粒子）とウィンドウの状態（詳細、留め具の種類・間隔）が要るものは、引数で受ける。
    /// </summary>
    internal sealed partial class CableEditSession
    {
        // 全長の行に出す「留めた間で足した長さ」。面が変わる所は物を調べて線を引くので重い。描くたびには計算せず、少し間をあける
        [System.NonSerialized] private float fastenExtraCache;
        [System.NonSerialized] private double fastenExtraTime = -1.0;
        [System.NonSerialized] private float fastenExtraLength;

        // つなぐ先の名前の [ ] から読んだ、合う端子の一覧（問い合わせのたびに入れ替える）
        private readonly List<CableConnectorType> portTypes = new List<CableConnectorType>();

        // ---------- 問い合わせ：上部・プリセット ----------

        /// <summary>上部に出す、いまの状態</summary>
        internal string Title => stage == Stage.Edit && editingAsset != null ? L.F("編集中：{0}", editingAsset.name) : L.T("新しいケーブル");

        /// <summary>いまの設定が、この置き方を選んだときの値と同じか（読み込んでも何も変わらないか）</summary>
        internal bool StyleMatches(CablePresets.Preset style)
        {
            CableSettings copy = working.settings.Clone();
            style.Apply(copy);
            return JsonUtility.ToJson(copy) == JsonUtility.ToJson(working.settings);
        }

        /// <summary>どちらの端にどの端子が付くか。置く順番（始点が先）を決める手がかりになる</summary>
        internal string ConnectorSummary(bool detailed)
        {
            CableSettings typeSettings = working.settings;
            string ends = typeSettings.HasConnector
                ? L.F("始点：{0}\n終点：{1}", typeSettings.ConnectorDisplayName(true), typeSettings.ConnectorDisplayName(false))
                : L.T("端子は付きません（線だけ）");
            // かんたんでは「3 本並び」の欄を出さないので、3 本並びのプリセットならここに書く
            if (!detailed && typeSettings.TripleCordActive) ends += L.T("\n黄・白・赤の 3 本が並んだケーブル");
            // 「カール」の欄も詳細だけなので、同じようにここに書く
            if (!detailed && typeSettings.coil) ends += L.T("\nカールしたケーブル");
            return ends;
        }

        /// <summary>全長の行に出す文。両端を置くまでは「—」。slack は、欄のたるみ（0〜2。OnGUI の途中では欄のほうが新しいことがあるので、引数で受ける）</summary>
        internal string LengthSummary(float slack)
        {
            // 両端を置くまでは、全長はまだ決まらない。たるみで足した長さも出す（たるみを変えたとき、どこがどれだけ変わるかの手がかり）
            string total = "—";
            if (working.controlPoints.Count >= 2)
            {
                // 点を順に結んだ長さ（巻きつけは螺旋の長さ）より、どれだけ長いか。
                // 全長が、端子をまっすぐ出すのに最低限要る長さで決まっているときは出さない（たるみ 0 % でも、端子のぶんが「たるみ」に見えるため）
                float route = CableShapeInitializer.RouteLength(working.controlPoints, working.settings);
                float minimum = CableShapeInitializer.MinimumLength(working.settings, working.controlPoints);
                float added = slack > 0f && working.settings.cableLength > minimum + 0.005f
                    ? working.settings.cableLength - route
                    : 0f;
                // 留めた所の長さも出す（「壁に 3 m」のつもりで作ると、全長は床へ下りるぶんだけ長くなる）
                float fastened = 0f;
                for (int i = 1; i < working.controlPoints.Count - 2; i++)
                {
                    if (CableFasten.IsValid(working.controlPoints, i) && CableFasten.IsValid(working.controlPoints, i + 1))
                    {
                        fastened += Vector3.Distance(working.controlPoints[i].position, working.controlPoints[i + 1].position);
                    }
                }
                // 留めた点と点の間で足した長さ（面をまたぐ曲がりと「留めた間の余り」）は、たるみと分けて出す。
                // まとめて「たるみ」と出すと、たるみ (%) を下げても数字が減らず、何の値か分からなくなる
                // 残り（端子をまっすぐ出すのに要る長さなど）は、今までどおり「たるみ」に入れる
                float byFasten = Mathf.Min(added, FastenExtraLengthCached());
                float bySlack = added - byFasten;
                var notes = new List<string>();
                if (fastened >= 0.005f) notes.Add(L.F("うち留めた所 {0:0.00} m", fastened));
                if (bySlack >= 0.005f) notes.Add(L.F("たるみ +{0:0.00} m", bySlack));
                if (byFasten >= 0.005f) notes.Add(L.F("留めた間 +{0:0.00} m", byFasten));
                total = $"{working.settings.cableLength:0.00} m" + (notes.Count > 0 ? L.F("（{0}）", string.Join(L.T("、"), notes.ToArray())) : "");
            }
            return total;
        }

        private float FastenExtraLengthCached()
        {
            double now = EditorApplication.timeSinceStartup;
            if (fastenExtraTime < 0.0 || now - fastenExtraTime > 0.5 || !Mathf.Approximately(fastenExtraLength, working.settings.cableLength))
            {
                fastenExtraCache = CableShapeInitializer.FastenExtraLength(working.settings, working.controlPoints);
                fastenExtraTime = now;
                fastenExtraLength = working.settings.cableLength;
            }
            return fastenExtraCache;
        }

        /// <summary>太さと硬さから決まる量の文（設定したループや蛇行が下限で大きくなっていれば、それも）</summary>
        internal string StiffnessInfo()
        {
            CableSettings s = working.settings;
            string text = L.F("宙に突き出して保てる長さの目安: 約 {0:0} cm　／　いちばんきつい曲げ半径: {1:0.0} cm", s.SelfSupportLength * 100f, s.MinBendRadius * 100f);
            if (s.EffectiveLoopRadius > s.loopRadius + 1e-4f)
            {
                text += L.F("\nこの太さと硬さでは小さく巻けないので、ループの半径は {0:0.00} m になります（設定は {1:0.00} m）。", s.EffectiveLoopRadius, s.loopRadius);
            }
            if (s.EffectiveMeanderWavelength > s.meanderWavelength + 1e-4f)
            {
                text += L.F("\n同じ理由で、蛇行の細かさは {0:0.00} m になります（設定は {1:0.00} m）。", s.EffectiveMeanderWavelength, s.meanderWavelength);
            }
            return text;
        }

        // ---------- 問い合わせ：両端と経路 ----------

        /// <summary>「始点と終点を入れ替える」を押せるか</summary>
        internal bool CanSwapEnds => !(working.controlPoints.Count < 2 || runner.IsRunning);

        private bool IsLinked(bool isStart)
        {
            return (isStart ? startTerminal : endTerminal) != null;
        }

        /// <summary>始点か終点の点。まだ置いていなければ null</summary>
        private CableControlPoint EndPoint(bool isStart)
        {
            var cps = working.controlPoints;
            bool exists = isStart ? cps.Count >= 1 : cps.Count >= 2;
            return exists ? cps[isStart ? 0 : cps.Count - 1] : null;
        }

        /// <summary>
        /// この端を、たたまずに開いておくか（知らせのある端は開いたままにする）。
        /// 保留中、つなぐ先が見つからない、登録した端子、L字、つなぐ先に合う端子と違う、のどれか
        /// </summary>
        internal bool EndNeedsOpen(bool isStart)
        {
            CableSettings s = working.settings;
            CableConnectorType connector = s.ResolvedConnector(isStart);
            Transform terminal = isStart ? startTerminal : endTerminal;
            bool linked = terminal != null;
            if (isStart ? holdStart : holdEnd) return true;
            if (!linked && !string.IsNullOrEmpty(isStart ? working.fromPath : working.toPath)) return true;
            if ((isStart ? s.startConnector : s.endConnector) == CableConnectorType.Custom) return true;
            if (CableConnectorBuilder.IsLShaped(connector)) return true;
            if (linked)
            {
                string expectedLabel;
                if (CablePort.TryExpected(terminal, portTypes, out expectedLabel) && !portTypes.Contains(isStart ? s.startConnector : s.endConnector)) return true;
            }
            return false;
        }

        /// <summary>たたんだ端の 1 行の文と、ツールチップ</summary>
        internal string EndSummary(bool isStart, out string tip)
        {
            CableSettings s = working.settings;
            CableConnectorType connector = s.ResolvedConnector(isStart);
            Transform terminal = isStart ? startTerminal : endTerminal;
            bool linked = terminal != null;
            string full = connector != CableConnectorType.None ? s.ConnectorDisplayName(isStart) : L.T("端子なし");
            // 1 行に収めるため、端子の名前の説明（「（機材の電源入口）」など）は外す。全部の名前はツールチップに出す
            string summary = connector != CableConnectorType.None ? s.ConnectorShortName(isStart) : full;
            summary += linked ? " → " + terminal.name : "";
            tip = linked ? L.F("{0} を、差し込み口（つなぐ先）「{1}」につないでいる", full, terminal.name) : L.F("{0}。差し込み口（つなぐ先）には、つないでいない", full);
            return summary;
        }

        /// <summary>読み込んだケーブルの端が、つなぐ先と離れているときの知らせ。small は、形を残して端だけ寄せられるほどの小さなずれか</summary>
        internal string HeldEndText(bool isStart, out bool small)
        {
            Transform terminal = isStart ? startTerminal : endTerminal;
            CableAutoRouter.EndOffset offset = CableAutoRouter.MeasureEnd(working, isStart, terminal);
            string amount = offset.distance >= 0.01f ? $"{offset.distance * 100f:0} cm" : $"{offset.distance * 1000f:0.#} mm";
            if (offset.angle > CableAutoRouter.END_ANGLE_TOLERANCE) amount += L.F("、向き {0:0} 度", offset.angle);
            small = offset.distance <= CableAutoRouter.NUDGE_DISTANCE && offset.angle <= CableAutoRouter.NUDGE_ANGLE;
            return L.F("つなぐ先と {0} 離れています。", amount);
        }

        /// <summary>
        /// つなぐ先に合う端子が決まっていて（名前の [ ]）、この端の端子がそれと違うときの知らせ。知らせが要らないときは false。
        /// swap は、端子の無い端をつないだとき、端子を足すより向きを入れ替えるほうが合うか
        /// </summary>
        internal bool PortMismatch(bool isStart, out string text, out CableConnectorType expected, out bool swap)
        {
            text = null;
            expected = CableConnectorType.None;
            swap = false;
            Transform terminal = isStart ? startTerminal : endTerminal;
            CableSettings s = working.settings;
            CableConnectorType connector = isStart ? s.startConnector : s.endConnector;
            // 登録した端子は、何に挿す形か分からないので何も言わない
            if (connector == CableConnectorType.Custom) return false;
            string label;
            if (!CablePort.TryExpected(terminal, portTypes, out label) || portTypes.Contains(connector)) return false;
            expected = portTypes[0];
            bool none = connector == CableConnectorType.None;
            // 片側だけに端子の付くケーブルで、端子の無い端をつないだ：端子を足すより、向きを入れ替えるほうが合う
            swap = none && portTypes.Contains(isStart ? s.endConnector : s.startConnector);
            text = L.F("このつなぐ先は {0} 用です。{1}", label, (none ? L.T("この端には端子が付いていません。") : L.F("いまの端子は {0} です。", CableConnectorBuilder.DisplayName(connector))));
            if (swap) text += L.T("端子の付いた端をつなぐなら、下の「始点と終点を入れ替える」を押します。");
            else text += L.F("右のボタンで、この端の端子が {0} になります。", CableConnectorBuilder.DisplayName(expected));
            return true;
        }

        /// <summary>L字の端子の「ケーブルの出る向き」が、この端で形を変えるか。床に寝かせた AC アダプターは、いつも刃を上にして寝るので変わらない</summary>
        internal bool LRollMatters(bool isStart, bool directionUsed)
        {
            return directionUsed || !CableConnectorBuilder.LExitFollowsPort(working.settings.ResolvedConnector(isStart));
        }

        /// <summary>最初の画面の「AI 用ガイド」のボタンに出す文。入っている所（プロジェクトからの場所）から作る</summary>
        internal static string AiGuideSummary(IReadOnlyList<string> installedFolders)
        {
            if (installedFolders == null || installedFolders.Count == 0) return L.T("入れていない（入れる先を選ぶ）");
            if (installedFolders.Count == 1)
            {
                foreach (CableAiGuide.Target target in CableAiGuide.TARGETS)
                    if (target.folder == installedFolders[0]) return L.F("{0} に入れてある", L.T(target.label));
                return L.F("{0} に入れてある", installedFolders[0]);
            }
            return L.F("{0} か所に入れてある", installedFolders.Count);
        }

        /// <summary>
        /// 言語の欄に出す名前。その言語の人が読めるよう、いまの言語に関係なく、その言語の文字で出す（訳さない）
        /// </summary>
        internal static string LanguageName(string language)
        {
            switch (language)
            {
                case L.AUTO: return "Auto / 自動";
                case L.JAPANESE: return "日本語";
                case "en": return "English";
                case "zh-CN": return "简体中文";
                case "zh-TW": return "繁體中文";
                case "ko": return "한국어";
                default: return language;
            }
        }

        /// <summary>床に寝かせた（向きを決めていない）L字の端の説明</summary>
        internal string LyingLNote(bool isStart)
        {
            if (CableConnectorBuilder.LExitFollowsPort(working.settings.ResolvedConnector(isStart)))
            {
                return L.T("床に置いた端では、本体は刃を上にして寝ます。コンセントや電源タップのつなぐ先に挿すと、本体が立ち、コードは本体の下から出ます。");
            }
            return L.T("床に寝かせた端では、プラグの頭の向きを回します。壁や機材の差し込み口に挿した端では、上・下・左・右で選べます。");
        }

        /// <summary>
        /// L字のプラグのケーブルが出る向きを、差し込み口を正面から見た上下左右（上・下・左・右の順）で選ぶための材料。
        /// targets は、それぞれの向き。on は、いまその向きか。
        /// 差し込み口が上か下を向いていて上下左右が決まらないときは、出さずに false を返す
        /// </summary>
        internal bool TryLExit(bool isStart, out Vector3[] targets, out bool[] on)
        {
            targets = null;
            on = null;
            CableControlPoint cp = EndPoint(isStart);
            if (cp == null) return false;
            if (cp.direction.sqrMagnitude < 1e-8f) return false;
            // 端子の軸は「端点へ入っていく向き」。差し込み口を正面から見る人は、この向きを見ている
            Vector3 axis = -cp.direction.normalized;
            if (Mathf.Abs(axis.y) > 0.9f) return false;
            Vector3 right = Vector3.Cross(Vector3.up, axis).normalized;
            CableSettings s = working.settings;
            Vector3 exit = CableConnectorBuilder.LExitDirection(axis, isStart ? s.startConnectorRoll : s.endConnectorRoll);
            targets = new[] { Vector3.up, Vector3.down, -right, right };
            on = new bool[targets.Length];
            for (int i = 0; i < targets.Length; i++) on[i] = Vector3.Dot(exit, targets[i]) > 0.95f;
            return true;
        }

        /// <summary>
        /// 端が、留めた道筋の終わり（始点なら始まり）より手前にあると、ケーブルが行き過ぎて戻る。
        /// 端を先に見当で置くので起きやすい。そうなっているか
        /// </summary>
        internal bool EndIsBehindRun(bool isStart)
        {
            int near;
            Vector3 normal;
            Vector3 run;
            return BehindRun(isStart, out near, out normal, out run);
        }

        private bool BehindRun(bool isStart, out int near, out Vector3 normal, out Vector3 run)
        {
            near = 0;
            normal = Vector3.zero;
            run = Vector3.zero;
            var cps = working.controlPoints;
            if (cps.Count < 4 || (isStart ? startTerminal : endTerminal) != null) return false;
            near = isStart ? 1 : cps.Count - 2;
            int next = isStart ? 2 : cps.Count - 3;
            if (!CableFasten.IsValid(cps, near) || !CableFasten.IsValid(cps, next)) return false;
            CableControlPoint endPoint = cps[isStart ? 0 : cps.Count - 1];
            normal = CableFasten.Normal(cps[near]);
            run = Vector3.ProjectOnPlane(cps[near].position - cps[next].position, normal);
            Vector3 toEnd = Vector3.ProjectOnPlane(endPoint.position - cps[near].position, normal);
            if (run.sqrMagnitude < 1e-6f || toEnd.magnitude < 0.1f || Vector3.Angle(run, toEnd) < 100f) return false;
            return true;
        }

        // ---------- 問い合わせ：留める ----------

        /// <summary>留める点の数</summary>
        internal int FastenCount
        {
            get
            {
                int count = 0;
                foreach (CableControlPoint cp in working.controlPoints) if (CableFasten.IsValid(cp)) count++;
                return count;
            }
        }

        /// <summary>
        /// 「留め具」の欄に出す種類。かんたんでは、このケーブルの留める点の留め具（先頭の点のもの）。
        /// 点によって違えば mixed になる。そうでなければ fallback（これから足す分）
        /// </summary>
        internal CableFastenerType FastenerShown(CableFastenerType fallback, bool detailed, out bool mixed)
        {
            var cps = working.controlPoints;
            bool hasAny = CableFasten.Any(cps);
            CableFastenerType shown = fallback;
            mixed = false;
            if (!detailed && hasAny)
            {
                bool first = true;
                foreach (CableControlPoint cp in cps)
                {
                    if (!CableFasten.IsValid(cp)) continue;
                    if (first) { shown = cp.fastener; first = false; }
                    else mixed |= cp.fastener != shown;
                }
            }
            return shown;
        }

        /// <summary>
        /// テープの色の欄を出すか。テープで留め始める前から選べるようにする（1 つ置くまで欄が出ないと、色を選べると分からない）。
        /// placingTape は、テープで留める点を置いている途中か
        /// </summary>
        internal bool UsesTape(bool placingTape)
        {
            bool tape = placingTape;
            foreach (CableControlPoint cp in working.controlPoints) tape |= CableFasten.IsValid(cp) && cp.fastener == CableFastenerType.Tape;
            return tape;
        }

        /// <summary>留める点が wanted 個にいちばん近くなる間隔（m）。写しの上で留め直して数える。current は、いまの間隔</summary>
        internal float IntervalForCount(int wanted, float current)
        {
            List<CableControlPoint> cps = working.controlPoints;
            CableSettings s = working.settings;
            float best = current;
            int bestDifference = int.MaxValue;
            // 広い間隔から試し、同じ近さなら狭いほう（留める数が多いほう）を選ぶ
            for (int cm = 500; cm >= 5; cm -= 5)
            {
                var copy = new List<CableControlPoint>(cps.Count);
                foreach (CableControlPoint cp in cps) copy.Add(cp.Clone());
                CableFasten.Respace(copy, s, cm / 100f,
                    (Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 hitNormal) =>
                        CableSceneQueries.ProbeSurface(s, from, direction, distance, out point, out hitNormal));
                int count = 0;
                foreach (CableControlPoint cp in copy) if (CableFasten.IsValid(cp)) count++;
                int difference = Mathf.Abs(count - wanted);
                if (difference <= bestDifference)
                {
                    bestDifference = difference;
                    best = cm / 100f;
                }
            }
            return best;
        }

        /// <summary>かんたんの「ほかの通し方」を開いたままにするか（使っているケーブルと、選んでいる途中は開く）。picking は、巻きつけか沿わせる相手を選んでいる途中か</summary>
        internal bool OtherRoutesUsed(bool picking)
        {
            var cps = working.controlPoints;
            bool otherUsed = picking;
            for (int i = 1; i < cps.Count - 1 && !otherUsed; i++) otherUsed = cps[i].wrap || CableFollow.IsValid(cps[i]);
            return otherUsed;
        }

        /// <summary>区間の行に出す、留めた面の向き（どの面の区間かを、行でも分かるようにする）</summary>
        internal string FaceLabel(CableControlPoint cp)
        {
            Vector3 faceNormal = cp.surfaceNormal;
            return faceNormal.sqrMagnitude < 1e-6f ? "" : faceNormal.y > 0.7f ? L.T("上の面") : faceNormal.y < -0.7f ? L.T("下の面") : L.T("横の面");
        }

        // ---------- 問い合わせ：仕上げ ----------

        /// <summary>形を作れる設定か。作れないときは、error に理由が入る</summary>
        internal bool Validate(out string error)
        {
            return CableShapeInitializer.Validate(working.settings, working.controlPoints, out error);
        }

        /// <summary>「重力でなじませる」を押せるか</summary>
        internal bool CanSimulate
        {
            get
            {
                string error;
                return Validate(out error);
            }
        }

        /// <summary>「別の形にする」「形を作り直す」を押せるか</summary>
        internal bool CanRebuild
        {
            get
            {
                string error;
                return Validate(out error) && !runner.IsRunning;
            }
        }

        /// <summary>「点をつまんで直す」を押せるか</summary>
        internal bool CanGrab => working.HasShape && !runner.IsRunning;

        /// <summary>「保存」を押せるか</summary>
        internal bool CanSave => working.HasShape && !runner.IsRunning;

        /// <summary>進み具合の行に出す文。形ができて、まだなじませていないときは、次に押すボタンを書く（押すまで突き抜けの有無も確かでない）</summary>
        internal string NextStepHint()
        {
            string status = StatusText;
            if (string.IsNullOrEmpty(status) && working.HasShape && !shapeSettled && !runner.IsRunning)
            {
                bool followed = false;
                foreach (CableControlPoint cp in working.controlPoints) followed |= CableFollow.IsValid(cp);
                // 沿わせた区間がずれると思って、押さずに保存する人がいた
                List<GameObject> offered = CurrentOffers();
                status = offered.Count > 0
                    ? L.F("先に、下の「{0}にケーブル用の Collider を付ける」を押してください（このままなじませると、すり抜けて落ちます）", OfferNames(offered))
                    : followed
                    ? L.T("次は「重力でなじませる」を押してください（物理演算で自然な形にします。沿わせた区間は動きません）")
                    : CableFasten.Any(working.controlPoints)
                        ? L.T("次は「重力でなじませる」を押してください（物理演算で自然な形にします。留めた所は動かず、留めた間が重さで少し緩みます）")
                        : L.T("次は「重力でなじませる」を押してください（物理演算で自然な形にします）");
            }
            return status;
        }

        /// <summary>新しく保存するとき、同じ名前があれば、付く名前を先に出す（今あるケーブルを上書きするのかと心配になるため）。出さないときは null</summary>
        internal string BakeNameNote()
        {
            string folder = string.IsNullOrEmpty(bakeFolder) ? CableAssetBaker.DEFAULT_FOLDER : bakeFolder.TrimEnd('/');
            string name = string.IsNullOrEmpty(bakeName) ? CableAssetBaker.DEFAULT_NAME : bakeName;
            if (!AssetDatabase.IsValidFolder(folder)) return null;
            string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + ".asset");
            string finalName = System.IO.Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrEmpty(finalName) || finalName == name) return null;
            // 名前の途中（「Cable 1」の空白）で折り返さないよう、名前の中の空白は折り返さない空白にする
            return L.F("同じ名前のケーブルがあるので、「{0}」として保存します（今あるケーブルは変わりません）。", finalName.Replace(' ', ' '));
        }

        /// <summary>つまんだ粒子 g を、固定したり外したりできるか（形が無い、範囲の外、端に固定された粒子はできない）</summary>
        internal bool CanPinParticle(int g)
        {
            bool valid = working.HasShape && g >= 0 && g < working.positions.Length;
            return !(!valid || (working.anchorPinned != null && working.anchorPinned[Mathf.Clamp(g, 0, working.anchorPinned.Length - 1)]));
        }

        /// <summary>つまんだ粒子 g を、固定しているか</summary>
        internal bool IsParticlePinned(int g)
        {
            bool valid = working.HasShape && g >= 0 && g < working.positions.Length;
            return valid && working.userPinned != null && working.userPinned[g];
        }

        /// <summary>頂点・ポリゴンの数と、全長の行</summary>
        internal string InfoLine()
        {
            float actual = CableMath.PolylineLength(working.positions, working.positions.Length);
            return L.F("頂点 {0:N0}　ポリゴン {1:N0}　全長 {2:0.00} m", stats.vertexCount, stats.triangleCount, actual);
        }

        /// <summary>粒子の数と、全長の設定の行（詳細だけ）</summary>
        internal string InfoDetailLine()
        {
            return L.F("粒子 {0:N0}　設定の全長 {1:0.000} m　最低限必要な長さ {2:0.000} m", working.positions.Length, working.settings.cableLength, CableShapeInitializer.RequiredLength(working.controlPoints, working.settings));
        }

        /// <summary>なじませたあとも突き抜けていれば、直す操作（中間点を足す）を出すか</summary>
        internal bool ShowPenetrationFix => scene.Penetrations.Count > 0 && shapeSettled && !runner.IsRunning && working.controlPoints.Count >= 2;

        // ---------- 書き換え：設定・プリセット・置き方 ----------

        /// <summary>欄で設定を変えたあと（ApplyModifiedProperties が true のとき）の更新。reshape は形から作り直す、remesh はメッシュだけ作り直す</summary>
        internal void OnSettingsEdited(bool reshape, bool remesh)
        {
            working.settings.Validate();
            working.lengthSlack = Mathf.Clamp(working.lengthSlack, 0f, 5f);
            serializedWorking.Update();
            changed = true;
            RefreshTypeIndex();
            if (reshape) RefreshShape();
            else if (remesh) UpdatePreview();
        }

        // 「カスタム」になる前に選んでいたプリセット（typeIndex と同じ数え方。0 は無い）
        [SerializeField] private int leftType;

        /// <summary>
        /// プリセットの欄の下に出す文。値を変えてプリセットから外れ、欄が「カスタム」に変わったときに、どのプリセットから外れたかを返す。
        /// 出すものが無ければ null（プリセットのまま、はじめからカスタム、自分でカスタムを選んだ）
        /// </summary>
        internal string TypeNote()
        {
            if (working == null) return null;
            if (typeIndex > 0)
            {
                leftType = typeIndex;
                return null;
            }
            if (leftType <= 0 || leftType > CablePresets.TYPES.Length) return null;
            return L.F("「{0}」から値を変えたので、「カスタム」になりました。ケーブルはそのまま使えます。プリセットを選び直すと、プリセットの値に戻ります。",
                L.T(CablePresets.TYPES[leftType - 1].name));
        }

        /// <summary>開いたケーブルや新しいケーブルでは、前のケーブルで外れたプリセットを持ち越さない</summary>
        internal void ForgetLeftType()
        {
            leftType = 0;
        }

        /// <summary>プリセットのメニューで選んだ値（typeIndex と同じ数え方。0 はカスタム）を当てる</summary>
        internal void ApplyType(int picked)
        {
            typeIndex = picked;
            // 自分で「カスタム」を選んだときは、理由を出さない
            if (picked == 0) leftType = 0;
            if (picked > 0)
            {
                Edit("Apply Cable Preset", () => CablePresets.TYPES[picked - 1].Apply(working.settings));
                RefreshShape();
            }
        }

        /// <summary>置き方のボタン</summary>
        internal void ApplyStyle(CablePresets.Preset style)
        {
            Edit("Apply Cable Preset", () => style.Apply(working.settings));
            RefreshShape();
        }

        // ---------- 書き換え：両端 ----------

        /// <summary>端が、留めた道筋の先（30 cm）へ動かせるなら動かす。面が無ければ知らせる</summary>
        internal void MoveEndAhead(bool isStart)
        {
            int near;
            Vector3 normal;
            Vector3 run;
            if (!BehindRun(isStart, out near, out normal, out run)) return;
            var cps = working.controlPoints;
            CableControlPoint endPoint = cps[isStart ? 0 : cps.Count - 1];
            string end = isStart ? L.T("始点") : L.T("終点");
            CableSettings s = working.settings;
            Vector3 surface = CableFasten.SurfacePoint(cps[near], s.Radius);
            Vector3 hit = Vector3.zero;
            Vector3 hitNormal = normal;
            bool found = false;
            foreach (float distance in new[] { 0.3f, 0.2f, 0.1f })
            {
                if (CableSceneQueries.ProbeSurface(s, surface + run.normalized * distance + normal * 0.05f, -normal, 0.1f, out hit, out hitNormal))
                {
                    found = true;
                    break;
                }
            }
            if (found)
            {
                Vector3 point = hit + hitNormal * s.Radius;
                Edit("Move Cable End", () => CableSceneEdits.PlaceEndpoint(working, endPoint, isStart, point, hitNormal));
                OnControlPointsChanged();
            }
            else ShowMessage(L.F("留めた道筋の先に面（Collider）が無いので、{0}を動かせません。「置き直す」で置いてください。", end), MessageType.Warning);
        }

        /// <summary>まっすぐ留めた所（run）の長さを length にする。fastenInterval が 0 より大きければ、留め直す</summary>
        internal void SetRunLength(Vector2Int run, float length, float fastenInterval)
        {
            var cps = working.controlPoints;
            CableSettings s = working.settings;
            CableFasten.SurfaceProbe probe = (Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 hitNormal) =>
                CableSceneQueries.ProbeSurface(s, from, direction, distance, out point, out hitNormal);
            bool done = false;
            Edit("Edit Cable Fasteners", () =>
            {
                done = CableFasten.SetRunLength(cps, run.x, run.y, length, s, probe);
                if (done && fastenInterval > 0f) CableFasten.Respace(cps, s, fastenInterval, probe);
            });
            scene.ClearSelection();
            if (done) OnControlPointsChanged();
            else ShowMessage(L.F("その長さ（{0:0.00} m）にはできません。ずらした先に、留める面（Collider）がありません。", length), MessageType.Warning);
        }

        /// <summary>つなぐ先が見つからない端の、つなぐ先の記録を消す</summary>
        internal void ClearRecordedTerminal(bool isStart)
        {
            Edit("Clear Cable Terminal", () =>
            {
                if (isStart) working.fromPath = null;
                else working.toPath = null;
            });
        }

        /// <summary>つなぐ先に従う端の位置を変える（つなぐ先そのものが動き、ケーブルが付いてくる）</summary>
        internal void MoveTerminal(bool isStart, Vector3 position)
        {
            Transform terminal = isStart ? startTerminal : endTerminal;
            Undo.RecordObject(terminal, "Move Cable Terminal");
            terminal.position = position;
            if (SyncTerminals()) RefreshShape();
        }

        /// <summary>つなぐ先に従わない端の位置を変える</summary>
        internal void SetEndPosition(bool isStart, Vector3 position)
        {
            CableControlPoint cp = EndPoint(isStart);
            Edit("Edit Cable Point", () =>
            {
                cp.position = position;
                cp.surfaceNormal = Vector3.zero;
            });
            OnControlPointsChanged();
        }

        /// <summary>「向きを指定」の ON/OFF</summary>
        internal void SetEndUseDirection(bool isStart, bool use)
        {
            CableControlPoint cp = EndPoint(isStart);
            CableSettings s = working.settings;
            bool linked = IsLinked(isStart);
            CableConnectorType connector = s.ResolvedConnector(isStart);
            Edit("Edit Cable Point", () =>
            {
                cp.useDirection = use;
                // 置いた面が分かっていれば、ON で面に垂直に、OFF で面に寝かせる
                if (!linked && cp.HasSurfaceNormal)
                {
                    if (use) cp.StandOnSurface(s.Radius, connector != CableConnectorType.None);
                    else cp.LayOnSurface(s.Radius);
                }
            });
            OnControlPointsChanged();
        }

        /// <summary>「面に垂直」：置いた面から、まっすぐ出る向きにする。端子の付いた端は、端子が面に挿さる位置に置く</summary>
        internal void StandEndOnSurface(bool isStart)
        {
            CableControlPoint cp = EndPoint(isStart);
            CableSettings s = working.settings;
            CableConnectorType connector = s.ResolvedConnector(isStart);
            Vector3 position = cp.position;
            Vector3 direction = cp.direction;
            bool useDirection = cp.useDirection;
            Edit("Edit Cable Point", () => cp.StandOnSurface(s.Radius, connector != CableConnectorType.None));
            OnControlPointsChanged();
            // もう垂直だった端では、押しても何も変わらない。効いたか分からないので、そう知らせる（警告が出ていれば、そちらを残す）
            bool same = useDirection && cp.useDirection && (cp.position - position).sqrMagnitude < 1e-10f && (cp.direction - direction).sqrMagnitude < 1e-10f;
            bool warned = !string.IsNullOrEmpty(message) && (messageType == MessageType.Warning || messageType == MessageType.Error);
            if (same && !warned)
            {
                ShowMessage(L.F("{0}は、もう面に垂直です。", isStart ? L.T("始点") : L.T("終点")), MessageType.Info);
            }
        }

        /// <summary>ケーブルが端から出ていく向き（ワールド座標）を変える</summary>
        internal void SetEndDirection(bool isStart, Vector3 direction)
        {
            CableControlPoint cp = EndPoint(isStart);
            Edit("Rotate Cable End", () => cp.direction = direction);
            OnControlPointsChanged();
        }

        /// <summary>つなぐ先に合う端子へ、この端の端子を変える</summary>
        internal void SetConnector(bool isStart, CableConnectorType expected)
        {
            CableSettings s = working.settings;
            Edit("Set Cable Connector", () =>
            {
                if (isStart) s.startConnector = expected;
                else s.endConnector = expected;
            });
            typeIndex = 0;
            RefreshShape();
        }

        /// <summary>L字のプラグのケーブルが出る向きを、target（TryLExit の向きのどれか）にする</summary>
        internal void SetLExit(bool isStart, Vector3 target)
        {
            CableControlPoint cp = EndPoint(isStart);
            Vector3 axis = -cp.direction.normalized;
            float roll = CableConnectorBuilder.ComputeRoll(axis, target);
            Edit("Turn Cable Plug", () =>
            {
                if (isStart) working.settings.startConnectorRoll = roll;
                else working.settings.endConnectorRoll = roll;
            });
            // 欄を通さない変更なので、Mark では作り直されない。ここで形を作り直す
            RefreshShape();
        }

        // ---------- 書き換え：留める ----------

        /// <summary>
        /// 「留め具」「間隔」の欄を変えたあと、留めてある点に当てる。
        /// typeToAll は、留める点すべての留め具を type にする。intervalChanged は、interval で留め直す。
        /// 「数」の欄から来たときは、wantedCount に入れた数、intervalBefore に前の間隔を渡す（間隔が変わった理由を知らせる）
        /// </summary>
        internal void ApplyFastenSettings(bool typeToAll, bool intervalChanged, CableFastenerType type, float interval, int wantedCount = 0, float intervalBefore = 0f)
        {
            var cps = working.controlPoints;
            CableSettings s = working.settings;
            int countBefore = FastenCount;
            Edit("Edit Cable Fasteners", () =>
            {
                if (typeToAll)
                {
                    foreach (CableControlPoint cp in cps)
                    {
                        if (CableFasten.IsValid(cp)) cp.fastener = type;
                    }
                }
                if (intervalChanged)
                {
                    CableFasten.Respace(cps, s, interval,
                        (Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 hitNormal) =>
                            CableSceneQueries.ProbeSurface(s, from, direction, distance, out point, out hitNormal));
                }
            });
            scene.ClearSelection();
            OnControlPointsChanged();
            if (intervalChanged)
            {
                int after = FastenCount;
                string note = null;
                if (wantedCount > 0)
                {
                    // 「数」を入れると「間隔」の欄も変わる。黙って変えると、変えたつもりのない値が変わったように見える
                    bool moved = Mathf.Abs(interval - intervalBefore) > 0.001f;
                    string how = moved
                        ? L.F("「間隔」を {0:0.#} cm から {1:0.#} cm に変えました。", intervalBefore * 100f, interval * 100f)
                        : L.F("「間隔」は {0:0.#} cm のままです。", interval * 100f);
                    note = after == wantedCount
                        ? L.F("留める点を {0} か所にするため、{1}", after, how)
                        : L.F("留める点は {0} か所にはできないので、いちばん近い {1} か所にしました（両端と角の留める点は残ります）。{2}", wantedCount, after, how);
                }
                else if (after != countBefore)
                {
                    note = L.F("「間隔」を変えたので、留める点は {0} か所から {1} か所になりました（両端と角の留める点は残ります）。", countBefore, after);
                }
                if (note != null)
                {
                    ShowMessage(string.IsNullOrEmpty(message) ? note : note + "\n" + message, string.IsNullOrEmpty(message) ? MessageType.Info : messageType);
                }
            }
        }

        /// <summary>中間点の行の「留め具」。なし以外にすると、近くの面を探して留める点にする</summary>
        internal void SetFastener(int index, CableFastenerType type)
        {
            CableControlPoint cp = working.controlPoints[index];
            Edit("Edit Cable Fastener", () => SetFastenerCore(cp, index, type));
            OnControlPointsChanged();
        }

        private void SetFastenerCore(CableControlPoint cp, int index, CableFastenerType type)
        {
            bool was = cp.fastener != CableFastenerType.None;
            cp.fastener = type;
            if (type == CableFastenerType.None || was) return;
            // 留める点にする：近くの面を探して、その面に留める。見つからなければ、上向きの面とみなす
            cp.pinned = true;
            var cps = working.controlPoints;
            Vector3 tangent = cps[index + 1].position - cps[index - 1].position;
            Vector3 normal = Vector3.zero;
            if (working.settings.environmentCollision && tangent.sqrMagnitude > 1e-8f)
            {
                normal = CableFollow.FindRestNormal(cp.position, tangent.normalized, working.settings.Radius, working.settings.collisionMask);
            }
            if (normal.sqrMagnitude < 1e-8f)
            {
                normal = Vector3.up;
                if (working.settings.environmentCollision && !working.settings.useFloorPlane)
                {
                    ShowMessage(L.T("近くに面が見つからなかったので、上向きの面に留めたものとして扱います。壁に留めるなら、点を消して「クリップで留める」で置き直してください。"), MessageType.Info);
                }
            }
            cp.surfaceNormal = normal;
            cp.surfacePoint = cp.position - normal * working.settings.Radius;
            cp.fastenDirection = Vector3.zero;
        }

        // ---------- 書き換え：中間点 ----------

        /// <summary>中間点の行の、位置と「固定」を変える</summary>
        internal void EditPoint(int index, Vector3 position, bool pinned)
        {
            CableControlPoint cp = working.controlPoints[index];
            bool fastened = CableFasten.IsValid(cp);
            Edit("Edit Cable Point", () =>
            {
                cp.position = position;
                cp.pinned = pinned;
                // 留める点は、面からの位置を取り直す（面の向きはそのまま）
                if (fastened) cp.surfacePoint = position - CableFasten.Normal(cp) * working.settings.Radius;
            });
            OnControlPointsChanged();
        }

        /// <summary>中間点が、なじませるあいだケーブルをどれだけ引き留めるか</summary>
        internal enum PointHold
        {
            /// <summary>はじめの形を寄せるだけ</summary>
            Guide,
            /// <summary>なじませるあいだも引き寄せる（重さや机に負ければ離れる）</summary>
            Pull,
            /// <summary>必ず通る</summary>
            Fixed,
        }

        internal static PointHold HoldOf(CableControlPoint cp)
        {
            return cp.pinned ? PointHold.Fixed : cp.pull > 0f ? PointHold.Pull : PointHold.Guide;
        }

        /// <summary>選んでいる段の、1 行の説明</summary>
        internal static string HoldNote(PointHold hold)
        {
            switch (hold)
            {
                case PointHold.Pull: return L.T("なじませるあいだ、ケーブルをこの点へ引き寄せます。重さや机に負けると、点から離れます。");
                case PointHold.Fixed: return L.T("ケーブルは必ずこの点を通ります。");
                default: return L.T("はじめの形をこの点へ寄せるだけです。なじませると、点から離れます。");
            }
        }

        /// <summary>中間点の「ガイド・引き寄せる・固定」を切り替える。引き寄せる強さは、前に決めた値があればそれを使う</summary>
        internal void SetPointHold(int index, PointHold hold)
        {
            CableControlPoint cp = working.controlPoints[index];
            Edit("Edit Cable Point", () =>
            {
                cp.pinned = hold == PointHold.Fixed;
                // 固定にしても強さは消さない（引き寄せるに戻したとき、前の強さで始まる）
                if (hold == PointHold.Pull && cp.pull <= 0f) cp.pull = CableControlPoint.DEFAULT_PULL;
                if (hold == PointHold.Guide) cp.pull = 0f;
            });
            OnControlPointsChanged();
        }

        /// <summary>引き寄せる強さ（1〜100 %）を変える</summary>
        internal void SetPointPullPercent(int index, float percent)
        {
            CableControlPoint cp = working.controlPoints[index];
            Edit("Edit Cable Point", () => cp.pull = Mathf.Clamp(percent, 1f, 100f) / 100f);
            OnControlPointsChanged();
        }

        /// <summary>Scene ビューで回した留め具の向きをやめて、前後の点から決める向きに戻す</summary>
        internal void ResetFastenerDirection(int index)
        {
            CableControlPoint cp = working.controlPoints[index];
            Edit("Reset Cable Fastener Direction", () => cp.fastenDirection = Vector3.zero);
            OnControlPointsChanged();
        }

        /// <summary>index から count 個の点を消す</summary>
        internal void RemovePoints(int index, int count)
        {
            var cps = working.controlPoints;
            Edit("Remove Cable Point", () => cps.RemoveRange(index, count));
            scene.ClearSelection();
            OnControlPointsChanged();
        }

        /// <summary>かんたんの巻きつけの行：巻き数と逆回り</summary>
        internal void SetWrapTurns(int index, float turns, bool reverse)
        {
            CableControlPoint cp = working.controlPoints[index];
            Edit("Edit Cable Wrap", () => cp.wrapTurns = Mathf.Max(turns, 0.25f) * (reverse ? -1f : 1f));
            OnControlPointsChanged();
        }

        /// <summary>詳細の巻きつけの設定（巻き終わりの位置、巻き数、不ぞろい、棒の半径、巻き始めの角度）</summary>
        internal void EditWrap(int index, Vector3 end, float turns, bool reverse, float jitter, float radiusMm, bool valid, float angle, float nextAngle)
        {
            CableControlPoint cp = working.controlPoints[index];
            Edit("Edit Cable Wrap", () =>
            {
                cp.wrapEnd = end;
                cp.wrapTurns = Mathf.Max(turns, 0.25f) * (reverse ? -1f : 1f);
                cp.wrapJitter = jitter;
                cp.wrapRadius = Mathf.Clamp(radiusMm, 0f, 2000f) / 1000f;
                if (valid && !Mathf.Approximately(nextAngle, angle)) CableWrap.SetStartAngle(cp, nextAngle);
            });
            OnControlPointsChanged();
        }

        // ---------- 書き換え：保存先・固定 ----------

        /// <summary>「…」で選んだフォルダ（絶対パス）を保存先にする。Assets の外なら知らせる。選んでいなければ何もしない</summary>
        internal bool TrySetBakeFolder(string picked)
        {
            if (string.IsNullOrEmpty(picked)) return false;
            string dataPath = Application.dataPath.Replace('\\', '/');
            picked = picked.Replace('\\', '/');
            if (picked.StartsWith(dataPath))
            {
                bakeFolder = "Assets" + picked.Substring(dataPath.Length);
                return true;
            }
            ShowMessage(L.T("保存先はこのプロジェクトの Assets フォルダの中から選んでください。"), MessageType.Warning);
            return false;
        }

        /// <summary>つまんだ粒子 g の固定を、切り替える</summary>
        internal void TogglePin(int g)
        {
            bool pinned = IsParticlePinned(g);
            Undo.RecordObject(working, "Pin Cable Particle");
            if (working.userPinned == null || working.userPinned.Length != working.positions.Length)
            {
                working.userPinned = new bool[working.positions.Length];
            }
            working.userPinned[g] = !pinned;
            SceneView.RepaintAll();
        }

        /// <summary>固定をすべて解除する</summary>
        internal void UnpinAll()
        {
            Undo.RecordObject(working, "Unpin Cable Particles");
            if (working.HasShape) working.userPinned = new bool[working.positions.Length];
            SceneView.RepaintAll();
        }
    }
}
#endif
