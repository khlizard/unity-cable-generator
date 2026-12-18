using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TokageWorks
{
    /// <summary>文言の仕組み（L）のテスト。設定（EditorPrefs）は書き換えず、SetOverride だけを使う</summary>
    public class CableTextTests
    {
        private const string TEST_LANGUAGE = "x-test";

        [TearDown]
        public void TearDown()
        {
            L.LoadTable(TEST_LANGUAGE, null);
            L.SetOverride(null);
        }

        [Test]
        public void Japanese_ReturnsTheTextAsIs()
        {
            L.SetOverride(L.JAPANESE);
            Assert.AreEqual("ja", L.Current);
            Assert.AreEqual("重力でなじませる", L.T("重力でなじませる"));
            Assert.AreEqual("固定", L.T("固定", "中間点"));
            Assert.AreEqual("机が 12.5 cm 動きます", L.F("{0}が {1:F1} cm 動きます", "机", 12.5f));
        }

        [Test]
        public void Table_TranslatesAndFallsBackToTheSource()
        {
            L.LoadTable(TEST_LANGUAGE,
                "# 注釈\n" +
                "重力でなじませる\t\tSettle\r\n" +
                "固定\t\tPin\n" +
                "固定\t中間点\tLocked\n" +
                "{0}が {1:F1} cm 動きます\t\t{1:F1} cm: {0}\n" +
                "1 行目\\n2 行目\t\tline1\\nline2\n" +
                "訳が空\t\t\n");
            L.SetOverride(TEST_LANGUAGE);

            Assert.AreEqual(TEST_LANGUAGE, L.Current);
            Assert.AreEqual("Settle", L.T("重力でなじませる"));
            Assert.AreEqual("Pin", L.T("固定"));
            Assert.AreEqual("Locked", L.T("固定", "中間点"));
            Assert.AreEqual("Pin", L.T("固定", "表に無い文脈"), "文脈つきの訳が無ければ、文脈なしの訳");
            Assert.AreEqual("12.5 cm: 机", L.F("{0}が {1:F1} cm 動きます", "机", 12.5f), "訳で語順を変えられる");
            Assert.AreEqual("line1\nline2", L.T("1 行目\n2 行目"));
            Assert.AreEqual("訳が空", L.T("訳が空"));
            Assert.AreEqual("表に無い文", L.T("表に無い文"));
            Assert.AreEqual("", L.T(""));
            Assert.IsNull(L.T(null));
            CollectionAssert.Contains(L.Available, TEST_LANGUAGE);
        }

        [Test]
        public void LanguageWithoutTable_IsJapanese()
        {
            L.SetOverride("x-no-such-language");
            Assert.AreEqual("ja", L.Current);
            Assert.AreEqual("保存する", L.T("保存する"));
        }

        [Test]
        public void Pseudo_WrapsEveryText()
        {
            L.SetOverride(L.PSEUDO);
            Assert.AreEqual("pseudo", L.Current);
            Assert.AreEqual("【保存する】", L.T("保存する"));
            Assert.AreEqual("【固定】", L.T("固定", "中間点"));
            Assert.AreEqual("【机が 3 cm 動きます】", L.F("{0}が {1} cm 動きます", "机", 3));
            Assert.AreEqual("", L.T(""));
        }

        [Test]
        public void Each_TranslatesAList_AndNMarksWithoutTranslating()
        {
            string[] labels = { L.N("かんたん"), L.N("詳細") };
            Assert.AreSame(labels, L.Each(labels), "日本語のときは、同じ配列をそのまま返す");
            L.SetOverride(L.PSEUDO);
            Assert.AreEqual("かんたん", L.N("かんたん"), "N は印だけ");
            CollectionAssert.AreEqual(new[] { "【かんたん】", "【詳細】" }, L.Each(labels));
            Assert.AreEqual("かんたん", labels[0], "元の一覧は書き換えない");
        }

        /// <summary>
        /// 名前がデータになっている所は、言語を変えても同じ値のまま。画面に出す名前だけが変わる。
        /// （仮の言語は全部の文を 【 】 で囲むので、訳した文がデータや比較に流れていれば、ここで食い違う）
        /// </summary>
        [Test]
        public void OtherLanguage_ChangesOnlyWhatIsShown()
        {
            int[] typesJa;
            string[] labelsJa;
            string[] menuJa = CablePresets.BuildTypeMenu(out typesJa, out labelsJa);
            var itemsJa = new System.Collections.Generic.List<string>();
            var tagsJa = new System.Collections.Generic.List<string>();
            CablePort.TagMenu(itemsJa, tagsJa);

            L.SetOverride(L.PSEUDO);

            // プリセット：並び・分類・探し方は同じ。出す名前だけが変わる
            int[] types;
            string[] labels;
            string[] menu = CablePresets.BuildTypeMenu(out types, out labels);
            CollectionAssert.AreEqual(typesJa, types);
            Assert.AreEqual(menuJa.Length, menu.Length);
            Assert.AreEqual("【カスタム】", menu[0]);
            for (int i = 1; i < menu.Length; i++)
            {
                Assert.That(menu[i], Does.StartWith("【"), menu[i]);
                Assert.AreEqual(1, menu[i].Split('/').Length - 1, "分類/名前 の形のまま: " + menu[i]);
                Assert.That(labels[i], Does.Contain("【" + CablePresets.TYPES[types[i]].name + "】"));
            }
            foreach (CablePresets.Preset p in CablePresets.ALL)
            {
                Assert.AreSame(p, CablePresets.Find(p.name), "保存した名前で引ける");
                Assert.That(p.name, Does.Not.Contain("【"));
            }
            foreach (CablePresets.Preset type in CablePresets.TYPES)
            {
                Assert.IsTrue(CablePresets.HasCategory(type));
                CollectionAssert.Contains(CablePresets.CATEGORIES, CablePresets.CategoryOf(type));
            }
            Assert.AreEqual("その他", CablePresets.CategoryOf(new CablePresets.Preset { name = "分類の無い種類" }));
            Assert.AreSame(CablePresets.Find("置き方: 余りを束ねて置いた"), CablePresets.Find("置き方: 余りを巻いて置いた"), "前の版の名前でも引ける");
            foreach (CablePresets.Preset style in CablePresets.STYLES) Assert.AreEqual("【" + style.shortName + "】", style.ShortLabel);

            // 差し込み口：[ ] の読み方は同じ。日本語でないときは、[ ] に英数字の名前を書く（日本語が読めなくても分かるように）
            Assert.AreEqual("Port [phone]", CablePort.NameFor(CableConnectorType.Phone));
            Assert.AreEqual("phone", CablePort.TagOf(CableConnectorType.Phone));
            Assert.AreEqual("phone", CablePort.CanonicalTag("フォーン"), "日本語で書いてある名前も、メニューでは同じ項目として選ばれる");
            Assert.AreEqual("RCA, フォーン", CablePort.CanonicalTag("RCA, フォーン"), "手で書いた組み合わせは、そのまま");
            Assert.AreEqual("【フォーン】", CablePort.TagLabel("phone"));
            var items = new System.Collections.Generic.List<string>();
            var tags = new System.Collections.Generic.List<string>();
            CablePort.TagMenu(items, tags);
            Assert.AreEqual(tagsJa.Count, tags.Count);
            for (int i = 0; i < tags.Count; i++) Assert.AreEqual(CablePort.TypeOfTag(tagsJa[i]), CablePort.TypeOfTag(tags[i]), "同じ並びで、同じ端子を指す: " + tags[i]);
            Assert.AreEqual(itemsJa.Count, items.Count);
            Assert.AreEqual(23, tags.Count);
            Assert.AreEqual("【フォーン】", CablePort.TagLabel("フォーン"));
            Assert.AreEqual("手で書いた名前", CablePort.TagLabel("手で書いた名前"));
            foreach (string name in new[] { "Port [フォーン]", "Port [phone]", "Port [Phone]", "Port [フォーン 6.3mm]" })
            {
                var port = new GameObject(name);
                try
                {
                    var found = new System.Collections.Generic.List<CableConnectorType>();
                    string label;
                    Assert.IsTrue(CablePort.TryExpected(port.transform, found, out label), name);
                    CollectionAssert.AreEqual(new[] { CableConnectorType.Phone }, found, name);
                    Assert.AreEqual("【フォーン】", label);
                }
                finally { Object.DestroyImmediate(port); }
            }

            // 端子の名前：訳す前の名前は変わらない。短い名前は、訳す前に括弧を外してから訳す
            foreach (CableConnectorType type in System.Enum.GetValues(typeof(CableConnectorType)))
            {
                Assert.That(CableConnectorBuilder.SourceName(type), Does.Not.Contain("【"));
                string shortName = CableConnectorBuilder.ShortName(type, null);
                Assert.That(shortName, Does.StartWith("【").And.EndWith("】"), type.ToString());
                Assert.That(shortName, Does.Not.Contain("（"), "括弧の説明は外れている: " + type);
            }
        }

        [Test]
        public void Changing_RaisesChangedAndBumpsVersion()
        {
            int raised = 0;
            System.Action onChanged = () => raised++;
            L.Changed += onChanged;
            try
            {
                int before = L.Version;
                L.SetOverride(L.PSEUDO);
                Assert.AreEqual(1, raised);
                Assert.Greater(L.Version, before);
            }
            finally { L.Changed -= onChanged; }
        }

        [Test]
        public void Shipped_JapaneseAndEnglish()
        {
            // 言語が 2 つ以上あるので、最初の画面に言語の欄が出る
            CollectionAssert.AreEqual(new[] { "ja", "en" }, L.Available);
            L.SetOverride("en");
            Assert.AreEqual("en", L.Current);
            Assert.AreEqual("Save", L.T("保存"));
            Assert.AreEqual("日本語", CableEditSession.LanguageName(L.JAPANESE), "言語の名前は、どの言語でも同じ文字で出す");
            Assert.AreEqual("English", CableEditSession.LanguageName("en"));
        }

        [Test]
        public void EnglishPresetNames_DoNotSplitTheMenu()
        {
            // メニューでは「/」が下の階層、「&」が下線の印になる（「Mic / audio cable」が「Mic ▶」に分かれた）
            L.SetOverride("en");
            foreach (var type in CablePresets.TYPES)
            {
                foreach (string shown in new[] { L.T(type.name), L.T(type.category) })
                {
                    if (string.IsNullOrEmpty(shown)) continue;
                    StringAssert.DoesNotContain("/", shown, type.id);
                    StringAssert.DoesNotContain("&", shown, type.id);
                }
            }
        }

        [Test]
        public void EditorLanguageNames()
        {
            Assert.AreEqual("ja", L.NameOf(SystemLanguage.Japanese));
            Assert.AreEqual("en", L.NameOf(SystemLanguage.English));
            Assert.AreEqual("zh-CN", L.NameOf(SystemLanguage.ChineseSimplified));
            Assert.AreEqual("ko", L.NameOf(SystemLanguage.Korean));
            Assert.AreEqual("en", L.NameOf(SystemLanguage.French), "表を持たない言語は英語（英語の表も無ければ日本語）");
        }

        [Test]
        public void TestsRunInJapanese_WhateverThisPcIsSetTo()
        {
            // テストの始めに日本語にしてある（CableTestLanguage）。SetOverride(null) で戻しても、設定や Unity の言語にはならない
            Assert.AreEqual("ja", L.Current);
            L.SetOverride("en");
            Assert.AreEqual("en", L.Current);
            L.SetOverride(null);
            Assert.AreEqual("ja", L.Current);
        }

        [Test]
        public void Setting_IsNotTouchedByOverride()
        {
            string before = EditorPrefs.GetString(L.PREF_KEY, L.AUTO);
            L.SetOverride(L.PSEUDO);
            L.SetOverride(null);
            Assert.AreEqual(before, EditorPrefs.GetString(L.PREF_KEY, L.AUTO));
        }
    }
}
