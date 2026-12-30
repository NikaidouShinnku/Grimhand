using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation.Battle
{
    /// <summary>
    /// 先换行、放不下再缩小字号。Text 自带的 Best Fit 会为了不拆开没有空格的中文而过度缩小。
    /// </summary>
    [DefaultExecutionOrder(32001)]
    [RequireComponent(typeof(Text))]
    public sealed class WrappedTextFitter : MonoBehaviour
    {
        const float UsableHeight = 0.86f;
        static readonly TextGenerator Generator = new();

        Text _text;
        int _min;
        int _max;
        string _fittedText;
        Vector2 _fittedSize;

        public static void Apply(Text text, int min, int max)
        {
            var fitter = text.GetComponent<WrappedTextFitter>();
            if (fitter == null)
                fitter = text.gameObject.AddComponent<WrappedTextFitter>();

            fitter._text = text;
            text.resizeTextForBestFit = false;
            if (fitter._min == min && fitter._max == max)
                return;

            fitter._min = min;
            fitter._max = max;
            fitter._fittedText = null;
            fitter.Fit();
        }

        void LateUpdate() => Fit();

        void Fit()
        {
            if (_text == null || _text.font == null)
                return;

            var size = _text.rectTransform.rect.size;
            if (size.x < 1f || size.y < 1f || (_fittedText == _text.text && _fittedSize == size))
                return;

            _fittedText = _text.text;
            _fittedSize = size;
            var settings = _text.GetGenerationSettings(new Vector2(size.x, 0f));
            settings.resizeTextForBestFit = false;
            var chosen = _min;
            for (var candidate = _max; candidate > _min; candidate--)
            {
                settings.fontSize = candidate;
                if (Generator.GetPreferredHeight(_fittedText, settings) / _text.pixelsPerUnit > size.y * UsableHeight)
                    continue;

                chosen = candidate;
                break;
            }

            _text.fontSize = chosen;
        }
    }
}
