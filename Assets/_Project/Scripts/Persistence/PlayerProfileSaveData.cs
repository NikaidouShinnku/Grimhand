using System;

namespace Grimhand.Persistence
{
    [Serializable]
    public sealed class PlayerProfileSaveData
    {
        public int saveVersion;
        public string lastSavedUtc = "";
        public string integrityHash = "";
        public int accountGold;
        public int collectionCapacity;
        public string[] collectionEntries = Array.Empty<string>();
        public bool[] collectionEngravedFlags = Array.Empty<bool>();
        public CharacterMetaProgressDto[] characters = Array.Empty<CharacterMetaProgressDto>();
        public CampMemberLoadoutDto[] rosterMembers = Array.Empty<CampMemberLoadoutDto>();
        public bool hasActiveRun;
        public int activeRunVersion;
        public int activeRunMapStartLayer = 1;
        public int activeRunSeed;
        public string activeRunRngState = "1";
        public int activeRunMetaGoldSynced;
        public string activeRunJson = "";
        public string[] seenEnemyIds = Array.Empty<string>();
        public string[] seenEnemyCardIds = Array.Empty<string>();
        public string[] seenRelicIds = Array.Empty<string>();
        public bool hasCompletedTutorial;
        public bool berserkerUnlocked;
        public bool lichUnlocked;
        public string[] achievementIds = Array.Empty<string>();
        public int completedEngravings;
        public string achievementSteamAccountId = "";
        /// <summary>已不使用；仅为兼容 v9 存档的签名格式保留。</summary>
        public int highestChapterUnlocked = 1;
        // v10：深渊契约。新字段只能继续追加在末尾。
        public int difficultyUnlocked;
        public int difficultySelected;
    }

    [Serializable]
    public sealed class CharacterMetaProgressDto
    {
        public string characterDefinitionId = "";
        public int outOfRunLevel;
        public int outOfRunXp;
        public string selectedSlot1TalentId = "";
        public string selectedSlot2TalentId = "";
    }

    [Serializable]
    public sealed class CampMemberLoadoutDto
    {
        public string characterDefinitionId = "";
        public string displayName = "";
        public string[] deckCardIds = Array.Empty<string>();
        public int[] deckCollectionEntryIndices = Array.Empty<int>();
    }
}
