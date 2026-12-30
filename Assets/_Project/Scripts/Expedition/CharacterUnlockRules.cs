using Grimhand.Expedition.Model;

namespace Grimhand.Expedition
{
    public interface ICharacterUnlockProfile
    {
        CampMetaState Meta { get; }
    }

    /// <summary>角色解锁：第一次冒险就能摸到新角色，不要求先击败 Boss。</summary>
    public static class CharacterUnlockRules
    {
        public const int BerserkerUnlockFloor = 5;
        public const int LichUnlockFloor = 10;

        public const string LockedDescription = "在远征中抵达并战胜第5层的敌人后解锁。";

        public static string GetLockedDescription(string id) =>
            id == TalentCatalog.LichQueenId
                ? "在远征中抵达并战胜第10层的敌人后解锁。"
                : LockedDescription;

        public static bool IsUnlocked(CampMetaState meta, string id) => id switch
        {
            TalentCatalog.BerserkerId => meta?.BerserkerUnlocked == true,
            TalentCatalog.LichQueenId => meta?.LichUnlocked == true,
            _ => true
        };

        public static System.Collections.Generic.List<string> CollectUnlocked(
            CampMetaState meta,
            System.Collections.Generic.IEnumerable<string> ids)
        {
            var result = new System.Collections.Generic.List<string>();
            if (ids == null)
                return result;

            foreach (var id in ids)
            {
                if (IsUnlocked(meta, id))
                    result.Add(id);
            }

            return result;
        }

        /// <summary>每次通过一层都调用；达到层数即解锁，跳层或事件过层也算。</summary>
        public static bool RecordFloorReached(CampMetaState meta, int floor, bool training, bool tutorial)
        {
            if (meta == null || training || tutorial)
                return false;

            var changed = false;
            if (floor >= BerserkerUnlockFloor && !meta.BerserkerUnlocked)
            {
                meta.BerserkerUnlocked = true;
                meta.GetOrCreate(TalentCatalog.BerserkerId);
                changed = true;
            }

            if (floor >= LichUnlockFloor && !meta.LichUnlocked)
            {
                meta.LichUnlocked = true;
                meta.GetOrCreate(TalentCatalog.LichQueenId);
                changed = true;
            }

            return changed;
        }
    }
}
