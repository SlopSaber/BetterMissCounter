using CountersPlus.Custom;
using TMPro;
using UnityEngine;

namespace BetterMissCounter
{
    public class CounterPreview : ICounterPreview
    {
        public void Render(CounterPreviewContext preview)
        {
            TMP_Text top = preview.CreateText();
            top.fontSize = 3f;
            top.text = TestConfig.Instance.TopText;
            top.color = TestConfig.Instance.TopColor;

            TMP_Text misses = preview.CreateText(new Vector3(0, -0.35f, 0));
            misses.fontSize = 4f;
            misses.text = "2";
            misses.color = TestConfig.Instance.LessColor;

            TMP_Text bottom = preview.CreateText(new Vector3(0, -0.65f, 0));
            bottom.fontSize = 2f;
            bottom.text = TestConfig.Instance.BottomText + "3";
            bottom.color = TestConfig.Instance.BottomColor;
        }
    }
}
