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
        /// 上（+Y）は、なるべく世界の上にする。上や下を向いた面では世界の上を使えないので、upHint（Scene ビューで見て奥の向きなど）を面に寝かせて使う。
        /// 名前は「Port_機材の名前 [端子]」で、同じ親の下で重ならない名前にする。Undo で戻せる
        /// </summary>
        public static Transform Create(Transform parent, Vector3 position, Vector3 outward, CableConnectorType connector, Vector3? upHint = null)
        {
            if (outward.sqrMagnitude < 1e-8f) outward = Vector3.up;
            outward.Normalize();
            Quaternion rotation = Orientation(outward, upHint);
            // 名前に機材の名前を入れる（Scene ビューの札で、どの機材の差し込み口か分かるように）
            string tag = TagOf(connector);
            string name = parent != null ? NAME + "_" + parent.name.Replace("[", "(").Replace("]", ")").Replace("/", "_") : NAME;
            var go = new GameObject(tag != null ? name + " [" + tag + "]" : name);
            if (parent != null) go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(position, rotation);
            GameObjectUtility.EnsureUniqueNameForSibling(go);
            Undo.RegisterCreatedObjectUndo(go, "Create Cable Port");
            return go.transform;
        }

        /// <summary>
        /// つなぐ先の向き。+Z が outward（面から出る向き）。+Y（端子の上）は、壁のような面では世界の上、
        /// 上や下を向いた面（水平から 45 度くらいまで）では upHint を面に寝かせた向き（無ければ世界の +Z）
        /// </summary>
        public static Quaternion Orientation(Vector3 outward, Vector3? upHint = null)
        {
            outward.Normalize();
            float vertical = Mathf.Abs(Vector3.Dot(outward, Vector3.up));
            Vector3 up = Vector3.up;
            if (vertical > (upHint.HasValue ? 0.7f : 0.95f))
            {
                up = Vector3.ProjectOnPlane(upHint ?? Vector3.forward, outward);
                if (up.sqrMagnitude < 1e-6f) up = Vector3.ProjectOnPlane(Vector3.forward, outward);
                if (up.sqrMagnitude < 1e-6f) up = Vector3.ProjectOnPlane(Vector3.right, outward);
            }
            return Quaternion.LookRotation(outward, up.normalized);
        }

        /// <summary>[ ] の中に書ける名前の一覧（「合う端子」の選択肢）</summary>
        public static string[] TagNames()
        {
            var names = new string[TAGS.Length];
            for (int i = 0; i < TAGS.Length; i++) names[i] = TAGS[i].text;
            return names;
        }

        /// <summary>[ ] の中の名前から、代表の端子（作るときに渡すもの）。無ければ None</summary>
        public static CableConnectorType TypeOfTag(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return CableConnectorType.None;
            string text = Normalize(tag);
            foreach (Tag t in TAGS)
            {
                if (Matches(t, text)) return t.types[0];
            }
            return CableConnectorType.None;
        }

        /// <summary>
        /// 差し込み口として一覧に出すものか。ケーブル生成ウィンドウがつなぐ先として見つける形（Transform だけで、子が無い）で、
        /// 名前が Port で始まるもの。空のオブジェクトはほかの用途にも使われるので、名前で絞る
        /// </summary>
        public static bool IsPort(Transform t)
        {
            if (t == null || t.childCount > 0) return false;
            if (!t.name.StartsWith(NAME, System.StringComparison.Ordinal)) return false;
            return t.GetComponents<Component>().Length == 1;
        }

        /// <summary>開いているシーンの差し込み口（アクティブなもの）。階層のパスの順</summary>
        public static List<Transform> FindInScene()
        {
            var found = new List<Transform>();
            foreach (Transform t in Object.FindObjectsOfType<Transform>(false))
            {
                if (IsPort(t)) found.Add(t);
            }
            found.Sort((a, b) => string.CompareOrdinal(CableAutoRouter.GetPath(a), CableAutoRouter.GetPath(b)));
            return found;
        }

        /// <summary>名前から [ ] の所を除いたもの（「Port_Mixer [HDMI]」→「Port_Mixer」）</summary>
        public static string BaseName(string name)
        {
            int open = name.IndexOf('[');
            int close = open >= 0 ? name.IndexOf(']', open + 1) : -1;
            if (close <= open) return name.Trim();
            return (name.Substring(0, open) + name.Substring(close + 1)).Trim();
        }

        /// <summary>名前の [ ] の中（合う端子の書き方そのまま）。無ければ空</summary>
        public static string TagText(string name)
        {
            int open = name.IndexOf('[');
            int close = open >= 0 ? name.IndexOf(']', open + 1) : -1;
            return close > open ? name.Substring(open + 1, close - open - 1).Trim() : string.Empty;
        }

        /// <summary>同梱の小物の差し込み口など、名前を変えられないものか（プレハブの中の名前は、前の版のまま保つ）</summary>
        public static bool IsNameFixed(Transform port)
        {
            return port != null && IsBundledOutlet(port);
        }

        /// <summary>
        /// 差し込み口の名前を変える。ケーブルはつなぐ先を階層のパスで覚えているので、このつなぐ先を使っている保存済みのケーブルの記録も書き換える
        /// （Hierarchy で名前を変えると、ケーブルからは見つからなくなる）。書き換えたケーブルの数を返す。Undo で戻せる
        /// </summary>
        public static int Rename(Transform port, string newName)
        {
            if (port == null || string.IsNullOrEmpty(newName)) return 0;
            newName = newName.Replace("/", "_").Trim();
            if (newName.Length == 0 || newName == port.name) return 0;
            string oldPath = CableAutoRouter.GetPath(port);
            Undo.RecordObject(port.gameObject, "Rename Cable Port");
            port.name = newName;
            GameObjectUtility.EnsureUniqueNameForSibling(port.gameObject);
            EditorUtility.SetDirty(port.gameObject);
            string newPath = CableAutoRouter.GetPath(port);
            int count = 0;
            foreach (GameObject cable in CablesUsing(oldPath))
            {
                string log = CableAutoRouter.RewritePaths(cable, oldPath, newPath, true);
                if (!log.Contains("スキップ") && !log.Contains("変更なし")) count++;
            }
            return count;
        }

        /// <summary>合う端子を変える（名前の [ ] を書き換える）。tag が空なら [ ] を外す。書き換えたケーブルの数を返す</summary>
        public static int SetExpected(Transform port, string tag)
        {
            if (port == null) return 0;
            string name = BaseName(port.name);
            if (name.Length == 0) name = NAME;
            return Rename(port, string.IsNullOrEmpty(tag) ? name : name + " [" + tag + "]");
        }

        /// <summary>階層のパス path のつなぐ先を使っている、シーンの保存済みのケーブル</summary>
        public static List<GameObject> CablesUsing(string path)
        {
            var found = new List<GameObject>();
            if (string.IsNullOrEmpty(path)) return found;
            foreach (MeshFilter filter in Object.FindObjectsOfType<MeshFilter>(true))
            {
                CableData asset;
                if (!CableAssetBaker.TryFindAsset(filter.gameObject, out asset)) continue;
                if (asset.fromPath == path || asset.toPath == path) found.Add(filter.gameObject);
            }
            return found;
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
