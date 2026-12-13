#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// Scene ビューの操作で、ケーブルのデータを書き換える処理。Undo の記録と、そのあとの書き換えをひとまとめにする。
    /// ウィンドウや Scene ビューが無くても、呼べる。
    /// </summary>
    internal static class CableSceneEdits
    {
        /// <summary>クリックで置く点の種類</summary>
        internal enum PlaceKind
        {
            None,
            Start,
            End,
            AddPoint,
        }

        /// <summary>巻きつけの巻き終わりを、動かした先へ移す</summary>
        internal static void MoveWrapEnd(CableData data, CableControlPoint cp, Vector3 movedEnd)
        {
            Undo.RecordObject(data, "Move Cable Wrap");
            cp.wrapEnd = movedEnd;
        }

        /// <summary>
        /// 選んだ点を、矢印で動かした先へ移す。つなぐ先（差し込み口）につないだ端でも、動くのはケーブルの端だけで、
        /// つなぐ先の Transform には触らない（lockedEndMoved で、つなぐ先につないだ端を動かしたことだけを伝える）。
        /// 点の番号が範囲外なら何もせず false
        /// </summary>
        internal static bool MovePoint(CableData data, int index, Vector3 moved, bool startLocked, bool endLocked, Action<bool> lockedEndMoved)
        {
            List<CableControlPoint> cps = data.controlPoints;
            if (index < 0 || index >= cps.Count) return false;
            CableControlPoint cp = cps[index];
            bool isStart = index == 0;
            bool isEnd = index == cps.Count - 1 && cps.Count > 1;
            Undo.RecordObject(data, "Move Cable Point");
            if (((isStart && startLocked) || (isEnd && endLocked)) && lockedEndMoved != null) lockedEndMoved(isStart);
            if (CableFasten.IsValid(cps, index))
            {
                // 留める点は、動かした先の面に乗せ直す（面から離さない）
                Reseat(cp, moved, data.settings);
            }
            else
            {
                cp.position = moved;
                // 動かしたら、置いたときの面の法線はもう当てにならない
                cp.surfaceNormal = Vector3.zero;
            }
            return true;
        }

        /// <summary>留める点を、動かした先の面に乗せ直す。近くに面が無ければ、位置だけ動かす</summary>
        private static void Reseat(CableControlPoint cp, Vector3 moved, CableSettings settings)
        {
            Vector3 normal = CableFasten.Normal(cp);
            Vector3 hit;
            Vector3 hitNormal;
            if (CableSceneQueries.ProbeSurface(settings, moved + normal * 0.1f, -normal, 0.3f, out hit, out hitNormal))
            {
                cp.surfaceNormal = hitNormal;
                cp.surfacePoint = hit;
                cp.position = hit + hitNormal * settings.Radius;
            }
            else
            {
                cp.position = moved;
                cp.surfaceNormal = normal;
                cp.surfacePoint = moved - normal * settings.Radius;
            }
        }

        /// <summary>留める点の、ケーブルが通る向きを、回した向きにする</summary>
        internal static void TurnFastener(CableData data, CableControlPoint cp, Vector3 normal, Quaternion turned)
        {
            Undo.RecordObject(data, "Turn Cable Fastener");
            cp.fastenDirection = Vector3.ProjectOnPlane(turned * Vector3.forward, normal).normalized;
        }

        /// <summary>端点からケーブルが出ていく向きを、矢印の先を動かした先へ向ける。向きが決まらないほど近ければ何もせず false</summary>
        internal static bool RotateEnd(CableData data, CableControlPoint cp, Vector3 movedTip)
        {
            Vector3 d = movedTip - cp.position;
            if (d.sqrMagnitude <= 1e-8f) return false;
            Undo.RecordObject(data, "Rotate Cable End");
            cp.direction = d.normalized;
            return true;
        }

        /// <summary>端子の回転（始点か終点の、端子の向きの角度）を変える</summary>
        internal static void RollConnector(CableData data, bool isStart, float next)
        {
            CableSettings s = data.settings;
            Undo.RecordObject(data, "Roll Cable Connector");
            if (isStart) s.startConnectorRoll = next;
            else s.endConnectorRoll = next;
        }

        /// <summary>
        /// 留める点を足すとき、次の点をつなぐ元。選んでいる留める点、無ければ最後の留める点。
        /// 留める点がまだ無ければ、いまの経路でクリックした所にいちばん近い区間の手前の点
        /// （先に置いた中間点の後ろへ入れると、ケーブルが行って戻る形になる）
        /// </summary>
        internal static int FastenAnchor(CableData data, Vector3 point, int selectedPoint)
        {
            var cps = data.controlPoints;
            int last = cps.Count - 1;
            int near = CableFasten.NearestSegment(cps, point);
            int anchor = -1;
            if (selectedPoint == 0 || (selectedPoint > 0 && selectedPoint < last && CableFasten.IsValid(cps, selectedPoint))) anchor = selectedPoint;
            for (int i = last - 1; i >= 1 && anchor < 0; i--)
            {
                if (CableFasten.IsValid(cps, i)) anchor = i;
            }
            if (anchor < 0) return near;
            // いまの経路のすぐそばをクリックしたら、その区間の途中に入れる（最後の点の後ろへ入れると、ケーブルが行って戻る）
            if (near != anchor && CableFasten.SegmentDistance(cps, near, point) < CableFasten.INSERT_DISTANCE) return near;
            return anchor;
        }

        /// <summary>
        /// クリックした所に留める点を足す。前の留める点から離れていれば、その間も等間隔で留める。
        /// 前の点で大きく折れるなら、前の点を角の手前と先の 2 つに分ける。受け付けなければ、理由を案内に出す
        /// </summary>
        internal static bool AddFastened(CableData data, Vector3 surfacePoint, Vector3 normal, CableFastenerType fastenType, float fastenInterval, ref int selectedPoint, out string notice)
        {
            Undo.RecordObject(data, "Fasten Cable");
            notice = null;
            var cps = data.controlPoints;
            CableSettings s = data.settings;
            int anchor = FastenAnchor(data, surfacePoint + normal * s.Radius, selectedPoint);
            for (int i = 1; i < cps.Count - 1; i++)
            {
                if (!CableFasten.IsValid(cps, i)) continue;
                float near = CableFasten.FixedLength(cps, i, s) * 1.5f;
                if (Vector3.Distance(CableFasten.SurfacePoint(cps[i], s.Radius), surfacePoint) < near)
                {
                    // 何 cm 離せばよいかも出す（「少し離して」だけでは、何度も置き直すことになる）
                    notice = L.F("ほかの留める点に近すぎます。{0} cm 以上離してクリックしてください。", Mathf.CeilToInt(near * 100f));
                    return false;
                }
            }
            bool split = CableFasten.SplitCorner(cps, anchor, surfacePoint, normal, s);
            if (split) anchor++;
            CableControlPoint previous = CableFasten.IsValid(cps, anchor) ? cps[anchor] : null;
            List<CableControlPoint> added = CableFasten.AddAlong(previous, surfacePoint, normal, s.Radius, fastenInterval, fastenType,
                (Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 hitNormal) =>
                    CableSceneQueries.ProbeSurface(s, from, direction, distance, out point, out hitNormal));
            cps.InsertRange(anchor + 1, added);
            selectedPoint = anchor + added.Count;
            // 留めた所と同じ場所にある中間点（先に角へ置いたものなど）は、留める点が代わりになるので消す
            Vector3 to = surfacePoint + normal * s.Radius;
            CableFasten.RemoveGuidesNear(cps, previous != null ? previous.position : to, to, CableFasten.GUIDE_ABSORB_DISTANCE, ref selectedPoint);
            if (split) notice = L.T("角なので、手前と先の 2 か所で留めました（間は自然に曲がります）。");
            else if (previous != null && Vector3.Angle(CableFasten.Normal(previous), normal) > CableFasten.SAME_SURFACE_ANGLE && fastenInterval > 0f)
            {
                notice = L.T("面が変わる所は、間を自動では留めません。手前と先を、それぞれクリックしてください。");
            }
            return true;
        }

        /// <summary>
        /// クリックした所に、端か中間点を置く。点を置いたら、その番号（置かなかったら -1）。
        /// 始点がまだ無いのに終点を置くときは、まず始点として置く
        /// </summary>
        internal static int PlacePoint(CableData data, PlaceKind kind, Vector3 point, Vector3 surfaceNormal)
        {
            Undo.RecordObject(data, "Place Cable Point");
            var cps = data.controlPoints;
            if (kind == PlaceKind.Start)
            {
                if (cps.Count == 0) cps.Add(new CableControlPoint { pinned = true });
                PlaceEndpoint(data, cps[0], true, point, surfaceNormal);
                return 0;
            }
            if (kind == PlaceKind.End)
            {
                if (cps.Count == 0)
                {
                    // 始点がまだなら、まず始点として置く
                    cps.Add(new CableControlPoint { pinned = true });
                    PlaceEndpoint(data, cps[0], true, point, surfaceNormal);
                    return 0;
                }
                if (cps.Count == 1) cps.Add(new CableControlPoint { pinned = true });
                PlaceEndpoint(data, cps[cps.Count - 1], false, point, surfaceNormal);
                return cps.Count - 1;
            }
            if (kind == PlaceKind.AddPoint && cps.Count >= 2)
            {
                int index = FindInsertIndex(data, point);
                cps.Insert(index, new CableControlPoint { position = point, pinned = false });
                return index;
            }
            return -1;
        }

        /// <summary>
        /// 端点をクリックした位置に置く。point は面からケーブルの半径ぶん浮かせた位置。
        /// 端子の付いた端を壁や機材の側面に置いたときは、端子が面に挿さるよう面の上に置き、ケーブルが面に垂直に出るよう向きを指定する。
        /// 床や机の上のような上向きの面では、端子ごと寝かせて置く（挿したいときは、ウィンドウの「面に垂直」を押す）。
        /// </summary>
        internal static void PlaceEndpoint(CableData data, CableControlPoint cp, bool isStart, Vector3 point, Vector3 surfaceNormal)
        {
            CableSettings s = data.settings;
            CableConnectorType connector = s.ResolvedConnector(isStart);
            cp.surfaceNormal = surfaceNormal;
            cp.surfacePoint = point - surfaceNormal * s.Radius;
            if (connector != CableConnectorType.None && cp.HasSurfaceNormal)
            {
                if (cp.SurfaceFacesUp) cp.LayOnSurface(s.Radius);
                else cp.StandOnSurface(s.Radius, true);
            }
            else
            {
                cp.position = point;
            }
        }

        /// <summary>棒に巻きつける中間点を足す（Undo に記録する）。戻り値は足した位置</summary>
        internal static int AddWrap(CableData data, Vector3 axisStart, Vector3 axisEnd, float rodRadius)
        {
            Undo.RecordObject(data, "Add Cable Wrap");
            return InsertWrap(data, axisStart, axisEnd, rodRadius);
        }

        /// <summary>
        /// 巻きつけの中間点を足す。入れる位置は、巻きの中ほどにいちばん近い区間のあいだ。
        /// 巻き始めは、ひとつ前の点（ケーブルが来る側）のほうを向ける。戻り値は足した位置。
        /// </summary>
        internal static int InsertWrap(CableData data, Vector3 axisStart, Vector3 axisEnd, float rodRadius)
        {
            var cps = data.controlPoints;
            int index = FindInsertIndex(data, (axisStart + axisEnd) * 0.5f);
            Vector3 toward = cps[index - 1].position;
            if (index - 1 > 0 && CableFollow.IsValid(cps[index - 1])) toward = cps[index - 1].followPath[cps[index - 1].followPath.Length - 1];
            else if (index - 1 > 0 && CableWrap.IsValid(cps[index - 1])) toward = cps[index - 1].wrapEnd;
            // クリックの順が逆（ケーブルが来る側から遠いほうを先にクリックした）なら入れ替える。
            // そのままだと、ケーブルが棒の向こうの端まで行ってから巻きながら戻り、もう一度同じ所を通って次の点へ向かう
            Vector3 next = cps[index].position;
            float asClicked = Vector3.Distance(toward, axisStart) + Vector3.Distance(axisEnd, next);
            float swapped = Vector3.Distance(toward, axisEnd) + Vector3.Distance(axisStart, next);
            if (swapped < asClicked - 1e-4f)
            {
                Vector3 keep = axisStart;
                axisStart = axisEnd;
                axisEnd = keep;
            }
            cps.Insert(index, CableWrap.Create(axisStart, axisEnd, rodRadius, toward));
            return index;
        }

        /// <summary>新しい中間点を入れる位置（いちばん近い区間のあいだ）</summary>
        internal static int FindInsertIndex(CableData data, Vector3 point)
        {
            var cps = data.controlPoints;
            int best = cps.Count - 1;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < cps.Count - 1; i++)
            {
                float t;
                Vector3 closest = CableMath.ClosestPointOnSegment(point, cps[i].position, cps[i + 1].position, out t);
                float d = (closest - point).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = i + 1;
                }
            }
            return best;
        }

        /// <summary>つまんだ粒子を、動かした分だけ動かす。近くの粒子も、離れるほど小さく一緒に動く</summary>
        internal static void MoveShape(CableData data, int index, Vector3 delta, float segLen, float grabRadius, bool startLocked, bool endLocked)
        {
            Undo.RecordObject(data, "Move Cable");
            MoveWithFalloff(data, index, delta, segLen, grabRadius, startLocked, endLocked);
        }

        /// <summary>つまんだ粒子を動かし、近くの粒子も離れるほど小さく一緒に動かす</summary>
        private static void MoveWithFalloff(CableData data, int index, Vector3 delta, float segLen, float grabRadius, bool startLocked, bool endLocked)
        {
            Vector3[] pos = data.positions;
            float range = Mathf.Max(grabRadius, segLen);
            int reach = Mathf.CeilToInt(range * 2f / segLen);
            for (int k = index - reach; k <= index + reach; k++)
            {
                if (k < 0 || k >= pos.Length) continue;
                // 端子につながっている端は、つなぐ先だけで位置を決める。つまんでも動かさない
                if ((k == 0 && startLocked) || (k == pos.Length - 1 && endLocked)) continue;
                if (k != index && data.IsPinned(k)) continue;
                if (k == index && data.anchorPinned != null && data.anchorPinned[k]) continue;
                float d = Mathf.Abs(k - index) * segLen / range;
                float w = Mathf.Exp(-2f * d * d);
                pos[k] += delta * w;
            }
        }
    }
}
#endif
