using NUnit.Framework;
using UnityEngine;

namespace TokageWorks.Tests
{
    /// <summary>プリセットの欄の表示（いまの値がプリセットのままか）の判定</summary>
    public class CablePresetMatchTests
    {
        [Test]
        public void Matches_IsTrueRightAfterApply_AndFalseAfterChangingConnector()
        {
            for (int i = 0; i < CablePresets.TYPES.Length; i++)
            {
                var s = new CableSettings();
                CablePresets.ResetTypeFields(s);
                CablePresets.TYPES[i].Apply(s);
                Assert.IsTrue(CablePresets.Matches(s, i), CablePresets.TYPES[i].name);
            }

            var rca = new CableSettings();
            CablePresets.ResetTypeFields(rca);
            CablePresets.TYPES[0].Apply(rca);
            // 色は、プリセットが決めないので変えてよい
            rca.color = rca.color == CableColor.Red ? CableColor.Blue : CableColor.Red;
            Assert.IsTrue(CablePresets.Matches(rca, 0), "色を変えても、プリセットのまま");
            // 端子を変えたら、プリセットから外れる（開き直したときと同じく「カスタム」）
            rca.endConnector = rca.endConnector == CableConnectorType.Hdmi ? CableConnectorType.Rca : CableConnectorType.Hdmi;
            Assert.IsFalse(CablePresets.Matches(rca, 0), "端子を変えたら外れる");
            Assert.IsFalse(CablePresets.Matches(rca, -1));
            Assert.IsFalse(CablePresets.Matches(null, 0));
        }
    }
}
