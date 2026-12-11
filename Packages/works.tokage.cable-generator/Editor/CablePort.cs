#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>
    /// つなぐ先（機材の差し込み口に置く、空のオブジェクト）を作ることと、そこに合う端子を調べること。
    /// 合う端子は、名前の [ ] の中に書く（例：「Port [HDMI]」「Port_In [RCA, Phone]」）。コンポーネントを足さないので、
    /// シーンに残るのは Transform だけ。[ ] の無いつなぐ先には、どの端子をつないでも何も言わない。
    /// </summary>
    public static class CablePort
    {
        // 作るつなぐ先の名前の頭
        public const string NAME = "Port";

        private struct Tag
        {
            public string text;
            public CableConnectorType[] types;
        }

        // [ ] の中に書く名前と、それに合う端子。先頭の端子が代表（「端子を ○○ にする」で入れるもの）。
        // 平行 2P と接地 2P、まっすぐと L字は、同じ差し込み口に挿せるので 1 つにまとめる
        private static readonly Tag[] TAGS =
        {
            new Tag { text = "RCA", types = new[] { CableConnectorType.Rca } },
            new Tag { text = "USB-A", types = new[] { CableConnectorType.UsbA } },
            new Tag { text = "USB-B", types = new[] { CableConnectorType.UsbB } },
            new Tag { text = "USB-C", types = new[] { CableConnectorType.UsbC } },
            new Tag { text = "XLR オス", types = new[] { CableConnectorType.XlrMale } },
            new Tag { text = "XLR メス", types = new[] { CableConnectorType.XlrFemale } },
            new Tag { text = "フォーン", types = new[] { CableConnectorType.Phone } },
            new Tag { text = "ミニプラグ", types = new[] { CableConnectorType.MiniPhone, CableConnectorType.MiniPhoneL } },
            new Tag { text = "電源プラグ", types = new[] { CableConnectorType.AcPlug2P, CableConnectorType.AcPlug2PE } },
            new Tag { text = "IEC C13", types = new[] { CableConnectorType.IecC13 } },
            new Tag { text = "IEC C14", types = new[] { CableConnectorType.IecC14 } },
            new Tag { text = "C 型 30A", types = new[] { CableConnectorType.CType30A } },
            new Tag { text = "DC プラグ", types = new[] { CableConnectorType.DcPlug, CableConnectorType.DcPlugL } },
            new Tag { text = "HDMI", types = new[] { CableConnectorType.Hdmi } },
            new Tag { text = "LAN", types = new[] { CableConnectorType.Rj45 } },
            new Tag { text = "スピコン", types = new[] { CableConnectorType.Speakon } },
            new Tag { text = "DMX オス", types = new[] { CableConnectorType.Xlr5Male } },
            new Tag { text = "DMX メス", types = new[] { CableConnectorType.Xlr5Female } },
            new Tag { text = "BNC", types = new[] { CableConnectorType.Bnc } },
            new Tag { text = "VGA", types = new[] { CableConnectorType.Vga } },
            new Tag { text = "DVI", types = new[] { CableConnectorType.Dvi } },
            new Tag { text = "D-sub 25", types = new[] { CableConnectorType.DSub25 } },
            new Tag { text = "セントロニクス", types = new[] { CableConnectorType.Centronics36 } },
        };

        /// <summary>この端子のケーブルを挿す差し込み口の、[ ] の中の名前。端子なしと登録した端子には無い（null）</summary>
        public static string TagOf(CableConnectorType type)
        {
            foreach (Tag tag in TAGS)
            {
                if (System.Array.IndexOf(tag.types, type) >= 0) return tag.text;
            }
            return null;
        }

        /// <summary>つなぐ先を作るときの名前（端子が決まっていれば「Port [HDMI]」、無ければ「Port」）</summary>
        public static string NameFor(CableConnectorType type)
        {
            string tag = TagOf(type);
            return tag != null ? NAME + " [" + tag + "]" : NAME;
        }

        /// <summary>
        /// つなぐ先に合う端子を調べる。名前の [ ] の中（コンマ区切り）を読む。同梱の小物の差し込み口（Port_Outlet*）は電源プラグ。
        /// 合う端子が決まっていなければ false（何をつないでもよい）。label は、知らせに出す名前（「HDMI」「RCA・フォーン」）
        /// </summary>
        public static bool TryExpected(Transform port, List<CableConnectorType> into, out string label)
        {
            label = null;
            if (into != null) into.Clear();
            if (port == null) return false;
            var names = new List<string>();
            string name = port.name;
            int open = name.IndexOf('[');
            int close = open >= 0 ? name.IndexOf(']', open + 1) : -1;
            if (close > open)
            {
                foreach (string part in name.Substring(open + 1, close - open - 1).Split(',', '、'))
                {
                    string text = Normalize(part);
                    if (text.Length == 0) continue;
                    foreach (Tag tag in TAGS)
                    {
                        if (!Matches(tag, text)) continue;
                        if (into != null) into.AddRange(tag.types);
                        if (!names.Contains(tag.text)) names.Add(tag.text);
                        break;
                    }
                }
            }
            else if (IsBundledOutlet(port))
            {
                Tag ac = System.Array.Find(TAGS, t => t.types[0] == CableConnectorType.AcPlug2P);
                if (into != null) into.AddRange(ac.types);
                names.Add(ac.text);
            }
            if (names.Count == 0) return false;
            label = string.Join("・", names.ToArray());
            return true;
        }

        /// <summary>つなぐ先に合う端子が決まっていて、connector がそれと違えば true。expected に合う端子の代表、label に知らせに出す名前を入れる</summary>
        public static bool Mismatch(Transform port, CableConnectorType connector, out CableConnectorType expected, out string label)
        {
            expected = CableConnectorType.None;
            var types = new List<CableConnectorType>();
            if (!TryExpected(port, types, out label)) return false;
            if (types.Contains(connector)) return false;
            expected = types[0];
            return true;
        }

        private static string Normalize(string text)
        {
            return text.Replace(" ", string.Empty).Replace("　", string.Empty).Replace("-", string.Empty).Replace("_", string.Empty).ToLowerInvariant();
        }

        /// <summary>[ ] の中の 1 つが、この端子の名前か。短い名前のほか、端子の欄に出る名前と、スクリプトで使う名前（Hdmi など）でも合う</summary>
        private static bool Matches(Tag tag, string text)
        {
            if (Normalize(tag.text) == text) return true;
            foreach (CableConnectorType type in tag.types)
            {
                if (Normalize(type.ToString()) == text) return true;
                if (Normalize(CableConnectorBuilder.DisplayName(type)) == text) return true;
            }
            return false;
        }

        /// <summary>同梱の小物（電源タップ、ケーブルリール）の差し込み口か。名前は前の版のまま変えられないので、ここで決める</summary>
        private static bool IsBundledOutlet(Transform port)
        {
            if (!port.name.StartsWith("Port_Outlet")) return false;
            string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(port.gameObject);
            return !string.IsNullOrEmpty(path) && path.StartsWith(CablePaths.PropFolder);
        }

        /// <summary>
        /// 機材 parent の子に、つなぐ先を作る。position が差し込み口の位置、outward がケーブルの出ていく向き（+Z）。
        /// 上（+Y）は、なるべく世界の上にする。名前は「Port_機材の名前 [端子]」で、同じ親の下で重ならない名前にする。Undo で戻せる
        /// </summary>
        public static Transform Create(Transform parent, Vector3 position, Vector3 outward, CableConnectorType connector)
        {
            if (outward.sqrMagnitude < 1e-8f) outward = Vector3.up;
            outward.Normalize();
            Vector3 up = Mathf.Abs(Vector3.Dot(outward, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
            // 名前に機材の名前を入れる（Scene ビューの札で、どの機材の差し込み口か分かるように）
            string tag = TagOf(connector);
            string name = parent != null ? NAME + "_" + parent.name.Replace("[", "(").Replace("]", ")").Replace("/", "_") : NAME;
            var go = new GameObject(tag != null ? name + " [" + tag + "]" : name);
            if (parent != null) go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(outward, up));
            GameObjectUtility.EnsureUniqueNameForSibling(go);
            Undo.RegisterCreatedObjectUndo(go, "Create Cable Port");
            return go.transform;
        }

        /// <summary>
        /// 端の下にある機材（Collider の持ち主）を探す。point は面の上の点、outward は面から出る向き。見つからなければ null。
        /// </summary>
        public static Transform FindOwner(Vector3 point, Vector3 outward, CableSettings settings)
        {
            int mask = settings != null ? (int)settings.collisionMask : Physics.DefaultRaycastLayers;
            if (outward.sqrMagnitude > 1e-8f)
            {
                outward.Normalize();
                RaycastHit hit;
                if (Physics.Raycast(point + outward * 0.05f, -outward, out hit, 0.1f, mask, QueryTriggerInteraction.Ignore)) return hit.collider.transform;
            }
            Collider[] near = Physics.OverlapSphere(point, 0.03f, mask, QueryTriggerInteraction.Ignore);
            return near.Length > 0 ? near[0].transform : null;
        }
    }
}
#endif
