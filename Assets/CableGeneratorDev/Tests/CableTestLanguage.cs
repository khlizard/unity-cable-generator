#if UNITY_EDITOR
using NUnit.Framework;

namespace TokageWorks
{
    /// <summary>
    /// テストを回すあいだ、画面とログの文を日本語にする（テストは日本語の文で結果を確かめる）。
    /// この PC の言語の設定や、Unity の言語が英語でも、結果が変わらないようにする。設定（EditorPrefs）は書き換えない
    /// </summary>
    [SetUpFixture]
    public class CableTestLanguage
    {
        [OneTimeSetUp]
        public void Begin()
        {
            L.SetTestLanguage(L.JAPANESE);
        }

        [OneTimeTearDown]
        public void End()
        {
            L.SetTestLanguage(null);
        }
    }
}
#endif
