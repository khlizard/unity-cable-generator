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
            Assert.AreEqual("⟦保存する⟧", L.T("保存する"));
            Assert.AreEqual("⟦固定⟧", L.T("固定", "中間点"));
            Assert.AreEqual("⟦机が 3 cm 動きます⟧", L.F("{0}が {1} cm 動きます", "机", 3));
            Assert.AreEqual("", L.T(""));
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
        public void Shipped_OnlyJapanese_SoNoLanguageSwitchIsShown()
        {
            // 2 つ目の言語の表を入れるまで、切り替えの欄は出さない。表を足したら、欄と一緒にこのテストを直す
            CollectionAssert.AreEqual(new[] { "ja" }, L.Available);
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
        public void Auto_FollowsTheEditorLanguage_AndFallsBackToJapanese()
        {
            // 設定が自動で、表がまだ無いので、Unity が何語でも日本語になる
            if (EditorPrefs.GetString(L.PREF_KEY, L.AUTO) != L.AUTO) Assert.Ignore("この PC では言語を選んである");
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
