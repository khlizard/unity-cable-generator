#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// シーンにある保存済みのケーブルの一覧（最初の画面に出すもの）。
    /// つなぐ先から離れていないか、机や機材を突き抜けていないかを調べる。何も書き換えない。
    /// </summary>
    public static class CableSceneInventory
    {
        public class Row
        {
            public GameObject cable;
            // つなぐ先から離れている、つなぐ先が見つからない、など。問題がなければ null
            public string note;
            // 合わせ直せる（端を寄せる、または形を作り直す）
            public bool canAlign;
        }

        /// <summary>合わせ直したあと、机や機材を突き抜けているケーブル。一覧の行に印を出し、直して上書き保存したら外す</summary>
        public static readonly HashSet<GameObject> Penetrating = new HashSet<GameObject>();

        /// <summary>シーンのケーブルを集め、つなぐ先から離れていないかを測る（名前の順）</summary>
        public static List<Row> Scan()
        {
            var rows = new List<Row>();
            foreach (MeshFilter filter in Object.FindObjectsOfType<MeshFilter>(true))
            {
                CableData asset;
                if (!CableAssetBaker.TryFindAsset(filter.gameObject, out asset)) continue;
                var row = new Row { cable = filter.gameObject };
                if (CableAutoRouter.CanRegenerate(asset))
                {
                    CableAutoRouter.RegeneratePlan plan = CableAutoRouter.Plan(filter.gameObject);
                    switch (plan.kind)
                    {
                        case CableAutoRouter.RegenerateKind.Fail:
                            row.note = plan.note;
                            break;
                        case CableAutoRouter.RegenerateKind.Nudge:
                        case CableAutoRouter.RegenerateKind.Rebuild:
                            row.note = plan.MaxDistance > CableAutoRouter.END_TOLERANCE
                                ? (plan.MaxDistance >= 0.01f ? L.F("端が {0:0} cm 離れている", plan.MaxDistance * 100f) : L.F("端が {0:0.#} mm 離れている", plan.MaxDistance * 1000f))
                                : L.F("向きが {0:0} 度ずれている", plan.MaxAngle);
                            row.canAlign = true;
                            break;
                    }
                }
                rows.Add(row);
            }
            rows.Sort((a, b) => string.CompareOrdinal(a.cable.name, b.cable.name));
            return rows;
        }

        /// <summary>
        /// 保存したケーブルが机や機材を突き抜けていないかを調べ、突き抜けていれば知らせる文を返す（無ければ null）。
        /// 合わせ直したあとに使う（作り直した形は、なじませていないので、突き抜けることがある）
        /// </summary>
        public static string DescribePenetrations(List<GameObject> cables)
        {
            var found = new List<string>();
            foreach (GameObject cable in cables) Penetrating.Remove(cable);
            foreach (GameObject cable in cables)
            {
                CableData asset;
                if (cable == null || !CableAssetBaker.TryFindAsset(cable, out asset) || !asset.HasShape) continue;
                Matrix4x4 m = cable.transform.localToWorldMatrix;
                var world = new Vector3[asset.positions.Length];
                for (int i = 0; i < world.Length; i++) world[i] = m.MultiplyPoint3x4(asset.positions[i]);
                CableSettings s = asset.settings;
                List<CablePenetrationCheck.Hit> hits = CablePenetrationCheck.Find(world, s,
                    CableShapeInitializer.EndClearance(s, true), CableShapeInitializer.EndClearance(s, false));
                if (hits.Count == 0) continue;
                found.Add(L.F("「{0}」が「{1}」", cable.name, hits[0].objectName));
                Penetrating.Add(cable);
            }
            if (found.Count == 0) return null;
            return L.F("合わせ直しました。ただし、{0}を突き抜けています。一覧の「編集して直す」で開くと赤い印が出るので、その外側に中間点を足して、「重力でなじませる」を押してください。", string.Join(L.T("、"), found));
        }
    }
}
#endif
