using System.Collections.Generic;
using Grimhand.Expedition.Model;

namespace Grimhand.Expedition
{
    /// <summary>
    /// 军营卡组 = 远征起始卡组：前 7 个槽位默认是角色初始牌，放入收藏牌就替换对应初始牌；
    /// 后 3 个槽位是额外携带位，空着就不带。
    /// </summary>
    public static class CampStarterDeckRules
    {
        /// <summary>某个军营槽位实际会带进远征的牌；没有则返回空串。</summary>
        public static string ResolveSlotCardId(
            IReadOnlyList<string> starterCardIds,
            IReadOnlyList<string> campDeckCardIds,
            int slot)
        {
            if (campDeckCardIds != null && slot >= 0 && slot < campDeckCardIds.Count
                && !string.IsNullOrEmpty(campDeckCardIds[slot]))
                return campDeckCardIds[slot];

            return starterCardIds != null && slot >= 0 && slot < starterCardIds.Count
                ? starterCardIds[slot] ?? ""
                : "";
        }

        public static List<string> ResolveBattleDeck(
            IReadOnlyList<string> starterCardIds,
            IReadOnlyList<string> campDeckCardIds)
        {
            var slots = System.Math.Max(
                CampRosterState.DeckSize,
                starterCardIds?.Count ?? 0);
            var result = new List<string>();
            for (var slot = 0; slot < slots; slot++)
            {
                var cardId = ResolveSlotCardId(starterCardIds, campDeckCardIds, slot);
                if (!string.IsNullOrEmpty(cardId))
                    result.Add(cardId);
            }

            return result;
        }

        public static void ApplyAsBattleBase(ExpeditionConfig config, PartyMemberSnapshot member)
        {
            if (config == null || member == null)
                return;

            var starters = ExpeditionRunDeckCatalog.GetStarterCardIds(config, member.CharacterDefinitionId);
            if (starters.Count == 0)
                return;

            var deck = ResolveBattleDeck(starters, member.CampDeckCardIds);
            member.CampDeckCardIds.Clear();
            member.CampDeckCardIds.AddRange(deck);
            member.UsesCampDeckAsBattleBase = true;
        }
    }
}
