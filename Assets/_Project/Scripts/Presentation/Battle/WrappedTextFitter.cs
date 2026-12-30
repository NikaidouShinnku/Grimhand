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
        const float UsableHeight = 0.90f;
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
            settings.verticalOverflow = VerticalWrapMode.Overflow;
            var value = _fittedText;
            for (var candidate = _max; candidate >= _min; candidate--)
            {
                settings.fontSize = candidate;
                _text.fontSize = candidate;
                if (Overflows(_fittedText, settings, size.y))
                    continue;

                // 标点换行可能多占一行，要连它一起放得下
                value = KeepPunctuationOffLineStart(_fittedText, settings);
                if (!Overflows(value, settings, size.y))
                    break;
            }

            if (value == _text.text)
                return;

            _text.text = value;
            _fittedText = value;
        }

        bool Overflows(string value, TextGenerationSettings settings, float height) =>
            Generator.GetPreferredHeight(value, settings) / _text.pixelsPerUnit > height * UsableHeight;

        /// <summary>中文标点不放在行首：把上一行最后一个字一起带到下一行。</summary>
        static string KeepPunctuationOffLineStart(string value, TextGenerationSettings settings)
        {
            const string closing = "，。、；：！？）】」%";
            const int maxFixes = 4;
            settings.updateBounds = false;
            for (var pass = 0; pass < maxFixes; pass++)
            {
                Generator.Populate(value, settings);
                var at = -1;
                for (var i = 1; i < Generator.lineCount; i++)
                {
                    var start = Generator.lines[i].startCharIdx;
                    if (start < 2 || start >= value.Length
                        || value[start - 1] is '\n' or '>' || value[start - 2] == '\n')
                        continue;

                    // “10HP” 这类连写也不能被换行拆成两截
                    var splitsWord = IsWordChar(value[start]) && IsWordChar(value[start - 1]);
                    if (!splitsWord && closing.IndexOf(value[start]) < 0)
                        continue;

                    at = start - 1;
                    break;
                }

                if (at < 0)
                    break;

                // 数字和英文单词不从中间断开
                while (at > 1 && IsWordChar(value[at]) && IsWordChar(value[at - 1]))
                    at--;
                if (value[at - 1] == '\n')
                    break;

                value = value.Insert(at, "\n");
            }

            return value;
        }

        static bool IsWordChar(char c) => c < 128 && (char.IsLetterOrDigit(c) || c is '+' or '-' or '.');
    }
}
