using System;
using Grimhand.Core;
using UnityEngine;

namespace Grimhand.Presentation.Localization
{
    /// <summary>当前显示语言。规则、存档与配置始终用中文原文，翻译只发生在显示层。</summary>
    public static class GameLanguage
    {
        const string PreferenceKey = "grimhand.language";

        static bool _loaded;
        static bool _english;
        static TextTranslator _translator;

        public static event Action Changed;

        public static bool IsEnglish
        {
            get
            {
                if (_loaded)
                    return _english;

                _loaded = true;
                var saved = PlayerPrefs.GetString(PreferenceKey, "");
                _english = saved.Length > 0 ? saved == "en" : !SystemPrefersChinese();
                return _english;
            }
        }

        public static TextTranslator Translator =>
            _translator ??= new TextTranslator(Resources.Load<TextAsset>("Localization/en")?.text);

        public static void Set(bool english)
        {
            if (IsEnglish == english)
                return;

            _english = english;
            PlayerPrefs.SetString(PreferenceKey, english ? "en" : "zh");
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        public static string Tr(string chinese) => IsEnglish ? Translator.Translate(chinese) : chinese;

        static bool SystemPrefersChinese()
        {
            var steam = Grimhand.Steam.SteamGameLanguage.Current;
            if (!string.IsNullOrEmpty(steam))
                return steam is "schinese" or "tchinese";

            return Application.systemLanguage is SystemLanguage.Chinese
                or SystemLanguage.ChineseSimplified
                or SystemLanguage.ChineseTraditional;
        }
    }
}
