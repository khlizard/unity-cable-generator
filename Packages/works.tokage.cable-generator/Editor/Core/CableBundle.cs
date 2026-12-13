using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// ほかのケーブルと束ねて留める：留めて保存したケーブルの留める点を、太さぶん横にずらして写す。
    /// できるのは、ふつうの留める点（CableFasten）だけ。保存の形式は増やさない。
    /// 写すのは置くときだけで、あとで元のケーブルを直しても、ついて来ない
    /// </summary>
    public static class CableBundle
    {
        /// <summary>シーンにある、ほかのケーブルの留める点（ワールド座標）。並べる場所がふさがっているかを調べるのに使う</summary>
        public struct Occupied
        {
            public Vector3 point;
            public Vector3 normal;
            public float halfWidth;
            public float radius;
        }

        // 束の端を探すとき、同じ留めた所とみなす、通る向きのずれ (m)
        private const float SAME_PIN_ALONG = 0.03f;
        // 隣のケーブルとみなす、すき間 (m)。これより離れたケーブルは、同じ束とみなさない
        private const float NEIGHBOR_GAP = 0.004f;

        // 並べたケーブルどうしのすき間 (m)
        private const float GAP = 0.0005f;
        // 並べる場所を外へ探し直す回数（束ねられる本数の上限になる）
        private const int MAX_SHIFTS = 24;
        // ふさがっているとみなす近さ（太さの和に対する比）
        private const float OCCUPIED_RATIO = 0.9f;
        // 同じ面とみなす、法線の内積の下限
        private const float SAME_FACE_DOT = 0.7f;
        // 面を探すとき、面から浮かせる量と、探す長さ (m)
        private const float PROBE_LIFT = 0.02f;
        private const float PROBE_REACH = 0.04f;

        /// <summary>ケーブルの留める点を、ふさがっている場所として足す</summary>
        public static void CollectOccupied(IList<CableControlPoint> cps, Matrix4x4 toWorld, CableSettings settings, List<Occupied> into)
        {
            float scale = toWorld.lossyScale.x;
            for (int i = 1; i < cps.Count - 1; i++)
            {
                if (!CableFasten.IsValid(cps, i)) continue;
                into.Add(new Occupied
                {
                    point = toWorld.MultiplyPoint3x4(CableFasten.SurfacePoint(cps[i], settings.Radius)),
                    normal = toWorld.MultiplyVector(CableFasten.Normal(cps[i])).normalized,
                    halfWidth = CableFollow.HalfWidth(settings) * scale,
                    radius = settings.Radius * scale,
                });
            }
        }

        /// <summary>
        /// 元のケーブル（leader）の留める点の横に並ぶ、留める点を作る（ワールド座標。start から end へ向かう順）。
        /// 並ぶ側は、始点と終点のある側。そこがほかのケーブルでふさがっていれば、その外側。面からはみ出すときは、反対側。
        /// </summary>
        /// <param name="halfWidth">束ねるケーブルの横幅の半分</param>
        /// <param name="radius">束ねるケーブルの 1 本の線の半径</param>
        /// <param name="occupied">シーンにある、ほかのケーブルの留める点（元のケーブルのものを含めてよい）</param>
        /// <param name="probe">面を探す関数。null なら、面は調べない（テスト用）</param>
        public static bool TryBuild(IList<CableControlPoint> leader, Matrix4x4 leaderToWorld, CableSettings leaderSettings,
            float halfWidth, float radius, Vector3 start, Vector3 end, IList<Occupied> occupied, CableFasten.SurfaceProbe probe,
            out List<CableControlPoint> pins, out string error)
        {
            pins = null;
            error = null;
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var laterals = new List<Vector3>();
            var sources = new List<CableControlPoint>();
            var alongs = new List<Vector3>();
            float scale = leaderToWorld.lossyScale.x;
            float leaderHalf = CableFollow.HalfWidth(leaderSettings) * scale;
            for (int i = 1; i < leader.Count - 1; i++)
            {
                if (!CableFasten.IsValid(leader, i)) continue;
                Vector3 normal = leaderToWorld.MultiplyVector(CableFasten.Normal(leader[i])).normalized;
                // 通る向き。留めた所のまっすぐな区間の向きを、ケーブルの進む向き（前の点から次の点）にそろえる
                Vector3 along = leaderToWorld.MultiplyVector(CableFasten.Direction(leader, i, leaderSettings));
                Vector3 travel = leaderToWorld.MultiplyVector(leader[i + 1].position - leader[i - 1].position);
                if (Vector3.Dot(along, travel) < 0f) along = -along;
                Vector3 lateral = Vector3.Cross(normal, along);
                if (lateral.sqrMagnitude < 1e-8f) continue;
                points.Add(leaderToWorld.MultiplyPoint3x4(CableFasten.SurfacePoint(leader[i], leaderSettings.Radius)));
                normals.Add(normal);
                laterals.Add(lateral.normalized);
                sources.Add(leader[i]);
                alongs.Add(along.normalized);
            }
            int n = points.Count;
            if (n == 0)
            {
                error = L.T("このケーブルには留める点がありません。テープやクリップで留めて保存したケーブルをクリックしてください");
                return false;
            }

            // 端のある側に並べる
            float score = Vector3.Dot(start - points[0], laterals[0]) + Vector3.Dot(end - points[n - 1], laterals[n - 1])
                + Vector3.Dot(end - points[0], laterals[0]) + Vector3.Dot(start - points[n - 1], laterals[n - 1]);
            float side = score < 0f ? -1f : 1f;

            var placed = new Vector3[n];
            var placedNormals = new Vector3[n];
            int failed, failedOther;
            bool ok = Place(points, normals, laterals, side, leaderHalf, halfWidth, occupied, probe, placed, placedNormals, out failed);
            if (!ok) ok = Place(points, normals, laterals, -side, leaderHalf, halfWidth, occupied, probe, placed, placedNormals, out failedOther);
            if (!ok)
            {
                // どの点で並べられなかったかを、相手を編集で開いたときの行の名前（かんたんは区間 N、詳細は留め N）で言う（「面の幅が足りません」だけでは、どこを直せばよいか分からなかった）
                error = failed >= 0
                    ? L.F("相手の「区間 {0}」（詳細では「留め {1}」）の横に、並べる場所がありません（面の幅が足りないか、面の端に近すぎます）。相手のその点を面の内側へ動かして保存し直すか、束ねずに 1 本ずつ留めてください", CableFasten.SectionNumber(leader, leader.IndexOf(sources[failed]), leaderHalf), leader.IndexOf(sources[failed]))
                    : L.T("横に並べる場所がありません（留めた面の幅が足りません）。束ねずに、1 本ずつ留めてください");
                return false;
            }

            pins = new List<CableControlPoint>();
            for (int i = 0; i < n; i++)
            {
                CableControlPoint pin = CableFasten.Create(placed[i], placedNormals[i], radius, sources[i].fastener);
                if (sources[i].fastenDirection.sqrMagnitude > 1e-8f)
                    pin.fastenDirection = leaderToWorld.MultiplyVector(sources[i].fastenDirection).normalized;
                SetCover(pin, placed[i], placedNormals[i], alongs[i], halfWidth, occupied);
                pins.Add(pin);
            }
            // 元のケーブルと逆向きに引くときは、並びを逆にする
            float same = Vector3.Distance(start, points[0]) + Vector3.Distance(end, points[n - 1]);
            float reversed = Vector3.Distance(start, points[n - 1]) + Vector3.Distance(end, points[0]);
            if (reversed < same) pins.Reverse();
            return true;
        }

        /// <summary>
        /// 留め具が束をまとめてまたぐよう、束の反対の端のケーブルまでの向きと距離を点に書く。
        /// 束は、この点の真横に、すき間なく並んでいるケーブル（の留める点）をたどって決める
        /// </summary>
        private static void SetCover(CableControlPoint pin, Vector3 point, Vector3 normal, Vector3 along, float halfWidth, IList<Occupied> occupied)
        {
            if (occupied == null) return;
            Vector3 lateral = Vector3.Cross(normal, along).normalized;
            foreach (float sign in new[] { 1f, -1f })
            {
                float reach = 0f;           // たどり着いたケーブルの中心までの距離
                float edge = halfWidth;     // たどり着いた束の外の端までの距離
                float farHalf = 0f, maxRadius = 0f;
                bool grew = true;
                while (grew)
                {
                    grew = false;
                    for (int k = 0; k < occupied.Count; k++)
                    {
                        Occupied o = occupied[k];
                        if (Vector3.Dot(o.normal, normal) < SAME_FACE_DOT) continue;
                        Vector3 to = o.point - point;
                        if (Mathf.Abs(Vector3.Dot(to, along)) > SAME_PIN_ALONG || Mathf.Abs(Vector3.Dot(to, normal)) > SAME_PIN_ALONG) continue;
                        float t = Vector3.Dot(to, lateral) * sign;
                        if (t <= reach + 1e-5f || t - o.halfWidth > edge + NEIGHBOR_GAP) continue;
                        reach = t;
                        edge = t + o.halfWidth;
                        farHalf = o.halfWidth;
                        if (o.radius > maxRadius) maxRadius = o.radius;
                        grew = true;
                    }
                }
                if (reach <= 0f) continue;
                // 束は片側にだけ伸びる（この点がいちばん外）。先に見つかった側を使う
                pin.fastenCover = lateral * (sign * reach);
                pin.fastenCoverRadius = maxRadius;
                pin.fastenCoverHalfWidth = farHalf;
                return;
            }
        }

        /// <summary>side の側で、ふさがっていない並びを外へ探す。面からはみ出したら false</summary>
        private static bool Place(List<Vector3> points, List<Vector3> normals, List<Vector3> laterals, float side, float leaderHalf, float halfWidth,
            IList<Occupied> occupied, CableFasten.SurfaceProbe probe, Vector3[] placed, Vector3[] placedNormals, out int failed)
        {
            failed = -1;
            int n = points.Count;
            float offset = leaderHalf + halfWidth + GAP;
            for (int shift = 0; shift < MAX_SHIFTS; shift++)
            {
                float needed = offset;
                for (int i = 0; i < n; i++)
                {
                    Vector3 candidate = points[i] + laterals[i] * (side * offset);
                    for (int k = 0; occupied != null && k < occupied.Count; k++)
                    {
                        Occupied o = occupied[k];
                        if (Vector3.Dot(o.normal, normals[i]) < SAME_FACE_DOT) continue;
                        float reach = o.halfWidth + halfWidth;
                        if (Vector3.Distance(o.point, candidate) >= reach * OCCUPIED_RATIO) continue;
                        // ふさいでいるケーブルの、さらに外へ
                        float beyond = Vector3.Dot(o.point - points[i], laterals[i] * side) + reach + GAP;
                        if (beyond > needed) needed = beyond;
                    }
                }
                if (needed <= offset + 1e-6f)
                {
                    for (int i = 0; i < n; i++)
                    {
                        Vector3 candidate = points[i] + laterals[i] * (side * offset);
                        Vector3 normal = normals[i];
                        if (probe != null)
                        {
                            Vector3 hit, hitNormal;
                            if (!probe(candidate + normal * PROBE_LIFT, -normal, PROBE_REACH, out hit, out hitNormal)
                                || Vector3.Dot(hitNormal, normal) < SAME_FACE_DOT)
                            {
                                failed = i;
                                return false;
                            }
                            candidate = hit;
                            normal = hitNormal;
                        }
                        placed[i] = candidate;
                        placedNormals[i] = normal;
                    }
                    return true;
                }
                offset = needed;
            }
            return false;
        }
    }
}
