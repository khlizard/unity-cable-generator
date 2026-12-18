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
            // 英数字の名前。言語が変わっても同じで、[ ] の中にこれを書いても合う
            public string id;
            // [ ] の中に書く名前（日本語）。シーンのオブジェクトの名前と、ケーブルの記録に入るので、変えない
            public string text;
            public CableConnectorType[] types;
            // 「合う端子」のメニューでの分類（プリセットの分類と同じ言葉）
            public string group;
        }

        // [ ] の中に書く名前と、それに合う端子。先頭の端子が代表（「端子を ○○ にする」で入れるもの）。
        // 平行 2P と接地 2P、まっすぐと L字は、同じ差し込み口に挿せるので 1 つにまとめる
        private static readonly Tag[] TAGS =
        {
            new Tag { id = "rca", text = "RCA", group = L.N("音響"), types = new[] { CableConnectorType.Rca } },
            new Tag { id = "usb-a", text = "USB-A", group = L.N("映像・PC"), types = new[] { CableConnectorType.UsbA } },
            new Tag { id = "usb-b", text = "USB-B", group = L.N("映像・PC"), types = new[] { CableConnectorType.UsbB } },
            new Tag { id = "usb-c", text = "USB-C", group = L.N("映像・PC"), types = new[] { CableConnectorType.UsbC } },
            new Tag { id = "xlr-male", text = L.N("XLR オス"), group = L.N("音響"), types = new[] { CableConnectorType.XlrMale } },
            new Tag { id = "xlr-female", text = L.N("XLR メス"), group = L.N("音響"), types = new[] { CableConnectorType.XlrFemale } },
            new Tag { id = "phone", text = L.N("フォーン"), group = L.N("音響"), types = new[] { CableConnectorType.Phone } },
            new Tag { id = "mini-plug", text = L.N("ミニプラグ"), group = L.N("音響"), types = new[] { CableConnectorType.MiniPhone, CableConnectorType.MiniPhoneL } },
            new Tag { id = "ac-plug", text = L.N("電源プラグ"), group = L.N("電源"), types = new[] { CableConnectorType.AcPlug2P, CableConnectorType.AcPlug2PE, CableConnectorType.AcAdapter } },
            new Tag { id = "iec-c13", text = "IEC C13", group = L.N("電源"), types = new[] { CableConnectorType.IecC13 } },
            new Tag { id = "iec-c14", text = "IEC C14", group = L.N("電源"), types = new[] { CableConnectorType.IecC14 } },
            new Tag { id = "c-type-30a", text = L.N("C 型 30A"), group = L.N("電源"), types = new[] { CableConnectorType.CType30A } },
            new Tag { id = "dc-plug", text = L.N("DC プラグ"), group = L.N("電源"), types = new[] { CableConnectorType.DcPlug, CableConnectorType.DcPlugL } },
            new Tag { id = "hdmi", text = "HDMI", group = L.N("映像・PC"), types = new[] { CableConnectorType.Hdmi } },
            new Tag { id = "lan", text = "LAN", group = L.N("映像・PC"), types = new[] { CableConnectorType.Rj45 } },
            new Tag { id = "speakon", text = L.N("スピコン"), group = L.N("音響"), types = new[] { CableConnectorType.Speakon } },
            new Tag { id = "dmx-male", text = L.N("DMX オス"), group = L.N("照明"), types = new[] { CableConnectorType.Xlr5Male } },
            new Tag { id = "dmx-female", text = L.N("DMX メス"), group = L.N("照明"), types = new[] { CableConnectorType.Xlr5Female } },
            new Tag { id = "bnc", text = "BNC", group = L.N("映像・PC"), types = new[] { CableConnectorType.Bnc } },
            new Tag { id = "vga", text = "VGA", group = L.N("映像・PC"), types = new[] { CableConnectorType.Vga } },
            new Tag { id = "dvi", text = "DVI", group = L.N("映像・PC"), types = new[] { CableConnectorType.Dvi } },
            new Tag { id = "dsub25", text = "D-sub 25", group = L.N("映像・PC"), types = new[] { CableConnectorType.DSub25 } },
            new Tag { id = "centronics", text = L.N("セントロニクス"), group = L.N("映像・PC"), types = new[] { CableConnectorType.Centronics36 } },
        };

        /// <summary>この端子のケーブルを挿す差し込み口の、[ ] の中の名前。端子なしと登録した端子には無い（null）</summary>
        public static string TagOf(CableConnectorType type)
        {
            foreach (Tag tag in TAGS)
            {
                if (System.Array.IndexOf(tag.types, type) >= 0) return Written(tag);
            }
            return null;
        }

        // ツールがつなぐ先の名前の [ ] に書く名前。日本語のときは今までどおり日本語、ほかの言語では英数字の名前（読む側は、どちらでも合う）
        private static string Written(Tag tag)
        {
            return L.Current == L.JAPANESE ? tag.text : tag.id;
        }

        /// <summary>
        /// [ ] の中の名前が、ツールの知っている名前 1 つ（日本語でも英数字でも）なら、いまの言語で書く名前にして返す。
        /// 手で書いたもの（「RCA, フォーン」など）は、そのまま返す。メニューで、いま選ばれている項目を見つけるのに使う
        /// </summary>
        internal static string CanonicalTag(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return tag;
            string text = Normalize(tag);
            foreach (Tag known in TAGS)
            {
                if (Matches(known, text)) return Written(known);
            }
            return tag;
        }

        /// <summary>TagOf の、英数字の名前（"hdmi"、"xlr-male" など）。無ければ null</summary>
        public static string TagIdOf(CableConnectorType type)
        {
            foreach (Tag tag in TAGS)
            {
                if (System.Array.IndexOf(tag.types, type) >= 0) return tag.id;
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
                        if (!names.Contains(L.T(tag.text))) names.Add(L.T(tag.text));
                        break;
                    }
                }
            }
            else if (IsBundledOutlet(port))
            {
                Tag ac = System.Array.Find(TAGS, t => t.types[0] == CableConnectorType.AcPlug2P);
                if (into != null) into.AddRange(ac.types);
                names.Add(L.T(ac.text));
            }
            if (names.Count == 0) return false;
            label = string.Join(L.T("・"), names.ToArray());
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
            // 日本語の名前、英数字の id、いまの言語での名前のどれでも合う
            if (Normalize(tag.text) == text || Normalize(tag.id) == text || Normalize(L.T(tag.text)) == text) return true;
            foreach (CableConnectorType type in tag.types)
            {
                if (Normalize(type.ToString()) == text) return true;
                if (Normalize(CableConnectorBuilder.DisplayName(type)) == text) return true;
                if (Normalize(CableConnectorBuilder.SourceName(type)) == text) return true;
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
            string name = parent != null ? NAME + "_" + OwnerName(parent).Replace("[", "(").Replace("]", ")").Replace("/", "_") : NAME;
            var go = new GameObject(tag != null ? name + " [" + tag + "]" : name);
            if (parent != null) go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(position, rotation);
            GameObjectUtility.EnsureUniqueNameForSibling(go);
            Undo.RegisterCreatedObjectUndo(go, "Create Cable Port");
            return go.transform;
        }

        /// <summary>
        /// つなぐ先の持ち主として見せる機材の名前。クリックした物が、見えている物の部品（例：スピーカーの子の網）なら、親の名前にする。
        /// 親に見た目が無いとき（まとめるだけのオブジェクト）は、クリックした物の名前のまま
        /// </summary>
        public static string OwnerName(Transform parent)
        {
            if (parent == null) return string.Empty;
            Transform outer = parent.parent;
            return outer != null && outer.GetComponent<Renderer>() != null ? outer.name : parent.name;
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

        // 「合う端子」のメニューの分類（この順に並べる）
        private static readonly string[] TAG_GROUPS = { L.N("音響"), L.N("映像・PC"), L.N("電源"), L.N("照明") };

        /// <summary>[ ] の中の名前を、画面に出す名前にする（ツールが知っている名前なら、いまの言語にする。手で書いたものは、そのまま）</summary>
        public static string TagLabel(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return tag;
            foreach (Tag known in TAGS)
            {
                if (known.text == tag || known.id == tag) return L.T(known.text);
            }
            return tag;
        }

        /// <summary>「合う端子」のメニューの項目（「音響/RCA」のように分類を付けた名前）と、その [ ] の中の名前。分類ごとにまとめた順</summary>
        public static void TagMenu(List<string> items, List<string> tags)
        {
            items.Clear();
            tags.Clear();
            foreach (string group in TAG_GROUPS)
            {
                foreach (Tag tag in TAGS)
                {
                    if (tag.group != group) continue;
                    items.Add(L.T(group) + "/" + L.T(tag.text));
                    tags.Add(Written(tag));
                }
            }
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
            // 名前を変える前に、このつなぐ先を使っているケーブルと、その記録を集める（変えたあとは探せない）
            var records = new List<KeyValuePair<GameObject, string>>();
            foreach (GameObject cable in CablesUsing(port))
            {
                CableData asset;
                if (!CableAssetBaker.TryFindAsset(cable, out asset)) continue;
                for (int end = 0; end < 2; end++)
                {
                    string path = end == 0 ? asset.fromPath : asset.toPath;
                    if (UsesPort(cable, asset, end == 0, port)) records.Add(new KeyValuePair<GameObject, string>(cable, path));
                }
            }
            Undo.RecordObject(port.gameObject, "Rename Cable Port");
            port.name = newName;
            GameObjectUtility.EnsureUniqueNameForSibling(port.gameObject);
            EditorUtility.SetDirty(port.gameObject);
            string newPath = CableAutoRouter.GetPath(port);
            // 記録の最後の名前だけを書き換える（機材ごと別の親の下へ移したケーブルは、記録の前のほうが今の場所と違う）
            string newLeaf = newPath.Substring(newPath.LastIndexOf('/') + 1);
            var done = new HashSet<GameObject>();
            foreach (KeyValuePair<GameObject, string> record in records)
            {
                int slash = record.Value.LastIndexOf('/');
                string renamed = (slash >= 0 ? record.Value.Substring(0, slash + 1) : "") + newLeaf;
                if (CableAutoRouter.RewritePathsReport(record.Key, record.Value, renamed, true).Changed) done.Add(record.Key);
            }
            return done.Count;
        }

        /// <summary>合う端子を変える（名前の [ ] を書き換える）。tag が空なら [ ] を外す。書き換えたケーブルの数を返す</summary>
        public static int SetExpected(Transform port, string tag)
        {
            if (port == null) return 0;
            string name = BaseName(port.name);
            if (name.Length == 0) name = NAME;
            return Rename(port, string.IsNullOrEmpty(tag) ? name : name + " [" + tag + "]");
        }

        /// <summary>つなぐ先を消す（Undo で戻せる）。つないであるケーブルは形を保ったまま残り、つなぐ先が見つからない状態になる</summary>
        public static void Delete(Transform port)
        {
            if (port == null) return;
            Undo.DestroyObjectImmediate(port.gameObject);
        }

        /// <summary>ケーブルのその端が、つなぐ先 port につないであるか（ケーブルから見て探す）</summary>
        private static bool UsesPort(GameObject cable, CableData asset, bool isStart, Transform port)
        {
            string path = isStart ? asset.fromPath : asset.toPath;
            if (string.IsNullOrEmpty(path)) return false;
            return CableAutoRouter.FindTerminal(cable.transform, path, CableAutoRouter.EndWorld(asset, cable, isStart)) == port;
        }

        /// <summary>つないであるケーブルの名前を並べる（3 本まで。それより多ければ「ほか n 本」）</summary>
        public static string DescribeUsers(List<GameObject> users)
        {
            if (users == null || users.Count == 0) return L.T("なし");
            var names = new List<string>();
            for (int i = 0; i < users.Count && i < 3; i++) names.Add(users[i].name);
            string text = string.Join(L.T("、"), names.ToArray());
            return users.Count > 3 ? L.F("{0}、ほか {1} 本", text, users.Count - 3) : text;
        }

        /// <summary>合う端子を変えたときの知らせ。つないであるケーブルの端子は変わらないことを書く</summary>
        public static string TagChangedText(string tag, int users, int wrong = 0)
        {
            string text = string.IsNullOrEmpty(tag) ? L.T("合う端子を「決めない」にしました。") : L.F("合う端子を「{0}」にしました。", tag);
            if (users <= 0) return text;
            text += L.F("つないであるケーブル {0} 本は、つながったままです。", users);
            if (string.IsNullOrEmpty(tag)) return text;
            // 直し方は「選んだつなぐ先」の枠に、ケーブルごとのボタンと一緒に出す（同じ文を 2 か所に出さない）
            return text + (wrong > 0 ? L.F("端子の違うケーブルが {0} 本あります（上の枠の知らせ）。", wrong) : L.T("どのケーブルの端子も合っています。"));
        }

        /// <summary>つなぐ先 port を使っている、シーンの保存済みのケーブル</summary>
        public static List<GameObject> CablesUsing(Transform port)
        {
            var found = new List<GameObject>();
            if (port == null) return found;
            foreach (MeshFilter filter in Object.FindObjectsOfType<MeshFilter>(true))
            {
                CableData asset;
                if (!CableAssetBaker.TryFindAsset(filter.gameObject, out asset)) continue;
                if (UsesPort(filter.gameObject, asset, true, port) || UsesPort(filter.gameObject, asset, false, port)) found.Add(filter.gameObject);
            }
            return found;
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
        /// つなぐ先につないである保存済みのケーブルのうち、その端の端子が、つなぐ先に合う端子と違うもの。
        /// 合う端子が決まっていなければ空。登録した端子（Custom）は調べない（ケーブル生成ウィンドウの知らせと同じ）。
        /// </summary>
        public static List<GameObject> MismatchedCables(Transform port)
        {
            var names = new List<GameObject>();
            if (port == null) return names;
            string path = CableAutoRouter.GetPath(port);
            if (string.IsNullOrEmpty(path)) return names;
            foreach (MeshFilter filter in Object.FindObjectsOfType<MeshFilter>(true))
            {
                CableData asset;
                if (!CableAssetBaker.TryFindAsset(filter.gameObject, out asset) || asset.settings == null) continue;
                bool wrong = false;
                for (int end = 0; end < 2 && !wrong; end++)
                {
                    bool isStart = end == 0;
                    if (!UsesPort(filter.gameObject, asset, isStart, port)) continue;
                    CableConnectorType connector = asset.settings.ResolvedConnector(isStart);
                    CableConnectorType expected;
                    string label;
                    wrong = connector != CableConnectorType.Custom && Mismatch(port, connector, out expected, out label);
                }
                if (wrong) names.Add(filter.gameObject);
            }
            return names;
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
