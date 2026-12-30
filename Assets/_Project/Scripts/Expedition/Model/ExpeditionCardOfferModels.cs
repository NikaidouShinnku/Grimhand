using System.Collections.Generic;
using Grimhand.Battle.Model;
using Grimhand.Expedition;

namespace Grimhand.Expedition.Model
{
    public enum ExpeditionCardOfferContext
    {
        RewardPickup,
        Shop,
        Event,
        Altar,
        CardPack
    }

    public sealed class ExpeditionPendingCardOffer
    {
        public string OwnerCharacterId { get; set; } = "";
        public CardTemplate Template { get; set; }
        public ExpeditionCardOfferContext Context { get; set; }
        public int SourceRewardPackIndex { get; set; } = -1;
        public int SourceShopSlotIndex { get; set; } = -1;
        public string SourcePackId { get; set; } = "";
    }

    public sealed class ExpeditionPendingCardPackOffer
    {
        public string PackId { get; set; } = "";
        public ExpeditionCardOfferContext Context { get; set; }
        public int RewardPackIndex { get; set; } = -1;
        public int ShopSlotIndex { get; set; } = -1;
        public List<CardPackChoice> Choices { get; } = new();
    }

    public sealed class ExpeditionCardAltarMemberDraft
    {
        public int CollectionCardIndex { get; set; } = -1;
        public string ReplaceDeckCardKey { get; set; } = "";
        /// <summary>本角色本趟祭坛是否已确认取出过一张。</summary>
        public bool Confirmed { get; set; }
        public bool HasSelection => CollectionCardIndex >= 0;
    }

    [System.Flags]
    public enum AltarService
    {
        None = 0,
        Campfire = 1,
        Summon = 2,
        Upgrade = 4,
        Rest = 8,
        Engrave = 16
    }

    public sealed class ExpeditionCardAltarState
    {
        public int SourceLayer { get; set; }
        /// <summary>本祭坛是否已用过一次刻印（任意方式）。</summary>
        public bool EngraveSlotUsed { get; set; }
        /// <summary>本祭坛的免费生火休整是否已用。</summary>
        public bool CampfireUsed { get; set; }
        /// <summary>本祭坛已经用过的服务种类。</summary>
        public AltarService UsedServices { get; set; }

        public Dictionary<string, ExpeditionCardAltarMemberDraft> Drafts { get; } = new();

        public ExpeditionCardAltarMemberDraft GetOrCreateDraft(string memberId)
        {
            if (!Drafts.TryGetValue(memberId, out var draft))
            {
                draft = new ExpeditionCardAltarMemberDraft();
                Drafts[memberId] = draft;
            }

            return draft;
        }
    }
}
