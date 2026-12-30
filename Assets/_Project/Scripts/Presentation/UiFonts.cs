using UnityEngine;
using UnityEngine.UI;

namespace Grimhand.Presentation
{
    /// <summary>界面字体：正文黑体；大标题与按钮用宋体，英文标题用 Cinzel，与底图上的标题字一致。</summary>
    public static class UiFonts
    {
        const int TitleMinSize = 20;

        static Font _body;
        static Font _title;
        static Font _titleLatin;

        public static Font Body => _body != null ? _body : _body = Load("GrimhandBody");
        static Font Title => _title != null ? _title : _title = Load("GrimhandTitle");
        static Font TitleLatin => _titleLatin != null ? _titleLatin : _titleLatin = Load("GrimhandTitleLatin");

        static Font Load(string name)
        {
            var font = Resources.Load<Font>("Fonts/" + name);
            return font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        /// <summary>给一个文本选字体；数字（伤害、层数、价格）保持黑体，便于快速读数。</summary>
        public static void Apply(Text text)
        {
            var font = text.font;
            var isTitle = font != null && (font == _title || font == _titleLatin);
            var size = text.resizeTextForBestFit ? text.resizeTextMaxSize : text.fontSize;
            if (isTitle || size >= TitleMinSize && (text.fontStyle & FontStyle.Bold) != 0)
            {
                var script = ScriptOf(text.text);
                if (script != 0)
                {
                    var wanted = script == 2 ? Title : TitleLatin;
                    if (font != wanted)
                        text.font = wanted;
                    if (text.fontStyle != FontStyle.Normal)
                        text.fontStyle = FontStyle.Normal;
                    return;
                }
            }

            if (font != Body && !isTitle)
                text.font = Body;
        }

        /// <summary>0 没有文字，1 只有拉丁字母，2 含中文。</summary>
        static int ScriptOf(string value)
        {
            var result = 0;
            if (value == null)
                return result;

            foreach (var c in value)
            {
                if (c >= '\u2e80')
                    return 2;
                if (c is >= 'A' and <= 'Z' or >= 'a' and <= 'z')
                    result = 1;
            }

            return result;
        }
    }
}
