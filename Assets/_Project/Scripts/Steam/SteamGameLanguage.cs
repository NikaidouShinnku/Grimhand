#if !(UNITY_STANDALONE_WIN || UNITY_STANDALONE_LINUX || UNITY_STANDALONE_OSX || STEAMWORKS_WIN || STEAMWORKS_LIN_OSX)
#define DISABLESTEAMWORKS
#endif

#if !DISABLESTEAMWORKS
using Steamworks;
#endif

namespace Grimhand.Steam
{
    /// <summary>玩家在 Steam 里为本游戏选择的语言（如 schinese / english）；取不到时为空。</summary>
    public static class SteamGameLanguage
    {
        public static string Current
        {
            get
            {
#if DISABLESTEAMWORKS || UNITY_EDITOR
                return "";
#else
                return SteamManager.Initialized ? SteamApps.GetCurrentGameLanguage() : "";
#endif
            }
        }
    }
}
