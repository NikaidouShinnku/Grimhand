using System.Collections.Generic;
using Grimhand.Battle.Model;
using Grimhand.Expedition.Model;
using Grimhand.Expedition.Shop;

namespace Grimhand.Expedition
{
    public sealed class ExpeditionRunState
    {
        public ExpeditionPhase Phase { get; set; } = ExpeditionPhase.RouteSelect;
        public int BattlesWon { get; set; }
        public int TargetBattleCount { get; set; } = 9;
        public int Gold { get; set; }
        public int LastGoldReward { get; set; }
        public int LastXpReward { get; set; }
        /// <summary>本局实际领取到的金币累计（不含花费扣减）。</summary>
        public int TotalGoldGained { get; set; }
        /// <summary>本次远征在商店删过几张牌（决定下次删牌价格）。</summary>
        public int ShopCardRemovals { get; set; }
        /// <summary>本次远征的出发层（1 / 16 / 31）。</summary>
        public int MapStartLayer { get; set; } = 1;
        /// <summary>本次远征的深渊契约等级；0 为普通难度。</summary>
        public int Difficulty { get; set; }
        /// <summary>本次通关刚解锁的契约等级，仅供结算界面提示。</summary>
        public int NewlyUnlockedDifficulty { get; set; }
        /// <summary>本局进入经验池的经验累计（战斗/事件等）。</summary>
        public int TotalXpGained { get; set; }
        /// <summary>v0.8：全队共享经验池，祭坛节点手动分配。</summary>
        public int SharedXpPool { get; set; }
        public bool LastBattleWasElite { get; set; }
        public bool LastBattleWasBoss { get; set; }
        public int LastBattleFloor { get; set; } = 1;
        public ExpeditionPendingEventAftermath PendingEventAftermath { get; set; }
        /// <summary>事件确认结算时使用的预掷结果（0–99）。</summary>
        public int? EventResolutionFixedRoll100 { get; set; }
        public string LastEventMessage { get; set; } = "";
        public List<PartyMemberSnapshot> Party { get; } = new();
        public List<string> Relics { get; } = new();
        public Dictionary<string, int> RelicGrowthTiers { get; } = new();
        public HashSet<string> UsedEventIds { get; } = new();
        public HashSet<string> EventFlags { get; } = new();
        public List<string> ConsumableSlots { get; } = new();
        public List<string> RunAcquisitionLog { get; } = new();
        public string PendingConsumableOfferId { get; set; } = "";
        public ExpeditionPendingCardOffer PendingCardOffer { get; set; }
        public ExpeditionPendingCardPackOffer PendingCardPackOffer { get; set; }
        public ExpeditionCardAltarState CardAltar { get; set; }
        /// <summary>开局时军营收藏的卡牌 ID（memberId → 10 张）；祭坛只读此快照，避免战后 party 快照丢字段。</summary>
        public Dictionary<string, List<string>> RunStartCampDecks { get; } = new();
        /// <summary>本局各角色已从收藏取走的槽位（memberId → indices）。</summary>
        public Dictionary<string, HashSet<int>> ExtractedCampCollectionIndices { get; } = new();
        public ExpeditionRunModifiers Modifiers { get; } = new();
        public ExpeditionMapState Map { get; set; }
        public int MiracleLeafUsesRemaining { get; set; } = -1;
        public List<ExpeditionRouteOption> PendingRoutes { get; } = new();
        public BattleConfig CurrentBattleConfig { get; set; }
        /// <summary>本场战斗种子（进战后写入；Continue 重建战斗时复用，避免敌人/洗牌变化）。</summary>
        public int CurrentBattleSeed { get; set; }
        public string CurrentBossDisplayName { get; set; } = "";
        public ExpeditionRewardPickup PendingRewardPickup { get; set; }
        public ExpeditionPendingEvent PendingEvent { get; set; }
        public Expedition.Events.ExpeditionEventInteractionState EventInteraction { get; set; }
        public string PendingEventBattleKey { get; set; } = "";
        public int PendingEventBattleBonusXp { get; set; }
        public ExpeditionRewardPickup PendingEventBattleVictoryReward { get; set; }
        public ExpeditionRewardPickup PendingDeferredReward { get; set; }
        public ExpeditionPendingShrine PendingShrine { get; set; }
        public ExpeditionShopState Shop { get; } = new();
        public ExpeditionTalentRunState TalentRun { get; } = new();
        /// <summary>远征级额外牌池（诅咒等），不计入角色 10 张上限，不可放弃。</summary>
        public List<CardTemplate> RunWideBonusCards { get; } = new();
        /// <summary>v0.9：巫妖灵魂挽歌 — 整场远征累计进入虚化次数。</summary>
        public int V09EtherealEntryCount { get; set; }
        /// <summary>v0.9：战术大师 — 整场远征累计应对成功次数。</summary>
        public int V09ExpeditionRespondSuccessCount { get; set; }
        /// <summary>v0.9：沙矛重塑 — 整场远征累计打出的消耗牌张数。</summary>
        public int V09SandSpearExhaustCardsPlayed { get; set; }
        public string PendingTravelerGiftRelicId { get; set; } = "";
        public string PendingTravelerGiftCurseOwnerId { get; set; } = "";
        /// <summary>宝箱奖励 UI 已开启（Continue 后恢复用）。</summary>
        public bool ChestRewardRevealed { get; set; }
        /// <summary>营地训练场：不走远征结算/存档，仅用于卡组测试。</summary>
        public bool IsTrainingGround { get; set; }

        /// <summary>新手教程短途远征：固定节点与教学提示。</summary>
        public bool IsTutorialRun { get; set; }
        public bool WasAbandoned { get; set; }

        /// <summary>没走完全图就主动收队：算完成，不算战败或放弃。</summary>
        public bool WasExtracted =>
            Phase == ExpeditionPhase.RunComplete && Map != null && Map.NodesCompleted < Map.ChapterLayerCount;
        public bool AchievementsDisabled { get; set; }
        public bool AchievementRelicEvolved { get; set; }
        public int AchievementBattleStartConsumableCount { get; set; }

        /// <summary>本局已成功刻印过的牌实例 Id（不可再刻）。</summary>
        public HashSet<string> EngravedDeckInstanceIds { get; } = new();

        /// <summary>本局从祭坛收藏提取出的牌实例 Id（不可刻印）。</summary>
        public HashSet<string> AltarExtractedDeckInstanceIds { get; } = new();

        /// <summary>战斗进度刻印进行中。</summary>
        public List<PendingCardEngraving> PendingCardEngravings { get; } = new();
    }
}
