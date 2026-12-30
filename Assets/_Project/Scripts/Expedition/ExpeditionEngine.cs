using System.Collections.Generic;
using Grimhand.Battle;
using Grimhand.Battle.Consumables;
using Grimhand.Battle.Model;
using Grimhand.Core;
using Grimhand.Expedition.Events;
using Grimhand.Expedition.Map;
using Grimhand.Expedition.Model;
using Grimhand.Expedition.Shop;

namespace Grimhand.Expedition
{
    public sealed class ExpeditionEngine
    {
        readonly ExpeditionConfig _config;
        readonly BattleRng _rng;
        readonly ExpeditionRunState _run = new();

        public ExpeditionEngine(ExpeditionConfig config)
        {
            _config = config ?? new ExpeditionConfig();
            _rng = new BattleRng(_config.RunSeed);
            _run.TargetBattleCount = _config.TargetBattleCount > 0
                ? _config.TargetBattleCount
                : _config.ChapterLayerCount - 1;
        }

        public ExpeditionRunState Run => _run;
        public ExpeditionConfig Config => _config;
        public void CheckAchievementProgress() => AchievementRules.CheckRunProgress(_run, MetaProfile, _config);
        /// <summary>局外档案（刻印扣局外金 / 写入收藏）。由 BattleSession 绑定。</summary>
        public IExpeditionMetaProfile MetaProfile { get; set; }

        public ulong RngState
        {
            get => _rng.State;
            set => _rng.RestoreState(value);
        }

        public static ExpeditionRunState CloneRunState(ExpeditionRunState source) =>
            ExpeditionRunStateCopy.Clone(source);

        public ExpeditionRunState ExportRunState() => ExpeditionRunStateCopy.Clone(_run, _config);

        public void ResumeRun(ExpeditionRunState run, ulong rngState)
        {
            if (run == null)
                throw new System.ArgumentNullException(nameof(run));

            ExpeditionRunStateCopy.CopyInto(ExpeditionRunStateCopy.Clone(run, _config), _run, _config);
            _run.AchievementsDisabled |= ExpeditionRegionRules.IsBossTestStartLayer(_config.MapStartLayer) || _run.IsTrainingGround || _run.IsTutorialRun;
            _rng.RestoreState(rngState);
            MigrateLegacyLongMap();

            if (_run.Phase == ExpeditionPhase.InBattle)
                RebuildCurrentBattleForResume();
            else
                ReconcileAfterResume();
        }

        /// <summary>v0.11 的 60 层长图存档：按进度比例换到新的 45 层分支地图，队伍、遗物、卡组全部保留。</summary>
        void MigrateLegacyLongMap()
        {
            if (_run.Map == null || _run.IsTutorialRun || _run.IsTrainingGround
                || _run.Map.ChapterLayerCount != ExpeditionRegionRules.LegacyFullLayerCount
                || _run.Phase is ExpeditionPhase.RunComplete or ExpeditionPhase.RunFailed)
                return;

            var completed = _run.Map.NodesCompleted * ExpeditionRegionRules.FullLayerCount
                            / ExpeditionRegionRules.LegacyFullLayerCount;
            _run.Map = ExpeditionMapGenerator.Generate(_config, _run, _rng);
            _run.Map.NodesCompleted = System.Math.Min(completed, ExpeditionRegionRules.FullLayerCount - 1);
            _run.PendingEvent = null;
            _run.PendingEventAftermath = null;
            _run.EventInteraction = null;
            _run.PendingShrine = null;
            _run.CardAltar = null;
            _run.PendingEventBattleKey = "";
            _run.PendingEventBattleVictoryReward = null;
            _run.CurrentBattleConfig = null;
            _run.CurrentBattleSeed = 0;
            _run.Shop.Clear();
            if (_run.Phase != ExpeditionPhase.RewardPickup)
            {
                _run.PendingRewardPickup = null;
                _run.PendingCardOffer = null;
                _run.PendingCardPackOffer = null;
                _run.Phase = ExpeditionPhase.RouteSelect;
            }

            LoadRoutesForNextLayer();
        }

        /// <summary>Continue 后修复半开奖励、卡包三选一、事件交互等中间态。</summary>
        public void ReconcileAfterResume()
        {
            ReconcilePendingCardOffer();
            ReconcilePendingCardPackOffer();
            ReconcileChestRewardState();
            ReconcileEventInteraction();
            ReconcileRouteSelect();
            ReconcileRewardPickupProgress();
        }

        void ReconcilePendingCardOffer()
        {
            var offer = _run.PendingCardOffer;
            if (offer == null)
                return;

            if (offer.Template == null || string.IsNullOrEmpty(offer.Template.DefinitionId))
            {
                _run.PendingCardOffer = null;
                return;
            }

            ExpeditionBattleConfigBuilder.HydrateTemplateFromCatalog(offer.Template, _config.PlayerCardCatalog);
        }

        void ReconcilePendingCardPackOffer()
        {
            var offer = _run.PendingCardPackOffer;
            if (offer == null)
                return;

            var hasValidChoice = false;
            foreach (var choice in offer.Choices)
            {
                if (choice?.Template == null || string.IsNullOrEmpty(choice.Template.DefinitionId))
                    continue;

                ExpeditionBattleConfigBuilder.HydrateTemplateFromCatalog(choice.Template, _config.PlayerCardCatalog);
                hasValidChoice = true;
            }

            if (hasValidChoice)
                return;

            offer.Choices.Clear();
            if (CardPackIds.IsValid(offer.PackId))
            {
                var choices = CardPackRoller.RollChoices(offer.PackId, _config, _run, _rng);
                if (choices.Count > 0)
                {
                    offer.Choices.AddRange(choices);
                    return;
                }
            }

            _run.PendingCardPackOffer = null;
        }

        void ReconcileChestRewardState()
        {
            if (_run.Phase != ExpeditionPhase.RewardPickup
                || _run.PendingRewardPickup?.Kind != RewardPickupKind.Chest)
            {
                return;
            }

            if (_run.ChestRewardRevealed)
                return;

            // 仅在断线恢复且已有领取进度时跳过关闭态；
            // 否则会把新宝箱直接标成已开启，导致点击 RevealChest / 开箱音效永不触发。
            if (HasResolvedRewardProgress(_run.PendingRewardPickup))
                _run.ChestRewardRevealed = true;
        }

        static bool HasResolvedRewardProgress(ExpeditionRewardPickup rewards)
        {
            if (rewards == null)
                return false;

            if (rewards.HasGold && (rewards.GoldClaimed || rewards.GoldSkipped))
                return true;
            if (rewards.HasRelic && (rewards.RelicClaimed || rewards.RelicSkipped))
                return true;
            if (rewards.HasCard && (rewards.CardClaimed || rewards.CardSkipped))
                return true;
            if (rewards.HasConsumable && (rewards.ConsumableClaimed || rewards.ConsumableSkipped))
                return true;
            if (rewards.HasStatBonus && (rewards.StatClaimed || rewards.StatSkipped))
                return true;

            foreach (var pack in rewards.CardPacks)
            {
                if (pack != null && pack.IsResolved)
                    return true;
            }

            return false;
        }

        void ReconcileEventInteraction()
        {
            if (_run.Phase != ExpeditionPhase.EventInteraction || _run.EventInteraction == null)
                return;

            if (_run.EventInteraction.StepIndex >= _run.EventInteraction.Steps.Count)
                FinishEventInteractionSequence();
        }

        void ReconcileRouteSelect()
        {
            if (_run.Phase != ExpeditionPhase.RouteSelect || _run.PendingRoutes.Count > 0)
                return;

            LoadRoutesForNextLayer();
        }

        void ReconcileRewardPickupProgress()
        {
            if (_run.Phase != ExpeditionPhase.RewardPickup)
                return;

            var rewards = _run.PendingRewardPickup;
            if (rewards == null || !rewards.HasAnyReward)
            {
                _run.PendingRewardPickup = null;
                TryAdvanceFromRewardPickup();
                return;
            }

            if (rewards.IsFullyResolved)
                TryAdvanceFromRewardPickup();
        }

        void FailRun(string message)
        {
            _run.Phase = ExpeditionPhase.RunFailed;
            _run.PendingRoutes.Clear();
            _run.PendingRewardPickup = null;
            _run.PendingEventBattleKey = "";
            _run.PendingEventBattleVictoryReward = null;
            _run.PendingEvent = null;
            _run.PendingEventAftermath = null;
            _run.EventInteraction = null;
            _run.PendingCardOffer = null;
            _run.PendingCardPackOffer = null;
            _run.PendingShrine = null;
            _run.CardAltar = null;
            if (!string.IsNullOrEmpty(message))
                _run.LastEventMessage = message;
        }

        bool TryFailRunIfPartyWiped(string message = "队伍全员倒下，远征失败。")
        {
            if (_run.Phase is ExpeditionPhase.RunComplete or ExpeditionPhase.RunFailed)
                return false;

            if (!ExpeditionPartyRules.IsPartyWiped(_run.Party))
                return false;

            FailRun(message);
            return true;
        }

        public void RebuildCurrentBattleForResume()
        {
            if (_run.Phase != ExpeditionPhase.InBattle)
                return;

            _run.CurrentBattleConfig = null;

            if (!string.IsNullOrEmpty(_run.PendingEventBattleKey))
            {
                RecordLastBattleContext(CurrentBattleNumber, isElite: false, isBoss: false);
                _run.CurrentBattleConfig = BuildBattleFromEncounter(0, applyPartyHp: true, resume: true);
                return;
            }

            var layerNumber = (_run.Map?.NodesCompleted ?? 0) + 1;
            var layer = _run.Map?.GetLayer(layerNumber);

            if (TryRebuildBossBattleForResume(layer, layerNumber))
                return;

            if (layer == null || !layer.ChosenOptionIndex.HasValue)
                return;

            var optionIndex = layer.ChosenOptionIndex.Value;
            if (optionIndex < 0 || optionIndex >= layer.Options.Count)
                return;

            var option = layer.Options[optionIndex];
            if (option.NodeType == ExpeditionNodeType.Boss)
            {
                RecordLastBattleContext(layer.LayerNumber, isElite: false, isBoss: true);
                _run.CurrentBattleConfig = BuildBossBattle(applyPartyHp: true, resume: true);
                return;
            }

            RecordLastBattleContext(layer.LayerNumber, option.IsElite, isBoss: false);
            _run.CurrentBattleConfig = BuildBattleFromEncounter(
                option.EncounterIndex,
                applyPartyHp: true,
                option.MonsterEncounterId,
                option.IsElite,
                layer.LayerNumber,
                resume: true);
        }

        bool TryRebuildBossBattleForResume(ExpeditionMapLayer layer, int layerNumber)
        {
            if (layer != null && IsBossLayer(layer))
            {
                RecordLastBattleContext(layer.LayerNumber, isElite: false, isBoss: true);
                _run.CurrentBattleConfig = BuildBossBattle(applyPartyHp: true, resume: true);
                return _run.CurrentBattleConfig != null;
            }

            if (ExpeditionRegionRules.IsBossTestStartLayer(_config.MapStartLayer)
                && layerNumber == _config.MapStartLayer)
            {
                RecordLastBattleContext(layerNumber, isElite: false, isBoss: true);
                _run.CurrentBattleConfig = BuildBossBattle(applyPartyHp: true, resume: true);
                return _run.CurrentBattleConfig != null;
            }

            return false;
        }

        static bool IsBossLayer(ExpeditionMapLayer layer)
        {
            if (layer == null)
                return false;

            if (layer.IsBoss)
                return true;

            foreach (var option in layer.Options)
            {
                if (option?.NodeType == ExpeditionNodeType.Boss)
                    return true;
            }

            return false;
        }

        public void StartRun(CampRosterState campRoster = null, CampMetaState campMeta = null)
        {
            ResetAchievementProgress();
            _run.Phase = ExpeditionPhase.RouteSelect;
            _run.BattlesWon = 0;
            _run.Gold = 0;
            _run.LastGoldReward = 0;
            _run.LastXpReward = 0;
            _run.TotalGoldGained = 0;
            _run.TotalXpGained = 0;
            _run.SharedXpPool = 0;
            _run.LastEventMessage = "";
            _run.Party.Clear();
            _run.Relics.Clear();
            _run.RelicGrowthTiers.Clear();
            _run.UsedEventIds.Clear();
            _run.EventFlags.Clear();
            _run.ConsumableSlots.Clear();
            ConsumableInventory.EnsureInitialized(_run.ConsumableSlots);
            _run.PendingConsumableOfferId = "";
            _run.PendingCardOffer = null;
            _run.PendingCardPackOffer = null;
            _run.CardAltar = null;
            _run.RunStartCampDecks.Clear();
            _run.ExtractedCampCollectionIndices.Clear();
            _run.Modifiers.TeamAttackBonus = 0;
            _run.Modifiers.TeamDefenseBonus = 0;
            _run.Modifiers.TeamBlockGainBonusPercent = 0f;
            _run.Modifiers.EnergyCapBonus = 0;
            _run.Modifiers.HandLimitBonus = 0;
            _run.Modifiers.DrawPerTurnBonus = 0;
            _run.Modifiers.AltarHpPlus5Purchases = 0;
            _run.Modifiers.AltarHpPlus10Purchases = 0;
            _run.Modifiers.NextCombatEnemyAttackBonus = false;
            _run.Modifiers.ForeseenLayerCount = 0;
            _run.Modifiers.SkipNextRouteSelect = false;
            _run.Modifiers.LootedInjuredAdventurer = false;
            _run.Modifiers.DivinePunishmentActive = false;
            _run.Modifiers.EnemyOutgoingDamagePercentBonus = 0;
            _run.Modifiers.SoulRiftBattleStartRandomHpLoss = 0;
            _run.PendingRoutes.Clear();
            _run.PendingRewardPickup = null;
            _run.PendingEvent = null;
            _run.PendingEventAftermath = null;
            _run.EventResolutionFixedRoll100 = null;
            _run.PendingShrine = null;
            _run.EventInteraction = null;
            _run.PendingEventBattleKey = "";
            _run.PendingEventBattleBonusXp = 0;
            _run.PendingEventBattleVictoryReward = null;
            _run.PendingDeferredReward = null;
            _run.Shop.Clear();
            _run.RunWideBonusCards.Clear();
            _run.PendingTravelerGiftRelicId = "";
            _run.PendingTravelerGiftCurseOwnerId = "";
            _run.CurrentBattleConfig = null;
            _run.IsTrainingGround = false;
            _run.IsTutorialRun = false;
            _run.ShopCardRemovals = 0;
            _run.MapStartLayer = System.Math.Max(1, _config.MapStartLayer);
            _run.Difficulty = DifficultyRules.ResolveSelected(campMeta);
            _run.NewlyUnlockedDifficulty = 0;

            _run.Map = ExpeditionMapGenerator.Generate(_config, _run, _rng);
            if (DifficultyRules.Has(_run.Difficulty, DifficultyRules.ReturningBoss))
                ExpeditionMapGenerator.ForceBossGate(_run.Map, DifficultyRules.ReturningBossLayer);
            if (_config.MapStartLayer > 1 && _run.Map != null)
                _run.Map.NodesCompleted = _config.MapStartLayer - 1;

            if (campRoster != null && ExpeditionPartyRules.HasUsableCampRoster(campRoster))
                CampRunPartyApplier.Apply(campRoster, _run, campMeta);
            else
                InitPartyFromTemplate(campMeta);

            ExpeditionPartyRules.EnforceMaxSize(_run.Party);
            CampDeckOwnershipRules.SanitizeParty(_config, _run.Party);
            foreach (var member in _run.Party)
                CampStarterDeckRules.ApplyAsBattleBase(_config, member);
            CampDeckOwnershipRules.SyncRunStartCampDecks(_run);

            ExpeditionDeckInstanceRules.EnsurePartyBaseDeckInstances(_config, _run.Party);

            _run.TalentRun.Reset();
            TalentDatabase.ApplyRunStartEffects(_run, _config);
            ExpeditionPartyStatsRules.SyncPartyEffectiveMaxHp(_run.Party, _run.Relics, _run.RelicGrowthTiers);
            if (DifficultyRules.Has(_run.Difficulty, DifficultyRules.StartingCurse))
                AddChaosTouchCurse();
            LoadRoutesForNextLayer();
            TryBeginBossTestJump();
        }

        /// <summary>新手教程：固定 5 节点短途远征。</summary>
        public void StartTutorialRun(CampRosterState campRoster = null, CampMetaState campMeta = null)
        {
            StartRun(campRoster, campMeta);
            _run.IsTutorialRun = true;
            _run.Difficulty = 0;
            _run.RunWideBonusCards.Clear();
            foreach (var member in _run.Party)
                member.UsesCampDeckAsBattleBase = false;
            _run.AchievementsDisabled = true;
            _run.IsTrainingGround = false;
            _run.TargetBattleCount = 2;
            _run.Gold = Tutorial.ExpeditionTutorialRewards.StartingGold;
            _run.Map = Tutorial.ExpeditionTutorialMapBuilder.Build();
            _run.LastEventMessage = "新手教程 — 完成六个固定节点。";
            LoadRoutesForNextLayer();
        }

        void TryBeginBossTestJump()
        {
            if (!ExpeditionRegionRules.IsBossTestStartLayer(_config.MapStartLayer))
                return;

            ExpeditionMapGenerator.ForceBossLayer(_run.Map, _config.MapStartLayer);
            var layer = _run.Map?.GetLayer(_config.MapStartLayer);
            if (layer != null && layer.Options.Count > 0)
                layer.ChosenOptionIndex = 0;
            RecordLastBattleContext(_config.MapStartLayer, isElite: false, isBoss: true);
            _run.Phase = ExpeditionPhase.InBattle;
            _run.CurrentBattleConfig = BuildBossBattle(applyPartyHp: true);
        }

        /// <summary>Boss 测试场景：Lv.7 队伍 + 3 遗物 + 每人 3 张奖励牌，直进幽灵女王战。</summary>
        public void StartGhostQueenBossTest(BattleConfig ghostQueenTemplate)
        {
            const int partyLevel = 7;
            const int relicCount = 3;
            const int bonusCardsPerMember = 3;

            ResetRunState(skipMap: true);
            InitPartyAtLevel(partyLevel, CampMetaState.CreateDefaultDemo());
            ExpeditionDeckInstanceRules.EnsurePartyBaseDeckInstances(_config, _run.Party);
            RollStartingRelics(relicCount);
            RollStartingBonusCards(bonusCardsPerMember);

            _run.Phase = ExpeditionPhase.InBattle;
            _run.CurrentBossDisplayName = Floor10BossEncounterBuilder.GhostQueenDisplayName;

            if (ghostQueenTemplate == null)
            {
                var standard = _config.CombatEncounters.Count > 0 ? _config.CombatEncounters[0] : null;
                ghostQueenTemplate = GhostQueenBossEncounterBuilder.BuildTemplate(standard);
            }

            var seed = _rng.NextInt(1, int.MaxValue);
            _run.CurrentBattleConfig = ExpeditionBattleConfigBuilder.BuildEncounter(
                ghostQueenTemplate,
                _run.Party,
                _run.Relics,
                seed,
                applyPartyHp: true,
                _run.MiracleLeafUsesRemaining,
                floor: 10,
                _run.Modifiers,
                _config.PlayerCardCatalog,
                _config,
                _run.TalentRun,
                isBossBattle: true,
                _run.RelicGrowthTiers,
                _run.RunWideBonusCards);

            _run.CurrentBattleConfig.EnergyCap += _run.Modifiers.EnergyCapBonus;
            _run.CurrentBattleConfig.TurnStartEnergyRegen = System.Math.Max(
                _run.CurrentBattleConfig.TurnStartEnergyRegen, 4);
        }

        /// <summary>营地训练场：军营携带牌为战斗基组，对战不出牌的假人。</summary>
        public void StartTrainingGround(CampRosterState roster, CampMetaState meta, BattleConfig playerBaseline)
        {
            ResetRunState(skipMap: true);
            _run.IsTrainingGround = true;
            _run.AchievementsDisabled = true;
            _run.Phase = ExpeditionPhase.InBattle;
            _run.CurrentBossDisplayName = TrainingGroundEncounterBuilder.DummyDisplayName;
            _run.TargetBattleCount = 1;

            CampRunPartyApplier.Apply(roster, _run, meta);
            foreach (var member in _run.Party)
            {
                member.UsesCampDeckAsBattleBase = true;
                CampStarterDeckRules.ApplyAsBattleBase(_config, member);
            }

            ExpeditionDeckInstanceRules.EnsurePartyBaseDeckInstances(_config, _run.Party);
            CampDeckOwnershipRules.SyncRunStartCampDecks(_run);

            var template = TrainingGroundEncounterBuilder.BuildTemplate(
                playerBaseline
                ?? (_config.CombatEncounters.Count > 0 ? _config.CombatEncounters[0] : null));

            var seed = _rng.NextInt(1, int.MaxValue);
            _run.CurrentBattleConfig = ExpeditionBattleConfigBuilder.BuildEncounter(
                template,
                _run.Party,
                _run.Relics,
                seed,
                applyPartyHp: true,
                _run.MiracleLeafUsesRemaining,
                floor: 1,
                _run.Modifiers,
                _config.PlayerCardCatalog,
                _config,
                _run.TalentRun,
                isBossBattle: false,
                _run.RelicGrowthTiers,
                _run.RunWideBonusCards);

            _run.CurrentBattleConfig.EnemyCardsDrawnPerTurn = 0;
            _run.CurrentBattleConfig.EnemyTurnEnergyBudget = 0;
            _run.CurrentBattleConfig.SkipFloorScaling = true;
            _run.CurrentBattleConfig.ManualEnemyIntentsOnly = true;
            _run.CurrentBattleConfig.VictoryOnCharacterDeathId =
                TrainingGroundEncounterBuilder.DummyCharacterId;
            _run.CurrentBattleConfig.EnergyCap += _run.Modifiers.EnergyCapBonus;
            _run.CurrentBattleConfig.TurnStartEnergyRegen = System.Math.Max(
                _run.CurrentBattleConfig.TurnStartEnergyRegen, 4);
        }

        void ResetRunState(bool skipMap)
        {
            ResetAchievementProgress();
            _run.Difficulty = 0;
            _run.BattlesWon = 0;
            _run.Gold = 0;
            _run.LastGoldReward = 0;
            _run.LastXpReward = 0;
            _run.TotalGoldGained = 0;
            _run.TotalXpGained = 0;
            _run.SharedXpPool = 0;
            _run.LastEventMessage = "";
            _run.Party.Clear();
            _run.Relics.Clear();
            _run.RelicGrowthTiers.Clear();
            _run.UsedEventIds.Clear();
            _run.EventFlags.Clear();
            _run.ConsumableSlots.Clear();
            ConsumableInventory.EnsureInitialized(_run.ConsumableSlots);
            _run.PendingConsumableOfferId = "";
            _run.PendingCardOffer = null;
            _run.PendingCardPackOffer = null;
            _run.CardAltar = null;
            _run.RunStartCampDecks.Clear();
            _run.ExtractedCampCollectionIndices.Clear();
            _run.Modifiers.TeamAttackBonus = 0;
            _run.Modifiers.TeamDefenseBonus = 0;
            _run.Modifiers.TeamBlockGainBonusPercent = 0f;
            _run.Modifiers.EnergyCapBonus = 0;
            _run.Modifiers.HandLimitBonus = 0;
            _run.Modifiers.DrawPerTurnBonus = 0;
            _run.Modifiers.AltarHpPlus5Purchases = 0;
            _run.Modifiers.AltarHpPlus10Purchases = 0;
            _run.Modifiers.NextCombatEnemyAttackBonus = false;
            _run.Modifiers.ForeseenLayerCount = 0;
            _run.Modifiers.SkipNextRouteSelect = false;
            _run.Modifiers.LootedInjuredAdventurer = false;
            _run.Modifiers.DivinePunishmentActive = false;
            _run.Modifiers.EnemyOutgoingDamagePercentBonus = 0;
            _run.Modifiers.SoulRiftBattleStartRandomHpLoss = 0;
            _run.PendingRoutes.Clear();
            _run.PendingRewardPickup = null;
            _run.PendingEvent = null;
            _run.PendingEventAftermath = null;
            _run.EventResolutionFixedRoll100 = null;
            _run.PendingShrine = null;
            _run.EventInteraction = null;
            _run.PendingEventBattleKey = "";
            _run.PendingEventBattleBonusXp = 0;
            _run.PendingEventBattleVictoryReward = null;
            _run.PendingDeferredReward = null;
            _run.Shop.Clear();
            _run.RunWideBonusCards.Clear();
            _run.PendingTravelerGiftRelicId = "";
            _run.PendingTravelerGiftCurseOwnerId = "";
            _run.CurrentBattleConfig = null;
            _run.TalentRun.Reset();
            _run.RunAcquisitionLog.Clear();
            _run.IsTrainingGround = false;
            _run.IsTutorialRun = false;
            _run.Map = skipMap ? null : ExpeditionMapGenerator.Generate(_config, _run, _rng);
        }

        void ResetAchievementProgress()
        {
            _run.WasAbandoned = false;
            _run.AchievementsDisabled = ExpeditionRegionRules.IsBossTestStartLayer(_config.MapStartLayer);
            _run.AchievementRelicEvolved = false;
            _run.AchievementBattleStartConsumableCount = 0;
            _run.EngravedDeckInstanceIds.Clear();
            _run.AltarExtractedDeckInstanceIds.Clear();
            _run.PendingCardEngravings.Clear();
        }

        void InitPartyAtLevel(int level, CampMetaState campMeta = null)
        {
            if (_config.CombatEncounters.Count == 0)
                return;

            campMeta ??= CampMetaState.CreateDefaultDemo();
            foreach (var cc in _config.CombatEncounters[0].Combatants)
            {
                if (cc.Team != TeamSide.Player)
                    continue;

                if (_run.Party.Count >= CampRosterState.PartySize)
                    break;

                var clamped = CharacterProgression.ClampLevel(level);
                var stats = CharacterProgression.GetStatsForCharacter(cc.CharacterDefinitionId, clamped);
                var member = new PartyMemberSnapshot
                {
                    CharacterDefinitionId = cc.CharacterDefinitionId,
                    DisplayName = cc.DisplayName,
                    Level = clamped,
                    Xp = 0,
                    Hp = stats.MaxHp,
                    MaxHp = stats.MaxHp
                };
                CampRunPartyApplier.ApplyTalentsFromMeta(member, campMeta);
                _run.Party.Add(member);
            }
        }

        void RollStartingRelics(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var relicId = PickRandomRelicId();
                if (string.IsNullOrEmpty(relicId))
                    break;

                if (!_run.Relics.Contains(relicId))
                {
                    _run.Relics.Add(relicId);
                    if (RelicDatabase.TryGet(relicId, out var relic))
                        RecordRunAcquisition($"测试遗物：{relic.DisplayName}");
                }
            }
        }

        string PickRandomRelicId()
        {
            var pool = new List<string>();
            foreach (var relic in RelicDatabase.All)
            {
                if (_run.Relics.Contains(relic.Id))
                    continue;

                if (!RelicDatabase.CanAppearInRewardPool(relic, _run.Party))
                    continue;

                pool.Add(relic.Id);
            }

            return pool.Count == 0 ? "" : pool[_rng.NextIndex(pool.Count)];
        }

        void RollStartingBonusCards(int countPerMember)
        {
            var catalog = ExpeditionCardPool.CollectPlayerCardTemplates(_config);
            foreach (var member in _run.Party)
            {
                var pool = new List<CardTemplate>();
                foreach (var template in catalog)
                {
                    if (template == null || string.IsNullOrEmpty(template.DefinitionId))
                        continue;

                    if (template.OwnerCharacterId != member.CharacterDefinitionId)
                        continue;

                    pool.Add(ExpeditionBattleConfigBuilder.CloneTemplate(template));
                }

                var pickedIds = new HashSet<string>();
                for (var n = 0; n < countPerMember && pool.Count > 0; n++)
                {
                    CardTemplate chosen = null;
                    for (var attempt = 0; attempt < pool.Count * 2; attempt++)
                    {
                        var candidate = pool[_rng.NextIndex(pool.Count)];
                        if (!pickedIds.Add(candidate.DefinitionId))
                            continue;

                        chosen = candidate;
                        break;
                    }

                    if (chosen == null)
                        break;

                    ExpeditionBattleConfigBuilder.HydrateTemplateFromCatalog(chosen, _config.PlayerCardCatalog);
                    if (!ExpeditionRunDeckRules.CanAddWithoutReplace(_config, member))
                        break;

                    ExpeditionDeckInstanceRules.PrepareNewDeckCard(member, chosen);
                    member.BonusCards.Add(chosen);
                    RecordRunAcquisition($"测试卡牌：{chosen.DisplayName}（{member.DisplayName}）");
                }
            }
        }

        /// <summary>
        /// 将本场战斗中的远征计数（虚化进入次数、消耗牌次数、应对成功等）写回 Run。
        /// 战后与局中存档前都应调用，避免断线重连丢失本场增量。
        /// </summary>
        public void SyncV09BattleCountersFromBattleState(BattleState state)
        {
            if (state?.Config?.RunModifiers == null)
                return;

            _run.V09EtherealEntryCount = state.Config.RunModifiers.EtherealEntryCount;
            _run.V09ExpeditionRespondSuccessCount = state.Config.RunModifiers.ExpeditionRespondSuccessCount;
            _run.V09SandSpearExhaustCardsPlayed = state.Config.RunModifiers.SandSpearExhaustCardsPlayed;
        }

        void SyncMiracleLeafUsesFromBattle(BattleState state)
        {
            if (state == null)
                return;

            if (_run.Relics != null && _run.Relics.Contains(RelicIds.LeafOfMiracle))
                _run.MiracleLeafUsesRemaining = System.Math.Max(0, state.MiracleLeafRevivesRemaining);
            else if (_run.MiracleLeafUsesRemaining >= 0)
                _run.MiracleLeafUsesRemaining = state.MiracleLeafRevivesRemaining;
        }

        public void OnBattleFinished(BattleState state)
        {
            if (state == null)
                return;

            AchievementRules.OnBattleFinished(_run, MetaProfile, state, _config);
            SyncMiracleLeafUsesFromBattle(state);

            // CaptureParty 必须在 Clear 之前调用：previousParty 若与 _run.Party 为同一列表，
            // 先 Clear 会导致 existingParty 为空，BonusCards / 收藏进度等远征卡组数据全部丢失。
            var capturedParty = ExpeditionBattleConfigBuilder.CaptureParty(state, _run.Party);
            _run.Party.Clear();
            _run.Party.AddRange(capturedParty);
            ExpeditionPartyRules.EnforceMaxSize(_run.Party);
            CampCollectionProgress.SyncRunFromParty(_run);
            foreach (var member in _run.Party)
                CampCollectionProgress.SyncMemberFromRun(_run, member);
            TalentDatabase.SyncRunStateFromBattle(state, _run.TalentRun);
            SyncV09BattleCountersFromBattleState(state);
            ExpeditionPartyStatsRules.SyncPartyEffectiveMaxHp(_run.Party, _run.Relics, _run.RelicGrowthTiers);

            if (state.Outcome == BattleOutcome.PlayerVictory)
            {
                DifficultyRules.ApplyWounds(_run);
                ExpeditionPartyStatsRules.SyncPartyEffectiveMaxHp(_run.Party, _run.Relics, _run.RelicGrowthTiers);
                ApplyPostBattleRelicHeals(_run);
                ExpeditionRecoveryRules.ApplyVictoryRecovery(_run, _run.LastBattleWasBoss);
            }

            SyncMiracleLeafUsesFromBattle(state);

            if (state.Outcome == BattleOutcome.PlayerDefeat)
            {
                ClearCurrentBattleIdentity();
                _run.Modifiers.EnemyOutgoingDamagePercentBonus = 0;
                FailRun("战斗失败，队伍无法继续。");
                return;
            }

            if (state.Outcome != BattleOutcome.PlayerVictory)
                return;

            if (!ExpeditionRegionRules.IsBossTestStartLayer(_config.MapStartLayer)
                && !_run.IsTrainingGround && !_run.IsTutorialRun
                && MetaProfile is ICharacterUnlockProfile unlockProfile)
            {
                CharacterUnlockRules.RecordFloorReached(
                    unlockProfile.Meta, _run.LastBattleFloor, _run.IsTrainingGround, _run.IsTutorialRun);
                DifficultyRules.RecordClear(_run, unlockProfile.Meta);
            }

            ClearCurrentBattleIdentity();
            _run.Modifiers.EnemyOutgoingDamagePercentBonus = 0;

            _run.BattlesWon++;
            // 终局胜利也要先发奖：只推进层数，RunComplete 延后到奖励领完
            CompleteCurrentNode(allowRunComplete: false);

            var engraveDone = new List<string>();
            CardEngravingRules.OnBattleVictory(_run, MetaProfile, engraveDone);
            if (engraveDone.Count > 0)
                _run.LastEventMessage = string.Join("\n", engraveDone);

            _run.LastXpReward = RollCombatXp();
            ExpeditionBattleConfigBuilder.GrantXpToPool(_run, _run.LastXpReward);

            if (!string.IsNullOrEmpty(_run.PendingEventBattleKey))
            {
                var eventBattleKey = _run.PendingEventBattleKey;
                var eventReward = _run.PendingEventBattleVictoryReward;
                var bonusXp = _run.PendingEventBattleBonusXp;
                _run.PendingEventBattleKey = "";
                _run.PendingEventBattleBonusXp = 0;
                _run.PendingEventBattleVictoryReward = null;

                if (bonusXp > 0)
                {
                    eventReward ??= new ExpeditionRewardPickup
                    {
                        HeaderText = "事件战利品",
                        Kind = RewardPickupKind.EventOrShrine
                    };
                    eventReward.GrantXp += bonusXp;
                }

                if (eventReward != null && eventReward.HasAnyReward)
                {
                    _run.PendingRewardPickup = eventReward;
                    _run.LastGoldReward = eventReward.Gold;
                    _run.Phase = ExpeditionPhase.RewardPickup;
                    return;
                }

                // 冒险者的复仇：无专属战利品，改为同层普通战斗胜利奖励
                if (eventBattleKey != AdventurerRevengeEncounterBuilder.BattleKey)
                {
                    EnterPostRewardPhase();
                    return;
                }
            }

            _run.PendingRewardPickup = ExpeditionRewardRoller.RollVictoryRewards(
                _config,
                _run,
                _rng,
                _run.LastBattleFloor,
                _run.LastBattleWasElite,
                _run.LastBattleWasBoss);
            if (_run.LastBattleWasElite && DifficultyRules.Has(_run.Difficulty, DifficultyRules.EliteVariants))
                _run.PendingRewardPickup.Gold =
                    _run.PendingRewardPickup.Gold * DifficultyRules.EliteGoldPercent / 100;
            _run.PendingRewardPickup.Gold += state.VariantGoldEarned;

            if (_run.IsTutorialRun)
            {
                _run.PendingRewardPickup = _run.LastBattleWasElite
                    ? Tutorial.ExpeditionTutorialRewards.BuildEliteVictory()
                    : Tutorial.ExpeditionTutorialRewards.BuildFirstBattleVictory();
            }

            _run.LastGoldReward = _run.PendingRewardPickup.Gold;
            _run.Phase = ExpeditionPhase.RewardPickup;
        }

        /// <summary>ESC 放弃远征：进入结算面板（不立刻清档回营）。</summary>
        public void AbandonRun(string message = "已放弃远征。")
        {
            if (_run.Phase is ExpeditionPhase.RunComplete or ExpeditionPhase.RunFailed)
                return;

            _run.WasAbandoned = true;
            _run.Phase = ExpeditionPhase.RunFailed;
            _run.LastEventMessage = message ?? "已放弃远征。";
            _run.PendingRoutes.Clear();
            _run.PendingRewardPickup = null;
            _run.PendingEvent = null;
            _run.PendingCardOffer = null;
            _run.PendingCardPackOffer = null;
            _run.PendingConsumableOfferId = "";
            _run.ChestRewardRevealed = false;
        }

        /// <summary>刚击败区域首领、还没踏入下一区域时可以撤离；通关后不需要。</summary>
        public bool CanExtract =>
            _run.Phase == ExpeditionPhase.RouteSelect
            && !_run.IsTutorialRun
            && !_run.IsTrainingGround
            && _run.Map != null
            && _run.Map.NodesCompleted < _run.Map.ChapterLayerCount
            && ExpeditionRegionRules.IsMandatoryBossLayer(_run.Map.NodesCompleted);

        public bool TryExtract()
        {
            if (!CanExtract)
                return false;

            _run.Phase = ExpeditionPhase.RunComplete;
            _run.LastEventMessage = "";
            _run.PendingRoutes.Clear();
            return true;
        }

        public bool TryClaimRewardGold()
        {
            var rewards = _run.PendingRewardPickup;
            if (_run.Phase != ExpeditionPhase.RewardPickup || rewards == null || !rewards.HasGold ||
                rewards.GoldClaimed || rewards.GoldSkipped)
                return false;

            rewards.GoldClaimed = true;
            _run.Gold += rewards.Gold;
            if (rewards.Gold > 0)
                _run.TotalGoldGained += rewards.Gold;
            if (rewards.EnableDivinePunishment)
                _run.Modifiers.DivinePunishmentActive = true;
            TryAdvanceFromRewardPickup();
            return true;
        }

        public bool TrySkipRewardGold()
        {
            var rewards = _run.PendingRewardPickup;
            if (_run.Phase != ExpeditionPhase.RewardPickup || rewards == null || !rewards.HasGold ||
                rewards.GoldClaimed || rewards.GoldSkipped)
                return false;

            rewards.GoldSkipped = true;
            // 亵渎圣堂：即使跳过金币，下场首战仍会触发神罚
            if (rewards.EnableDivinePunishment)
                _run.Modifiers.DivinePunishmentActive = true;

            TryAdvanceFromRewardPickup();
            return true;
        }

        public bool TryClaimRewardRelic()
        {
            var rewards = _run.PendingRewardPickup;
            if (_run.Phase != ExpeditionPhase.RewardPickup || rewards == null || !rewards.HasRelic ||
                rewards.RelicClaimed || rewards.RelicSkipped)
                return false;

            if (rewards.HasRelicEvolution)
            {
                if (!RelicGrowthRules.TryEvolveRelic(
                        _run,
                        rewards.RelicEvolveFromId,
                        rewards.RelicEvolveToId))
                {
                    rewards.RelicSkipped = true;
                    TryAdvanceFromRewardPickup();
                    return false;
                }

                if (RelicDatabase.TryGet(rewards.RelicEvolveToId, out var evolved))
                    RecordRunAcquisition($"遗物进化：{evolved.DisplayName}");

                rewards.RelicClaimed = true;
                TryAdvanceFromRewardPickup();
                return true;
            }

            if (!TryAddRelic(rewards.RelicId))
            {
                rewards.RelicSkipped = true;
                TryAdvanceFromRewardPickup();
                return false;
            }

            rewards.RelicClaimed = true;
            TryAdvanceFromRewardPickup();
            return true;
        }

        public bool TrySkipRewardRelic()
        {
            var rewards = _run.PendingRewardPickup;
            if (_run.Phase != ExpeditionPhase.RewardPickup || rewards == null || !rewards.HasRelic ||
                rewards.RelicClaimed || rewards.RelicSkipped)
                return false;

            rewards.RelicSkipped = true;
            TryAdvanceFromRewardPickup();
            return true;
        }

        public bool TryClaimRewardCard()
        {
            var rewards = _run.PendingRewardPickup;
            if (_run.Phase != ExpeditionPhase.RewardPickup || rewards == null || !rewards.HasCard ||
                rewards.CardClaimed || rewards.CardSkipped)
                return false;

            if (_run.PendingCardOffer != null)
                return false;

            var template = BuildCardTemplateForGrant(
                rewards.CardOwnerCharacterId,
                rewards.CardDefinitionId,
                rewards.CardDisplayName);
            if (template == null)
            {
                rewards.CardSkipped = true;
                TryAdvanceFromRewardPickup();
                return false;
            }

            if (!TryFindPartyMember(rewards.CardOwnerCharacterId, out var member) && _run.Party.Count > 0)
                member = _run.Party[0];

            if (member == null)
            {
                rewards.CardSkipped = true;
                TryAdvanceFromRewardPickup();
                return false;
            }

            var result = ExpeditionRunDeckRules.TryOfferCard(
                _config,
                _run,
                member,
                template,
                ExpeditionCardOfferContext.RewardPickup,
                RecordRunAcquisition);

            if (result == CardGrantResult.Failed)
            {
                rewards.CardSkipped = true;
                TryAdvanceFromRewardPickup();
                return false;
            }

            if (result == CardGrantResult.Added)
            {
                rewards.CardClaimed = true;
                TryAdvanceFromRewardPickup();
            }
            else if (result == CardGrantResult.PendingReplace)
            {
                // PendingCardOffer 已由 TryOfferCard 写入，等待替换 UI。
            }

            return true;
        }

        public bool TrySkipRewardCard()
        {
            var rewards = _run.PendingRewardPickup;
            if (_run.Phase != ExpeditionPhase.RewardPickup || rewards == null || !rewards.HasCard ||
                rewards.CardClaimed || rewards.CardSkipped)
                return false;

            if (_run.PendingCardOffer?.Context == ExpeditionCardOfferContext.RewardPickup)
                _run.PendingCardOffer = null;

            rewards.CardSkipped = true;
            TryAdvanceFromRewardPickup();
            return true;
        }

        public bool TrySkipRewardCardPack(int packIndex)
        {
            var rewards = _run.PendingRewardPickup;
            if (_run.Phase != ExpeditionPhase.RewardPickup || rewards == null || !rewards.HasCardPacks)
                return false;

            if (packIndex < 0 || packIndex >= rewards.CardPacks.Count)
                return false;

            var entry = rewards.CardPacks[packIndex];
            if (entry.IsResolved)
                return false;

            if (_run.PendingCardPackOffer?.RewardPackIndex == packIndex)
                _run.PendingCardPackOffer = null;

            entry.Skipped = true;
            TryAdvanceFromRewardPickup();
            return true;
        }

        public bool TryOpenRewardCardPack(int packIndex)
        {
            var rewards = _run.PendingRewardPickup;
            if (_run.Phase != ExpeditionPhase.RewardPickup || rewards == null || !rewards.HasCardPacks)
                return false;

            if (packIndex < 0 || packIndex >= rewards.CardPacks.Count)
                return false;

            var entry = rewards.CardPacks[packIndex];
            if (entry.IsResolved || !CardPackIds.IsValid(entry.PackId))
                return false;

            if (_run.PendingCardPackOffer != null || _run.PendingCardOffer != null)
                return false;

            var choices = CardPackRoller.RollChoices(entry.PackId, _config, _run, _rng);
            if (choices.Count == 0)
            {
                entry.Skipped = true;
                TryAdvanceFromRewardPickup();
                return false;
            }

            _run.PendingCardPackOffer = new ExpeditionPendingCardPackOffer
            {
                PackId = entry.PackId,
                Context = ExpeditionCardOfferContext.RewardPickup,
                RewardPackIndex = packIndex
            };
            _run.PendingCardPackOffer.Choices.AddRange(choices);
            return true;
        }

        public bool TryPickCardFromPack(int choiceIndex)
        {
            var packOffer = _run.PendingCardPackOffer;
            if (packOffer == null || choiceIndex < 0 || choiceIndex >= packOffer.Choices.Count)
                return false;

            if (_run.PendingCardOffer != null)
                return false;

            var choice = packOffer.Choices[choiceIndex];
            if (choice?.Template == null)
                return false;

            if (!TryFindPartyMember(choice.OwnerCharacterId, out var member) && _run.Party.Count > 0)
                member = _run.Party[0];

            if (member == null)
                return false;

            var offerContext = packOffer.Context == ExpeditionCardOfferContext.Shop
                ? ExpeditionCardOfferContext.Shop
                : ExpeditionCardOfferContext.CardPack;

            var result = ExpeditionRunDeckRules.TryOfferCard(
                _config,
                _run,
                member,
                choice.Template,
                offerContext,
                RecordRunAcquisition);

            if (result == CardGrantResult.Failed)
            {
                TrySkipCardPack();
                return false;
            }

            if (result == CardGrantResult.PendingReplace)
            {
                _run.PendingCardOffer = new ExpeditionPendingCardOffer
                {
                    OwnerCharacterId = member.CharacterDefinitionId,
                    Template = ExpeditionBattleConfigBuilder.CloneTemplate(choice.Template),
                    Context = ExpeditionCardOfferContext.CardPack,
                    SourceRewardPackIndex = packOffer.RewardPackIndex,
                    SourceShopSlotIndex = packOffer.ShopSlotIndex,
                    SourcePackId = packOffer.PackId
                };
                ExpeditionBattleConfigBuilder.HydrateTemplateFromCatalog(
                    _run.PendingCardOffer.Template,
                    _config.PlayerCardCatalog);
                return true;
            }

            CompleteCardPackOffer(claimed: true);
            return true;
        }

        public bool TrySkipCardPack()
        {
            if (_run.PendingCardPackOffer == null)
                return false;

            CompleteCardPackOffer(claimed: false);
            return true;
        }

        void CompleteCardPackOffer(bool claimed)
        {
            var packOffer = _run.PendingCardPackOffer;
            if (packOffer == null)
                return;

            if (packOffer.RewardPackIndex >= 0
                && _run.PendingRewardPickup != null
                && packOffer.RewardPackIndex < _run.PendingRewardPickup.CardPacks.Count)
            {
                var entry = _run.PendingRewardPickup.CardPacks[packOffer.RewardPackIndex];
                if (claimed)
                    entry.Claimed = true;
                else
                    entry.Skipped = true;
            }

            _run.PendingCardPackOffer = null;
            _run.LastEventMessage = claimed
                ? $"已从{CardPackIds.GetDisplayName(packOffer.PackId)}加入卡牌。"
                : $"已放弃{CardPackIds.GetDisplayName(packOffer.PackId)}。";

            if (packOffer.Context == ExpeditionCardOfferContext.RewardPickup)
                TryAdvanceFromRewardPickup();
        }

        public bool TryClaimRewardConsumable()
        {
            var rewards = _run.PendingRewardPickup;
            if (_run.Phase != ExpeditionPhase.RewardPickup || rewards == null || !rewards.HasConsumable ||
                rewards.ConsumableClaimed || rewards.ConsumableSkipped)
                return false;

            var count = System.Math.Max(1, rewards.ConsumableCount);
            if (count == 1)
            {
                if (ConsumableInventory.TryAdd(_run.ConsumableSlots, rewards.ConsumableId, out var inventoryFull))
                {
                    rewards.ConsumableClaimed = true;
                    TryAdvanceFromRewardPickup();
                    return true;
                }

                if (inventoryFull)
                {
                    _run.PendingConsumableOfferId = rewards.ConsumableId;
                    return true;
                }
            }
            else if (ConsumableInventory.TryAddMany(
                         _run.ConsumableSlots,
                         rewards.ConsumableId,
                         count,
                         out var pendingOfferId))
            {
                rewards.ConsumableClaimed = true;
                TryAdvanceFromRewardPickup();
                return true;
            }
            else if (!string.IsNullOrEmpty(pendingOfferId))
            {
                _run.PendingConsumableOfferId = pendingOfferId;
                return true;
            }

            rewards.ConsumableSkipped = true;
            TryAdvanceFromRewardPickup();
            return false;
        }

        public bool TrySkipRewardConsumable()
        {
            var rewards = _run.PendingRewardPickup;
            if (_run.Phase != ExpeditionPhase.RewardPickup || rewards == null || !rewards.HasConsumable ||
                rewards.ConsumableClaimed || rewards.ConsumableSkipped)
                return false;

            rewards.ConsumableSkipped = true;
            TryAdvanceFromRewardPickup();
            return true;
        }

        public bool TryClaimRewardStat()
        {
            var rewards = _run.PendingRewardPickup;
            if (_run.Phase != ExpeditionPhase.RewardPickup || rewards == null || !rewards.HasStatBonus ||
                rewards.StatClaimed || rewards.StatSkipped)
                return false;

            ApplyStatReward(rewards);
            rewards.StatClaimed = true;
            TryAdvanceFromRewardPickup();
            return true;
        }

        public bool TrySkipRewardStat()
        {
            var rewards = _run.PendingRewardPickup;
            if (_run.Phase != ExpeditionPhase.RewardPickup || rewards == null || !rewards.HasStatBonus ||
                rewards.StatClaimed || rewards.StatSkipped)
                return false;

            rewards.StatSkipped = true;
            TryAdvanceFromRewardPickup();
            return true;
        }

        void ApplyStatReward(ExpeditionRewardPickup rewards)
        {
            if (rewards == null)
                return;

            if (rewards.TeamAttackBonus != 0)
                _run.Modifiers.TeamAttackBonus += rewards.TeamAttackBonus;
            if (rewards.TeamDefenseBonus != 0)
                _run.Modifiers.TeamDefenseBonus += rewards.TeamDefenseBonus;
            if (rewards.TeamBlockGainBonusPercent != 0f)
                _run.Modifiers.TeamBlockGainBonusPercent += rewards.TeamBlockGainBonusPercent;
            if (rewards.EnergyCapBonus != 0)
                _run.Modifiers.EnergyCapBonus += rewards.EnergyCapBonus;
            if (rewards.EnableSoulRiftBattleStartRandomHpLoss)
                _run.Modifiers.SoulRiftBattleStartRandomHpLoss = 3;
            if (rewards.EnableDivinePunishment)
                _run.Modifiers.DivinePunishmentActive = true;

            if (rewards.PersonalAttackBonus != 0)
            {
                var characterId = rewards.StatCharacterId;
                if (string.IsNullOrEmpty(characterId) && _run.Party.Count > 0)
                    characterId = _run.Party[0].CharacterDefinitionId;

                if (TryFindPartyMember(characterId, out var member))
                    member.PersonalAttackBonus += rewards.PersonalAttackBonus;
            }

            if (rewards.GrantXp > 0)
                ExpeditionBattleConfigBuilder.GrantXpToPool(_run, rewards.GrantXp);

            ExpeditionPartyStatsRules.SyncPartyEffectiveMaxHp(_run.Party, _run.Relics, _run.RelicGrowthTiers);
        }

        public bool TryClaimVictoryGold() => TryClaimRewardGold();

        public bool TrySkipVictoryOptionalRewards() => TrySkipAllRemainingRewards();

        public bool TrySkipAllRemainingRewards()
        {
            var rewards = _run.PendingRewardPickup;
            if (_run.Phase != ExpeditionPhase.RewardPickup || rewards == null)
                return false;

            if (rewards.HasGold && !rewards.GoldClaimed && !rewards.GoldSkipped)
                TrySkipRewardGold();
            // 遗物进化不可跳过：跳过奖励时仍自动完成替换，避免叙事已写「进化完成」却保留原遗物。
            if (rewards.HasRelic && !rewards.RelicClaimed && !rewards.RelicSkipped)
            {
                if (rewards.HasRelicEvolution)
                    TryClaimRewardRelic();
                else
                    TrySkipRewardRelic();
            }
            if (rewards.HasCard && !rewards.CardClaimed && !rewards.CardSkipped)
                TrySkipRewardCard();
            if (rewards.HasCardPacks)
            {
                for (var i = 0; i < rewards.CardPacks.Count; i++)
                {
                    if (!rewards.CardPacks[i].IsResolved)
                        TrySkipRewardCardPack(i);
                }
            }
            if (rewards.HasConsumable && !rewards.ConsumableClaimed && !rewards.ConsumableSkipped)
                TrySkipRewardConsumable();
            // 属性/强固等强制增益：放弃剩余时仍自动领取，不可丢弃
            if (rewards.HasStatBonus && !rewards.StatClaimed && !rewards.StatSkipped)
                TryClaimRewardStat();

            return _run.Phase == ExpeditionPhase.RouteSelect || _run.Phase == ExpeditionPhase.RunComplete;
        }

        public bool TryClaimVictoryRelic() => TryClaimRewardRelic();

        public bool TryClaimVictoryCard() => TryClaimRewardCard();

        public bool TryClaimChestGold() => TryClaimRewardGold();

        public bool TryClaimChestRelic() => TryClaimRewardRelic();

        public bool TrySelectRoute(int routeIndex)
        {
            if (_run.Phase != ExpeditionPhase.RouteSelect)
                return false;

            if (routeIndex < 0 || routeIndex >= _run.PendingRoutes.Count)
                return false;

            var route = _run.PendingRoutes[routeIndex];
            _run.PendingRoutes.Clear();
            RecordRouteChoice(route);

            switch (route.NodeType)
            {
                case ExpeditionNodeType.Treasure:
                    _run.PendingRewardPickup = _run.IsTutorialRun
                        ? Tutorial.ExpeditionTutorialRewards.BuildChestReward()
                        : ExpeditionRewardRoller.RollChestReward(_config, _run, _rng);
                    _run.Phase = ExpeditionPhase.RewardPickup;
                    _run.ChestRewardRevealed = false;
                    return true;
                case ExpeditionNodeType.Event:
                    _run.PendingEvent = new ExpeditionPendingEvent
                    {
                        EventId = ExpeditionEventRoller.ResolveEventForVisit(_run, route.EventId, _rng),
                        SourceLayer = route.LayerNumber
                    };
                    _run.Phase = ExpeditionPhase.EventChoice;
                    return true;
                case ExpeditionNodeType.Shrine:
                    _run.CardAltar = new ExpeditionCardAltarState { SourceLayer = route.LayerNumber };
                    _run.PendingShrine = null;
                    _run.Phase = ExpeditionPhase.ShrineChoice;
                    _run.LastEventMessage = "祭坛 — 选择服务";
                    return true;
                case ExpeditionNodeType.Shop:
                    _run.Phase = ExpeditionPhase.ShopVisit;
                    ExpeditionShopRoller.OpenShop(_run.Shop, _config, _run, _rng);
                    return true;
                case ExpeditionNodeType.Boss:
                    RecordLastBattleContext(route.LayerNumber, false, true);
                    _run.Phase = ExpeditionPhase.InBattle;
                    _run.CurrentBattleSeed = 0;
                    _run.CurrentBattleConfig = BuildBossBattle(applyPartyHp: true);
                    return true;
                default:
                    RecordLastBattleContext(route.LayerNumber, route.IsElite, false);
                    _run.Phase = ExpeditionPhase.InBattle;
                    _run.CurrentBattleSeed = 0;
                    _run.CurrentBattleConfig = BuildBattleFromEncounter(
                        route.EncounterIndex,
                        applyPartyHp: true,
                        route.MonsterEncounterId,
                        route.IsElite,
                        route.LayerNumber);
                    return true;
            }
        }

        public bool TryResolveEventChoice(int choiceIndex)
        {
            if (_run.Phase != ExpeditionPhase.EventChoice || _run.PendingEvent == null)
                return false;

            if (!ExpeditionEventCatalog.TryGet(_run.PendingEvent.EventId, out var definition))
                return false;

            if (choiceIndex < 0 || choiceIndex >= definition.Choices.Count)
                return false;

            var choice = definition.Choices[choiceIndex];
            if (choice.RequiredGold > 0 && _run.Gold < choice.RequiredGold)
                return false;

            var eventId = _run.PendingEvent.EventId;
            var aftermathText = choice.AfterChoiceText;
            int? fixedRoll = null;

            if (ExpeditionEventAftermathText.NeedsStochasticRoll(eventId, choiceIndex))
            {
                fixedRoll = _rng.NextIndex(100);
                aftermathText = ExpeditionEventAftermathText.Resolve(eventId, choiceIndex, fixedRoll.Value);
            }

            if (!string.IsNullOrEmpty(aftermathText))
            {
                _run.PendingEventAftermath = new ExpeditionPendingEventAftermath
                {
                    EventId = eventId,
                    ChoiceIndex = choiceIndex,
                    SourceLayer = _run.PendingEvent.SourceLayer,
                    AfterChoiceText = aftermathText,
                    FixedRoll100 = fixedRoll
                };
                _run.PendingEvent = null;
                _run.Phase = ExpeditionPhase.EventAftermath;
                return true;
            }

            return ApplyResolvedEventChoice(eventId, choiceIndex, _run.PendingEvent.SourceLayer);
        }

        public bool TryConfirmEventAftermath()
        {
            if (_run.Phase != ExpeditionPhase.EventAftermath || _run.PendingEventAftermath == null)
                return false;

            var pending = _run.PendingEventAftermath;
            _run.PendingEventAftermath = null;
            _run.EventResolutionFixedRoll100 = null;
            return ApplyResolvedEventChoice(
                pending.EventId,
                pending.ChoiceIndex,
                pending.SourceLayer,
                pending.FixedRoll100);
        }

        bool ApplyResolvedEventChoice(
            string eventId,
            int choiceIndex,
            int sourceLayer,
            int? fixedRoll100 = null)
        {
            _run.EventResolutionFixedRoll100 = fixedRoll100;
            try
            {
                return ApplyResolvedEventChoiceCore(eventId, choiceIndex);
            }
            finally
            {
                _run.EventResolutionFixedRoll100 = null;
            }
        }

        bool ApplyResolvedEventChoiceCore(string eventId, int choiceIndex)
        {
            var outcome = ExpeditionEventResolver.ResolveChoice(
                _run, _config, eventId, choiceIndex, _rng);
            _run.LastEventMessage = outcome.Message;
            _run.PendingEvent = null;

            if (outcome.InteractionSteps.Count > 0)
            {
                // 纯「继续确认」文案步：已有事件结果页时多余，直接结算延迟结果
                if (AreOnlyShowMessageSteps(outcome.InteractionSteps))
                {
                    foreach (var step in outcome.InteractionSteps)
                    {
                        if (!string.IsNullOrEmpty(step.Message))
                            _run.LastEventMessage = step.Message;
                    }

                    outcome.DeferredRunAction?.Invoke(_run);
                    if (TryFailRunIfPartyWiped())
                        return true;

                    if (outcome.DeferredOutcome != null)
                    {
                        var deferred = outcome.DeferredOutcome;
                        deferred.DeferredRunAction?.Invoke(_run);
                        ApplyPendingTravelerGift();
                        if (TryFailRunIfPartyWiped())
                            return true;
                        ApplyEventOutcome(deferred);
                        return true;
                    }

                    ApplyPendingTravelerGift();
                    if (TryFailRunIfPartyWiped())
                        return true;

                    ApplyEventOutcome(new ExpeditionEventOutcome { Message = _run.LastEventMessage });
                    return true;
                }

                var interaction = new ExpeditionEventInteractionState
                {
                    EventId = eventId,
                    ChoiceIndex = choiceIndex,
                    DeferredOutcome = outcome.DeferredOutcome,
                    DeferredRunAction = outcome.DeferredRunAction
                };
                interaction.Steps.AddRange(outcome.InteractionSteps);
                _run.EventInteraction = interaction;
                _run.Phase = ExpeditionPhase.EventInteraction;
                return true;
            }

            if (TryFailRunIfPartyWiped())
                return true;

            return ApplyEventOutcome(outcome);
        }

        public bool TryResolveShrineChoice(int choiceIndex)
        {
            return TryLeaveAltar();
        }

        public void SetCardAltarMemberDraft(string memberId, int collectionIndex, string replaceDeckCardKey)
        {
            if (_run.CardAltar == null || string.IsNullOrEmpty(memberId))
                return;

            var draft = _run.CardAltar.GetOrCreateDraft(memberId);
            if (draft.Confirmed)
                return;

            draft.CollectionCardIndex = collectionIndex;

            if (TryFindPartyMember(memberId, out var member)
                && ExpeditionRunDeckRules.NeedsReplace(_config, member))
            {
                draft.ReplaceDeckCardKey = replaceDeckCardKey ?? "";
            }
            else
            {
                draft.ReplaceDeckCardKey = "";
            }
        }

        public bool TryLeaveAltar()
        {
            if (_run.Phase != ExpeditionPhase.ShrineChoice || _run.CardAltar == null)
                return false;

            return FinishAltarVisit("你离开了祭坛。");
        }

        public bool TryUpgradeAltarMemberHp(string memberId)
        {
            if (_run.Phase != ExpeditionPhase.ShrineChoice || _run.CardAltar == null)
                return false;

            var member = FindPartyMember(memberId);
            if (member == null)
                return false;

            if (!CanUseAltarService(AltarService.Upgrade)
                || !ExpeditionAltarUpgradeRules.TryUpgradeMemberHp(_run, member))
                return false;

            MarkAltarService(AltarService.Upgrade);
            _run.LastEventMessage = $"{member.DisplayName} 最大 HP +{ExpeditionAltarUpgradeRules.HpPlus5Amount}";
            return true;
        }

        public bool TryUpgradeAltarEnergyCap()
        {
            if (_run.Phase != ExpeditionPhase.ShrineChoice || _run.CardAltar == null)
                return false;

            if (!CanUseAltarService(AltarService.Upgrade)
                || !ExpeditionAltarUpgradeRules.TryUpgradeEnergyCap(_run))
                return false;

            MarkAltarService(AltarService.Upgrade);
            _run.LastEventMessage = "能量上限 +1";
            return true;
        }

        public bool TryUpgradeAltarHandLimit()
        {
            if (_run.Phase != ExpeditionPhase.ShrineChoice || _run.CardAltar == null)
                return false;

            if (!CanUseAltarService(AltarService.Upgrade)
                || !ExpeditionAltarUpgradeRules.TryUpgradeHandLimit(_run))
                return false;

            MarkAltarService(AltarService.Upgrade);
            _run.LastEventMessage = "抽牌数量 +1";
            return true;
        }

        public bool TryUpgradeAltarCard(string memberId, string deckInstanceId, string displayName)
        {
            if (_run.Phase != ExpeditionPhase.ShrineChoice || _run.CardAltar == null)
                return false;

            var member = FindPartyMember(memberId);
            if (member == null)
                return false;

            if (!CanUseAltarService(AltarService.Upgrade)
                || !ExpeditionAltarUpgradeRules.TryUpgradeMemberCard(_run, member, deckInstanceId, displayName))
                return false;

            MarkAltarService(AltarService.Upgrade);
            _run.LastEventMessage = $"{displayName} 已强化";
            return true;
        }

        public bool CanUseAltarService(AltarService service) => DifficultyRules.CanUseAltarService(_run, service);

        void MarkAltarService(AltarService service) => DifficultyRules.MarkAltarService(_run, service);

        /// <summary>祭坛营火：每座祭坛免费休整一次。</summary>
        public bool CanUseAltarCampfire() =>
            _run.Phase == ExpeditionPhase.ShrineChoice
            && _run.CardAltar is { CampfireUsed: false }
            && CanUseAltarService(AltarService.Campfire)
            && ExpeditionAltarUpgradeRules.PartyHasRestHealableMember(_run);

        public bool TryUseAltarCampfire()
        {
            if (!CanUseAltarCampfire())
                return false;

            _run.CardAltar.CampfireUsed = true;
            MarkAltarService(AltarService.Campfire);
            foreach (var member in _run.Party)
                ExpeditionRecoveryRules.Heal(member, ExpeditionRecoveryRules.CampfireHealPercent);
            _run.LastEventMessage = $"队伍围着营火休整，全队回复 {ExpeditionRecoveryRules.CampfireHealPercent}% 生命";
            return true;
        }

        public bool TryAltarRestHealWithGold()
        {
            if (_run.Phase != ExpeditionPhase.ShrineChoice || _run.CardAltar == null)
                return false;

            if (!CanUseAltarService(AltarService.Rest)
                || !ExpeditionAltarUpgradeRules.TryRestHealWithGold(_run))
                return false;

            MarkAltarService(AltarService.Rest);
            _run.LastEventMessage = $"花费 {ExpeditionAltarUpgradeRules.RestHealGoldCost} 金币，全队回复 {ExpeditionAltarUpgradeRules.RestHealPercent}% 生命";
            return true;
        }

        public bool TryAltarRestHealWithXp()
        {
            if (_run.Phase != ExpeditionPhase.ShrineChoice || _run.CardAltar == null)
                return false;

            if (!CanUseAltarService(AltarService.Rest)
                || !ExpeditionAltarUpgradeRules.TryRestHealWithXp(_run))
                return false;

            MarkAltarService(AltarService.Rest);
            _run.LastEventMessage = $"花费 {ExpeditionAltarUpgradeRules.RestHealXpCost} 经验，全队回复 {ExpeditionAltarUpgradeRules.RestHealPercent}% 生命";
            return true;
        }

        public int GetAltarBaseEnergyCap()
        {
            if (_config.CombatEncounters.Count > 0 && _config.CombatEncounters[0] != null)
                return _config.CombatEncounters[0].EnergyCap;

            return 8;
        }

        public int GetAltarBaseDrawCount()
        {
            if (_config.CombatEncounters.Count > 0 && _config.CombatEncounters[0] != null)
            {
                var drawn = _config.CombatEncounters[0].CardsDrawnPerTurn;
                if (drawn > 0)
                    return drawn;
            }

            return 5;
        }

        /// <summary>兼容旧调用名；实际返回抽牌基数。</summary>
        public int GetAltarBaseHandLimit() => GetAltarBaseDrawCount();

        bool FinishAltarVisit(string message)
        {
            _run.CardAltar = null;
            _run.LastEventMessage = message;
            CompleteCurrentNode();

            if (_run.Phase == ExpeditionPhase.RunComplete)
                return true;

            EnterPostRewardPhase();
            return true;
        }

        PartyMemberSnapshot FindPartyMember(string memberId)
        {
            if (string.IsNullOrEmpty(memberId))
                return null;

            foreach (var member in _run.Party)
            {
                if (member != null && member.CharacterDefinitionId == memberId)
                    return member;
            }

            return null;
        }

        public bool TryEngraveCardWithAccountGold(string memberId, string deckCardKey)
        {
            if (_run.Phase != ExpeditionPhase.ShrineChoice || MetaProfile == null)
            {
                _run.LastEventMessage = "当前无法刻印。";
                return false;
            }

            if (!CardEngravingRules.CanOfferEngraving(_run, out var offerReason))
            {
                _run.LastEventMessage = offerReason;
                return false;
            }

            if (!TryFindDeckCard(memberId, deckCardKey, out var entry))
            {
                _run.LastEventMessage = "未找到要刻印的卡牌。";
                return false;
            }

            if (!CardEngravingRules.CanSelectAsEngraveTarget(_run, entry))
            {
                _run.LastEventMessage = "该卡无法刻印（已刻印、收藏提取或刻印进行中）。";
                return false;
            }

            var rarity = CardEngravingRules.ResolveRarity(entry.Template);
            var cost = CardEngravingRules.GetAccountGoldCost(rarity);
            if (MetaProfile.AccountGold < cost)
            {
                _run.LastEventMessage =
                    $"局外金币不足（需要 {cost}，当前 {MetaProfile.AccountGold}）。";
                return false;
            }

            MetaProfile.AccountGold -= cost;
            if (!CardEngravingRules.TryCompleteEngraveToCollection(
                    _run,
                    MetaProfile,
                    entry.Template.DefinitionId,
                    entry.Template.DeckInstanceId,
                    out var message))
            {
                MetaProfile.AccountGold += cost;
                _run.LastEventMessage = message;
                return false;
            }

            CardEngravingRules.MarkAltarEngraveSlotUsed(_run);
            _run.LastEventMessage = $"{entry.Template.DisplayName}：花费 {cost} 局外金。" + message;
            return true;
        }

        public bool TryStartEngraveCardByBattles(string memberId, string deckCardKey)
        {
            if (_run.Phase != ExpeditionPhase.ShrineChoice)
            {
                _run.LastEventMessage = "当前无法刻印。";
                return false;
            }

            if (!TryFindDeckCard(memberId, deckCardKey, out var entry))
            {
                _run.LastEventMessage = "未找到要刻印的卡牌。";
                return false;
            }

            var rarity = CardEngravingRules.ResolveRarity(entry.Template);
            if (!CardEngravingRules.TryStartBattleProgressEngrave(_run, entry, rarity, out var message))
            {
                _run.LastEventMessage = message;
                return false;
            }

            _run.LastEventMessage = message;
            return true;
        }

        public bool TryEngraveCardBySacrifice(
            string memberId,
            string targetDeckCardKey,
            string sacrificeKeyA,
            string sacrificeKeyB)
        {
            if (_run.Phase != ExpeditionPhase.ShrineChoice || MetaProfile == null)
            {
                _run.LastEventMessage = "当前无法刻印。";
                return false;
            }

            if (!CardEngravingRules.CanOfferEngraving(_run, out var offerReason))
            {
                _run.LastEventMessage = offerReason;
                return false;
            }

            if (!TryFindDeckCard(memberId, targetDeckCardKey, out var target)
                || !TryFindDeckCard(null, sacrificeKeyA, out var sacA)
                || !TryFindDeckCard(null, sacrificeKeyB, out var sacB))
            {
                _run.LastEventMessage = "献祭刻印需要目标牌与 2 张同稀有度卡牌。";
                return false;
            }

            if (sacA.Key == target.Key || sacB.Key == target.Key || sacA.Key == sacB.Key)
            {
                _run.LastEventMessage = "献祭卡不能与目标相同，且两张献祭卡须不同。";
                return false;
            }

            if (!CardEngravingRules.CanSelectAsEngraveTarget(_run, target))
            {
                _run.LastEventMessage = "该卡无法刻印（已刻印、收藏提取或刻印进行中）。";
                return false;
            }

            var targetRarity = CardEngravingRules.ResolveRarity(target.Template);
            var rarityA = CardEngravingRules.ResolveRarity(sacA.Template);
            var rarityB = CardEngravingRules.ResolveRarity(sacB.Template);
            if (rarityA != targetRarity || rarityB != targetRarity)
            {
                _run.LastEventMessage =
                    $"献祭卡必须与目标同为{CardEngravingRules.DescribeRarity(targetRarity)}稀有度。";
                return false;
            }

            if (!ExpeditionRunDeckMutations.TryRemoveExactEntry(_run, sacA))
            {
                _run.LastEventMessage = "献祭失败：无法移除第一张献祭卡。";
                return false;
            }

            // 第一张移除后 BonusIndex 可能失效，按 InstanceId 重找
            if (!TryFindDeckCardByInstance(sacB.Template?.DeckInstanceId, out sacB)
                || !ExpeditionRunDeckMutations.TryRemoveExactEntry(_run, sacB))
            {
                _run.LastEventMessage = "献祭失败：无法移除第二张献祭卡。";
                return false;
            }

            if (!CardEngravingRules.TryCompleteEngraveToCollection(
                    _run,
                    MetaProfile,
                    target.Template.DefinitionId,
                    target.Template.DeckInstanceId,
                    out var message))
            {
                _run.LastEventMessage = message;
                return false;
            }

            CardEngravingRules.MarkAltarEngraveSlotUsed(_run);
            _run.LastEventMessage =
                $"{target.Template.DisplayName}：献祭 2 张{CardEngravingRules.DescribeRarity(targetRarity)}卡。" + message;
            return true;
        }

        bool TryFindDeckCard(
            string memberId,
            string deckCardKey,
            out ExpeditionRunDeckMutations.DeckCardEntry entry)
        {
            entry = null;
            if (string.IsNullOrEmpty(deckCardKey))
                return false;

            foreach (var candidate in ExpeditionRunDeckMutations.ListSelectableCards(_config, _run))
            {
                if (candidate == null || candidate.Key != deckCardKey)
                    continue;
                if (!string.IsNullOrEmpty(memberId) && candidate.MemberId != memberId)
                    continue;
                entry = candidate;
                return true;
            }

            return false;
        }

        bool TryFindDeckCardByInstance(
            string deckInstanceId,
            out ExpeditionRunDeckMutations.DeckCardEntry entry)
        {
            entry = null;
            if (string.IsNullOrEmpty(deckInstanceId))
                return false;

            foreach (var candidate in ExpeditionRunDeckMutations.ListSelectableCards(_config, _run))
            {
                if (candidate?.Template == null || candidate.Template.DeckInstanceId != deckInstanceId)
                    continue;
                entry = candidate;
                return true;
            }

            return false;
        }

        public bool TryConfirmCardAltar(string memberId = null)
        {
            if (_run.Phase != ExpeditionPhase.ShrineChoice || _run.CardAltar == null)
                return false;

            if (!CanUseAltarService(AltarService.Summon))
            {
                _run.LastEventMessage = "这座祭坛的力量已经耗尽。";
                return false;
            }

            PartyMemberSnapshot member;
            if (!string.IsNullOrEmpty(memberId))
            {
                member = FindPartyMember(memberId);
            }
            else
            {
                member = null;
                foreach (var candidate in _run.Party)
                {
                    if (candidate == null || string.IsNullOrEmpty(candidate.CharacterDefinitionId))
                        continue;

                    if (!_run.CardAltar.Drafts.TryGetValue(candidate.CharacterDefinitionId, out var d)
                        || !d.HasSelection
                        || d.Confirmed)
                        continue;

                    member = candidate;
                    break;
                }
            }

            if (member == null)
            {
                _run.LastEventMessage = "请先为当前角色选择要取出的卡牌。";
                return false;
            }

            if (!_run.CardAltar.Drafts.TryGetValue(member.CharacterDefinitionId, out var draft)
                || !draft.HasSelection)
            {
                _run.LastEventMessage = $"{member.DisplayName} 尚未选择要取出的卡牌。";
                return false;
            }

            if (draft.Confirmed)
            {
                _run.LastEventMessage = $"{member.DisplayName} 本趟祭坛已取出过卡牌。";
                return false;
            }

            if (CampCollectionProgress.IsExtracted(_run, member.CharacterDefinitionId, draft.CollectionCardIndex))
            {
                draft.CollectionCardIndex = -1;
                draft.ReplaceDeckCardKey = "";
                _run.LastEventMessage = $"{member.DisplayName} 的该收藏牌已被取出。";
                return false;
            }

            if (!TryValidateCardAltarExtraction(member, draft, out var error))
            {
                _run.LastEventMessage = error;
                return false;
            }

            var template = ExpeditionRunDeckCatalog.TryResolveCampCollectionCard(
                _config, _run, member, draft.CollectionCardIndex);
            ApplyCardAltarExtraction(member, draft);
            draft.Confirmed = true;
            MarkAltarService(AltarService.Summon);
            draft.CollectionCardIndex = -1;
            draft.ReplaceDeckCardKey = "";
            _run.LastEventMessage = template != null
                ? $"已为 {member.DisplayName} 取出：{template.DisplayName}"
                : $"已为 {member.DisplayName} 取出卡牌。";
            return true;
        }

        bool TryValidateCardAltarExtraction(
            PartyMemberSnapshot member,
            ExpeditionCardAltarMemberDraft draft,
            out string error)
        {
            error = "";
            if (CampCollectionProgress.IsExtracted(_run, member.CharacterDefinitionId, draft.CollectionCardIndex))
            {
                error = $"{member.DisplayName} 的该收藏牌已被取出。";
                return false;
            }

            var template = ExpeditionRunDeckCatalog.TryResolveCampCollectionCard(
                _config,
                _run,
                member,
                draft.CollectionCardIndex);
            if (template == null)
            {
                error = "无法解析收藏卡牌。";
                return false;
            }

            if (ExpeditionRunDeckRules.NeedsReplace(_config, member))
            {
                if (string.IsNullOrEmpty(draft.ReplaceDeckCardKey))
                {
                    error = $"{member.DisplayName} 卡组已满，请先选择要替换的卡牌。";
                    return false;
                }

                if (!ExpeditionRunDeckRules.TryFindMemberDeckEntryByKey(
                        _config,
                        member,
                        draft.ReplaceDeckCardKey,
                        out _))
                {
                    error = $"{member.DisplayName} 替换目标无效，请重新选择。";
                    return false;
                }
            }
            else if (!string.IsNullOrEmpty(draft.ReplaceDeckCardKey))
            {
                draft.ReplaceDeckCardKey = "";
            }

            return true;
        }

        void ApplyCardAltarExtraction(PartyMemberSnapshot member, ExpeditionCardAltarMemberDraft draft)
        {
            var template = ExpeditionRunDeckCatalog.TryResolveCampCollectionCard(
                _config,
                _run,
                member,
                draft.CollectionCardIndex);
            if (template == null)
                return;

            template = ExpeditionBattleConfigBuilder.CloneTemplate(template);
            ExpeditionBattleConfigBuilder.HydrateTemplateFromCatalog(template, _config.PlayerCardCatalog);
            if (string.IsNullOrEmpty(template.OwnerCharacterId))
                template.OwnerCharacterId = member.CharacterDefinitionId;

            if (ExpeditionRunDeckRules.NeedsReplace(_config, member))
            {
                ExpeditionRunDeckRules.TryFindMemberDeckEntryByKey(
                    _config,
                    member,
                    draft.ReplaceDeckCardKey,
                    out var removeEntry);
                if (!ExpeditionRunDeckRules.TryReplaceAndAdd(_run, member, removeEntry, template))
                    return;
            }
            else
            {
                ExpeditionDeckInstanceRules.PrepareNewDeckCard(member, template);
                member.BonusCards.Add(template);
            }

            if (!string.IsNullOrEmpty(template.DeckInstanceId))
                _run.AltarExtractedDeckInstanceIds.Add(template.DeckInstanceId);

            CampCollectionProgress.MarkExtracted(_run, member.CharacterDefinitionId, draft.CollectionCardIndex);
            member.ExtractedCampCardIndices.Add(draft.CollectionCardIndex);
            RecordRunAcquisition($"祭坛召唤：{template.DisplayName}（{member.DisplayName}）");
        }

        bool TryApplyCardAltarExtraction(
            PartyMemberSnapshot member,
            ExpeditionCardAltarMemberDraft draft,
            out string error)
        {
            if (!TryValidateCardAltarExtraction(member, draft, out error))
                return false;

            ApplyCardAltarExtraction(member, draft);
            return true;
        }

        public bool TryReplaceDeckCardForPendingOffer(string deckCardKey)
        {
            var offer = _run.PendingCardOffer;
            if (offer?.Template == null)
                return false;

            if (!TryFindPartyMember(offer.OwnerCharacterId, out var member) && _run.Party.Count > 0)
                member = _run.Party[0];

            if (member == null)
                return false;

            if (ExpeditionRunDeckRules.CanAddWithoutReplace(_config, member))
            {
                var clone = ExpeditionBattleConfigBuilder.CloneTemplate(offer.Template);
                ExpeditionDeckInstanceRules.PrepareNewDeckCard(member, clone);
                member.BonusCards.Add(clone);
            }
            else
            {
                if (!ExpeditionRunDeckRules.TryFindMemberDeckEntryByKey(_config, member, deckCardKey, out var entry)
                    || !ExpeditionRunDeckRules.TryReplaceAndAdd(_run, member, entry, offer.Template))
                {
                    return false;
                }
            }

            var cardName = offer.Template.DisplayName;
            var context = offer.Context;
            var sourceRewardPackIndex = offer.SourceRewardPackIndex;
            var sourceShopSlotIndex = offer.SourceShopSlotIndex;
            var sourcePackId = offer.SourcePackId;
            _run.PendingCardOffer = null;
            RecordRunAcquisition($"获得卡牌：{cardName}（{member.DisplayName}）");

            if (context == ExpeditionCardOfferContext.CardPack)
            {
                if (sourceRewardPackIndex >= 0
                    && _run.PendingRewardPickup != null
                    && sourceRewardPackIndex < _run.PendingRewardPickup.CardPacks.Count)
                    _run.PendingRewardPickup.CardPacks[sourceRewardPackIndex].Claimed = true;

                _run.PendingCardPackOffer = null;
                TryAdvanceFromRewardPickup();
            }
            else if (context == ExpeditionCardOfferContext.RewardPickup && _run.PendingRewardPickup != null)
            {
                _run.PendingRewardPickup.CardClaimed = true;
                TryAdvanceFromRewardPickup();
            }
            else if (context == ExpeditionCardOfferContext.Shop)
            {
                _run.PendingCardPackOffer = null;
            }

            _run.LastEventMessage = $"已将 {cardName} 加入 {member.DisplayName} 的卡组。";
            return true;
        }

        public bool TryAbandonPendingCardOffer()
        {
            if (_run.PendingCardOffer == null)
                return false;

            var context = _run.PendingCardOffer.Context;
            var sourceRewardPackIndex = _run.PendingCardOffer.SourceRewardPackIndex;
            _run.PendingCardOffer = null;

            if (context == ExpeditionCardOfferContext.CardPack && sourceRewardPackIndex >= 0
                && _run.PendingRewardPickup != null
                && sourceRewardPackIndex < _run.PendingRewardPickup.CardPacks.Count)
            {
                _run.PendingRewardPickup.CardPacks[sourceRewardPackIndex].Skipped = true;
                _run.PendingCardPackOffer = null;
                TryAdvanceFromRewardPickup();
            }
            else if (context == ExpeditionCardOfferContext.RewardPickup && _run.PendingRewardPickup != null)
            {
                _run.PendingRewardPickup.CardSkipped = true;
                TryAdvanceFromRewardPickup();
            }

            _run.LastEventMessage = context switch
            {
                ExpeditionCardOfferContext.Shop => "已放弃购买的卡牌。",
                ExpeditionCardOfferContext.Event => "已放弃获得的卡牌。",
                ExpeditionCardOfferContext.CardPack => "已放弃卡包中的卡牌。",
                _ => "已放弃新卡牌。"
            };
            return true;
        }

        void OpenShopCardPack(int slotIndex, string packId)
        {
            if (!CardPackIds.IsValid(packId))
                return;

            var choices = CardPackRoller.RollChoices(packId, _config, _run, _rng);
            if (choices.Count == 0)
            {
                _run.LastEventMessage = "卡包是空的。";
                return;
            }

            _run.PendingCardPackOffer = new ExpeditionPendingCardPackOffer
            {
                PackId = packId,
                Context = ExpeditionCardOfferContext.Shop,
                ShopSlotIndex = slotIndex
            };
            _run.PendingCardPackOffer.Choices.AddRange(choices);
        }

        public bool TryBuyShopOffer(int slotIndex)
        {
            if (_run.Phase != ExpeditionPhase.ShopVisit)
                return false;

            if (slotIndex < 0 || slotIndex >= _run.Shop.Offers.Count)
                return false;

            var offer = _run.Shop.Offers[slotIndex];
            if (offer.Sold)
                return false;

            if (_run.Gold < offer.Price)
            {
                _run.LastEventMessage = "金币不足。";
                return false;
            }

            if (!TryFulfillShopOffer(slotIndex, offer, out var message))
            {
                _run.LastEventMessage = message;
                return false;
            }

            _run.Gold -= offer.Price;
            offer.Sold = true;
            _run.LastEventMessage = message;
            return true;
        }

        public bool TryRefreshShop()
        {
            if (_run.Phase != ExpeditionPhase.ShopVisit)
                return false;

            if (_run.PendingCardPackOffer != null || _run.PendingCardOffer != null)
            {
                _run.LastEventMessage = "请先处理当前卡包。";
                return false;
            }

            var cost = _run.Shop.NextRefreshCost;
            if (_run.Gold < cost)
            {
                _run.LastEventMessage = "金币不足以刷新商品。";
                return false;
            }

            _run.Gold -= cost;
            ExpeditionShopRoller.RefreshStock(_run.Shop, _config, _run, _rng);
            _run.LastEventMessage = $"已刷新商品（-{cost} 金币）。";
            return true;
        }

        bool TryFulfillShopOffer(int slotIndex, ShopOffer offer, out string message)
        {
            message = "";
            switch (offer.Kind)
            {
                case ShopOfferKind.CardPack:
                {
                    if (!CardPackIds.IsValid(offer.CardPackId))
                    {
                        message = "无法购买该卡包。";
                        return false;
                    }

                    if (_run.PendingCardPackOffer != null || _run.PendingCardOffer != null)
                    {
                        message = "请先处理当前卡包。";
                        return false;
                    }

                    OpenShopCardPack(slotIndex, offer.CardPackId);
                    message = $"购买{CardPackIds.GetDisplayName(offer.CardPackId)}（-{offer.Price} 金币）";
                    return true;
                }

                case ShopOfferKind.Consumable:
                    if (!ConsumableInventory.TryAdd(_run.ConsumableSlots, offer.ConsumableId, out var inventoryFull))
                    {
                        message = "无法获得该消耗品。";
                        return false;
                    }

                    if (inventoryFull)
                        _run.PendingConsumableOfferId = offer.ConsumableId;

                    var suffix = inventoryFull ? "（栏位已满，请选择替换或放弃）" : "";
                    message = $"购买 {offer.ConsumableDisplayName}（-{offer.Price} 金币）{suffix}";
                    return true;

                case ShopOfferKind.Relic:
                    if (!TryAddRelic(offer.RelicId))
                    {
                        message = "无法获得该遗物。";
                        return false;
                    }

                    message = $"购买遗物：{offer.RelicDisplayName}（-{offer.Price} 金币）";
                    return true;

                default:
                    message = "无效商品。";
                    return false;
            }
        }

        public int CurrentCardRemovalPrice => ExpeditionShopPricing.CardRemovalPrice(_run.ShopCardRemovals);

        /// <summary>能否删掉该队员的一张牌；不能时给出原因。</summary>
        public bool CanRemoveShopCard(string memberId, out string reason)
        {
            reason = "";
            if (_run.Phase != ExpeditionPhase.ShopVisit)
                reason = "只能在商店删牌。";
            else if (_run.Shop.CardRemovalUsed)
                reason = "这家店今天不再收牌了。";
            else if (_run.Gold < CurrentCardRemovalPrice)
                reason = "金币不足。";
            else if (!string.IsNullOrEmpty(memberId))
            {
                var member = FindPartyMember(memberId);
                if (member == null
                    || ExpeditionRunDeckCatalog.CollectMemberDeckEntries(_config, member).Count
                    <= ExpeditionShopPricing.MinimumDeckSizePerMember)
                    reason = $"每名角色至少保留 {ExpeditionShopPricing.MinimumDeckSizePerMember} 张牌。";
            }

            return string.IsNullOrEmpty(reason);
        }

        /// <summary>商店删牌：每家店一次，价格随本次远征已删张数上涨。</summary>
        public bool TryRemoveCardAtShop(string memberId, string deckCardKey)
        {
            if (!CanRemoveShopCard(memberId, out var reason))
            {
                _run.LastEventMessage = reason;
                return false;
            }

            foreach (var entry in ExpeditionRunDeckMutations.ListSelectableCards(_config, _run))
            {
                if (entry.MemberId != memberId || entry.Key != deckCardKey)
                    continue;

                var price = CurrentCardRemovalPrice;
                if (!ExpeditionRunDeckMutations.TryRemoveExactEntry(_run, entry))
                    return false;

                _run.Gold -= price;
                _run.Shop.CardRemovalUsed = true;
                _run.ShopCardRemovals++;
                _run.LastEventMessage = $"移除了{entry.Template.DisplayName}（-{price} 金币）。";
                return true;
            }

            return false;
        }

        public bool TryLeaveShop()
        {
            if (_run.Phase != ExpeditionPhase.ShopVisit)
                return false;

            _run.LastEventMessage = "你离开了商店。";
            _run.Shop.Clear();
            CompleteCurrentNode();
            if (_run.Phase != ExpeditionPhase.RunComplete)
                EnterPostRewardPhase();
            return true;
        }

        public bool TryReplaceConsumableSlot(int slotIndex)
        {
            if (string.IsNullOrEmpty(_run.PendingConsumableOfferId))
                return false;

            if (slotIndex < 0 || slotIndex >= ConsumableInventory.MaxSlots)
                return false;

            ConsumableInventory.ReplaceAt(_run.ConsumableSlots, slotIndex, _run.PendingConsumableOfferId);
            ResolvePendingConsumableOffer(claimed: true);
            return true;
        }

        public bool TryAbandonConsumableOffer()
        {
            if (string.IsNullOrEmpty(_run.PendingConsumableOfferId))
                return false;

            ResolvePendingConsumableOffer(claimed: false);
            return true;
        }

        void ResolvePendingConsumableOffer(bool claimed)
        {
            var offerId = _run.PendingConsumableOfferId;
            _run.PendingConsumableOfferId = "";
            _run.PendingCardOffer = null;
            _run.PendingCardPackOffer = null;

            var rewards = _run.PendingRewardPickup;
            if (rewards == null || !rewards.HasConsumable || rewards.ConsumableId != offerId)
                return;

            if (claimed)
                rewards.ConsumableClaimed = true;
            else
                rewards.ConsumableSkipped = true;

            TryAdvanceFromRewardPickup();
        }

        public bool TryAddRelic(string relicId)
        {
            if (string.IsNullOrEmpty(relicId) || !RelicDatabase.TryGet(relicId, out _))
                return false;

            if (_run.Relics.Contains(relicId))
                return false;

            _run.Relics.Add(relicId);
            RelicGrowthRules.OnRelicAcquired(_run.RelicGrowthTiers, relicId, ResolveRelicAcquisitionFloor());

            if (RelicDatabase.TryGet(relicId, out var relic))
                RecordRunAcquisition($"获得遗物：{relic.DisplayName}");

            if (relicId == RelicIds.LeafOfMiracle && _run.MiracleLeafUsesRemaining < 0)
                _run.MiracleLeafUsesRemaining = 2;

            if (relicId == RelicIds.SnakeEgg)
                ApplySnakeEggCardUpgrades();

            ExpeditionPartyStatsRules.SyncPartyEffectiveMaxHp(_run.Party, _run.Relics, _run.RelicGrowthTiers);
            return true;
        }

        void ApplySnakeEggCardUpgrades()
        {
            if (_run?.Party == null || _config == null)
                return;

            foreach (var member in _run.Party)
            {
                if (member == null)
                    continue;
                if (member.CharacterDefinitionId is not ("char_snake_queen" or "char_viper_queen"))
                    continue;

                foreach (var entry in ExpeditionRunDeckCatalog.CollectMemberDeckEntries(_config, member))
                {
                    if (entry?.Template == null)
                        continue;

                    CardUpgradeRules.TryUpgradeLevel(
                        member,
                        entry.Template.DeckInstanceId,
                        entry.Template.DisplayName,
                        1);
                }
            }
        }

        int ResolveRelicAcquisitionFloor()
        {
            if (_run.PendingEventAftermath?.SourceLayer > 0)
                return _run.PendingEventAftermath.SourceLayer;

            if (_run.PendingEvent?.SourceLayer > 0)
                return _run.PendingEvent.SourceLayer;

            if (_run.Phase == ExpeditionPhase.RewardPickup && _run.Map != null)
            {
                // 宝箱在 CompleteCurrentNode 之前领奖，当前层 = NodesCompleted + 1。
                if (_run.PendingRewardPickup?.Kind == RewardPickupKind.Chest)
                    return System.Math.Max(1, _run.Map.NodesCompleted + 1);

                // 战斗/事件奖励：节点已结算，NodesCompleted 即当前层。
                return System.Math.Max(1, _run.Map.NodesCompleted);
            }

            return System.Math.Max(1, (_run.Map?.NodesCompleted ?? 0) + 1);
        }

        void RecordLastBattleContext(int floor, bool isElite, bool isBoss)
        {
            _run.LastBattleFloor = System.Math.Max(1, floor);
            _run.LastBattleWasElite = isElite;
            _run.LastBattleWasBoss = isBoss;
        }

        int RollCombatXp() =>
            CombatXpRules.Roll(_rng, _run.LastBattleFloor, _run.LastBattleWasElite, _run.LastBattleWasBoss);

        public int CurrentBattleNumber => _run.Map?.NodesCompleted + 1 ?? _run.BattlesWon + 1;

        void InitPartyFromTemplate(CampMetaState campMeta = null)
        {
            if (_config.CombatEncounters.Count == 0)
                return;

            campMeta ??= CampMetaState.CreateDefaultDemo();
            foreach (var cc in _config.CombatEncounters[0].Combatants)
            {
                if (cc.Team != TeamSide.Player)
                    continue;

                if (_run.Party.Count >= CampRosterState.PartySize)
                    break;

                var stats = CharacterProgression.GetStatsForCharacter(cc.CharacterDefinitionId, cc.Level);
                var member = new PartyMemberSnapshot
                {
                    CharacterDefinitionId = cc.CharacterDefinitionId,
                    DisplayName = cc.DisplayName,
                    Level = CharacterProgression.ClampLevel(cc.Level),
                    Xp = cc.Xp,
                    Hp = stats.MaxHp,
                    MaxHp = stats.MaxHp
                };
                CampRunPartyApplier.ApplyTalentsFromMeta(member, campMeta);
                _run.Party.Add(member);
            }

            ExpeditionPartyRules.EnforceMaxSize(_run.Party);
        }

        void RecordRouteChoice(ExpeditionRouteOption route)
        {
            var layer = _run.Map?.GetLayer(route.LayerNumber);
            if (layer != null)
                layer.ChosenOptionIndex = route.MapOptionIndex;
        }

        void CompleteCurrentNode(bool allowRunComplete = true)
        {
            if (_run.Map == null)
                return;

            _run.Map.NodesCompleted++;

            RelicGrowthRules.SyncFloorGrowth(_run.RelicGrowthTiers, _run.Relics, _run.Map.NodesCompleted);

            if (_run.Map.NodesCompleted >= _run.Map.ChapterLayerCount)
            {
                ExpeditionPartyStatsRules.SyncPartyEffectiveMaxHp(_run.Party, _run.Relics, _run.RelicGrowthTiers);
                if (allowRunComplete)
                {
                    _run.Phase = ExpeditionPhase.RunComplete;
                    _run.PendingRoutes.Clear();
                }

                return;
            }

            if (_run.Modifiers.SkipNextRouteSelect)
            {
                _run.Modifiers.SkipNextRouteSelect = false;
                _run.Map.NodesCompleted++;
                RelicGrowthRules.SyncFloorGrowth(_run.RelicGrowthTiers, _run.Relics, _run.Map.NodesCompleted);
                if (_run.Map.NodesCompleted >= _run.Map.ChapterLayerCount)
                {
                    ExpeditionPartyStatsRules.SyncPartyEffectiveMaxHp(_run.Party, _run.Relics, _run.RelicGrowthTiers);
                    if (allowRunComplete)
                    {
                        _run.Phase = ExpeditionPhase.RunComplete;
                        _run.PendingRoutes.Clear();
                    }

                    return;
                }
            }

            ExpeditionPartyStatsRules.SyncPartyEffectiveMaxHp(_run.Party, _run.Relics, _run.RelicGrowthTiers);
        }

        bool IsChapterCleared() =>
            _run.Map != null && _run.Map.NodesCompleted >= _run.Map.ChapterLayerCount;

        void EnterPostRewardPhase()
        {
            if (IsChapterCleared())
            {
                _run.Phase = ExpeditionPhase.RunComplete;
                _run.PendingRoutes.Clear();
                return;
            }

            LoadRoutesForNextLayer();
            _run.Phase = ExpeditionPhase.RouteSelect;
        }

        void LoadRoutesForNextLayer()
        {
            _run.PendingRoutes.Clear();
            if (_run.Map == null || _run.Phase == ExpeditionPhase.RunComplete)
                return;

            var nextLayerNumber = _run.Map.NodesCompleted + 1;
            var layer = _run.Map.GetLayer(nextLayerNumber);
            if (layer == null)
                return;

            if (ExpeditionRegionRules.IsMandatoryBossLayer(nextLayerNumber + 1))
                _run.LastEventMessage = "Boss 在前方。";

            for (var i = 0; i < layer.Options.Count; i++)
            {
                if (IsReachable(nextLayerNumber, i))
                    _run.PendingRoutes.Add(ToRouteOption(layer, layer.Options[i], i));
            }
        }

        /// <summary>分支地图：只能沿上一层已选节点的连线前进；没有连线数据时不限制。</summary>
        public bool IsReachable(int layerNumber, int optionIndex)
        {
            var previous = _run.Map?.GetLayer(layerNumber - 1);
            if (previous?.ChosenOptionIndex is not int chosen
                || chosen < 0
                || chosen >= previous.Options.Count)
                return true;

            var next = previous.Options[chosen].NextIndices;
            return next.Count == 0 || next.Contains(optionIndex);
        }

        static ExpeditionRouteOption ToRouteOption(ExpeditionMapLayer layer, ExpeditionMapOption option, int index) =>
            new()
            {
                Id = $"layer_{layer.LayerNumber}_{index}",
                DisplayName = option.DisplayName,
                Description = option.Description,
                NodeType = option.NodeType,
                EncounterIndex = option.EncounterIndex,
                MonsterEncounterId = option.MonsterEncounterId,
                EventId = option.EventId,
                ShrineId = option.ShrineId,
                TreasureTier = option.TreasureTier,
                IsElite = option.IsElite,
                LayerNumber = layer.LayerNumber,
                MapOptionIndex = index,
                PathSpriteIndex = option.PathSpriteIndex
            };

        bool TryEnterRewardPickupPhase(ExpeditionRewardPickup pickup)
        {
            if (pickup == null || !pickup.HasAnyReward)
                return false;

            _run.PendingRewardPickup = pickup;
            _run.Phase = ExpeditionPhase.RewardPickup;
            _run.ChestRewardRevealed = false;
            return true;
        }

        void TryAdvanceFromRewardPickup()
        {
            if (_run.Phase != ExpeditionPhase.RewardPickup)
                return;

            var rewards = _run.PendingRewardPickup;
            if (rewards != null && !rewards.IsFullyResolved)
                return;

            if (!string.IsNullOrEmpty(_run.PendingConsumableOfferId))
                return;

            if (_run.PendingCardOffer != null)
                return;

            if (_run.PendingCardPackOffer != null)
                return;

            var kind = rewards?.Kind ?? RewardPickupKind.EventOrShrine;
            _run.PendingRewardPickup = null;
            // 离开奖励阶段后必须清掉，否则下一只宝箱会沿用“已开启”状态。
            _run.ChestRewardRevealed = false;

            if (kind == RewardPickupKind.Chest)
                CompleteCurrentNode();

            EnterPostRewardPhase();
        }

        CardTemplate BuildCardTemplateForGrant(string ownerCharacterId, string definitionId, string displayName)
        {
            if (string.IsNullOrEmpty(definitionId))
                return null;

            var template = FindCardTemplate(definitionId);
            if (template == null)
            {
                template = new CardTemplate
                {
                    DefinitionId = definitionId,
                    DisplayName = string.IsNullOrEmpty(displayName) ? definitionId : displayName,
                    OwnerCharacterId = ownerCharacterId ?? ""
                };
            }
            else
            {
                template = ExpeditionBattleConfigBuilder.CloneTemplate(template);
            }

            ExpeditionBattleConfigBuilder.HydrateTemplateFromCatalog(template, _config.PlayerCardCatalog);

            if (string.IsNullOrEmpty(template.OwnerCharacterId) && !string.IsNullOrEmpty(ownerCharacterId))
                template.OwnerCharacterId = ownerCharacterId;

            return template;
        }

        void RecordRunAcquisition(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
                return;

            _run.RunAcquisitionLog.Add(line);
            while (_run.RunAcquisitionLog.Count > 40)
                _run.RunAcquisitionLog.RemoveAt(0);
        }

        CardTemplate FindCardTemplate(string definitionId)
        {
            foreach (var template in _config.PlayerCardCatalog)
            {
                if (template.DefinitionId == definitionId)
                    return template;
            }

            foreach (var encounter in _config.CombatEncounters)
            {
                foreach (var cc in encounter.Combatants)
                {
                    foreach (var template in cc.DeckTemplates)
                    {
                        if (template.DefinitionId == definitionId)
                            return template;
                    }
                }
            }

            return null;
        }

        bool ApplyEventOutcome(ExpeditionEventOutcome outcome)
        {
            if (outcome == null)
                return false;

            if (TryFailRunIfPartyWiped())
                return true;

            if (!string.IsNullOrEmpty(outcome.EventBattleKey))
                _run.PendingEventBattleKey = outcome.EventBattleKey;

            if (outcome.StartsCombat)
            {
                RecordLastBattleContext(CurrentBattleNumber, isElite: false, isBoss: false);
                _run.Phase = ExpeditionPhase.InBattle;
                _run.CurrentBattleSeed = 0;
                _run.CurrentBattleConfig = BuildBattleFromEncounter(outcome.CombatEncounterIndex, applyPartyHp: true);
                return true;
            }

            if (outcome.AdvanceNode)
            {
                var deferComplete = outcome.PendingRewardPickup != null && outcome.PendingRewardPickup.HasAnyReward;
                CompleteCurrentNode(allowRunComplete: !deferComplete);
            }

            if (_run.Phase == ExpeditionPhase.RunComplete)
                return true;

            if (TryEnterRewardPickupPhase(outcome.PendingRewardPickup))
                return true;

            EnterPostRewardPhase();
            return true;
        }

        BattleConfig BuildBattleFromEncounter(
            int encounterIndex,
            bool applyPartyHp,
            string monsterEncounterId = "",
            bool isElite = false,
            int battleLayer = 0,
            bool resume = false)
        {
            if (_config.CombatEncounters.Count == 0)
                throw new System.InvalidOperationException("ExpeditionConfig.CombatEncounters is empty.");

            if (_config.MonsterTemplates.Count == 0)
                throw new System.InvalidOperationException(
                    "ExpeditionConfig.MonsterTemplates 为空。请在 ExpeditionSetup 配置 MonsterCharacters，" +
                    "或执行 Grimhand → Content → Generate Demo ScriptableObjects。");

            var standard = _config.CombatEncounters[encounterIndex % _config.CombatEncounters.Count];
            var floor = battleLayer > 0 ? battleLayer : CurrentBattleNumber;
            var seed = ResolveBattleSeed(resume);
            BattleConfig template;
            if (_run.PendingEventBattleKey == MirrorPhantomEncounterBuilder.BattleKey)
                template = MirrorPhantomEncounterBuilder.BuildMirrorBattle(standard, _run.Party);
            else if (_run.PendingEventBattleKey == AdventurerRevengeEncounterBuilder.BattleKey)
                template = AdventurerRevengeEncounterBuilder.BuildRevengeBattle(standard);
            else if (_run.PendingEventBattleKey == AncientFurnaceEncounterBuilder.BattleKey)
            {
                var map = MonsterTemplateRegistry.BuildTemplateMap(_config);
                template = AncientFurnaceEncounterBuilder.BuildGolemBattle(standard, map);
            }
            else if (_run.PendingEventBattleKey == FelFlameAltarEncounterBuilder.BattleKey)
            {
                var map = MonsterTemplateRegistry.BuildTemplateMap(_config);
                // Continue 重建不推进远征 RNG；敌人由本场战斗种子决定。
                var eliteRng = resume
                    ? new BattleRng(seed ^ unchecked((int)0xFE15A11Au))
                    : _rng;
                template = FelFlameAltarEncounterBuilder.BuildEliteBattle(standard, floor, eliteRng, map);
            }
            else
            {
                var encounterId = monsterEncounterId;
                if (string.IsNullOrEmpty(encounterId))
                {
                    // 正常进战应从地图读到 encounterId；缺省时才 roll。Continue 不推进远征 RNG。
                    var rollRng = resume
                        ? new BattleRng(seed ^ unchecked((int)0xE11C011Eu))
                        : _rng;
                    encounterId = MonsterEncounterCatalog.Roll(floor, isElite, rollRng);
                }

                var encounter = MonsterEncounterCatalog.GetById(encounterId)
                                ?? MonsterEncounterCatalog.GetById(
                                    MonsterEncounterCatalog.Roll(
                                        floor,
                                        isElite,
                                        resume ? new BattleRng(seed ^ unchecked((int)0xE11C022Eu)) : _rng));
                if (encounter == null)
                    throw new System.InvalidOperationException(
                        $"无法解析怪物组合：layer={floor}, elite={isElite}, id={encounterId}");

                var map = MonsterTemplateRegistry.BuildTemplateMap(_config);
                template = MonsterEncounterBuilder.Build(standard, encounter, map);
            }

            var applyDivinePunishment = !resume && ConsumePendingDivinePunishment();

            ExpeditionPartyStatsRules.SyncPartyEffectiveMaxHp(_run.Party, _run.Relics, _run.RelicGrowthTiers);
            var config = ExpeditionBattleConfigBuilder.BuildEncounter(
                template,
                _run.Party,
                _run.Relics,
                seed,
                applyPartyHp,
                _run.MiracleLeafUsesRemaining,
                floor,
                _run.Modifiers,
                _config.PlayerCardCatalog,
                _config,
                _run.TalentRun,
                isBossBattle: false,
                _run.RelicGrowthTiers,
                _run.RunWideBonusCards);
            if (!_run.IsTutorialRun && string.IsNullOrEmpty(_run.PendingEventBattleKey))
                MonsterVariantAssigner.Apply(config, floor, isElite, seed, _run.Difficulty);
            DifficultyRules.ApplyToBattle(config, _run.Difficulty, isElite, isBoss: false);

            if (applyDivinePunishment && config.RunModifiers != null)
                config.RunModifiers.EnemyOutgoingDamagePercentBonus = 20;

            config.EnergyCap += _run.Modifiers.EnergyCapBonus;
            // 手牌上限固定 10；旧 HandLimitBonus 与 DrawPerTurnBonus 均计入每回合抽牌。
            config.HandLimit = 10;
            config.CardsDrawnPerTurn += _run.Modifiers.DrawPerTurnBonus + _run.Modifiers.HandLimitBonus;
            config.TurnStartEnergyRegen = System.Math.Max(config.TurnStartEnergyRegen, 4);
            config.RunModifiers.EtherealEntryCount = _run.V09EtherealEntryCount;
            config.RunModifiers.ExpeditionRespondSuccessCount = _run.V09ExpeditionRespondSuccessCount;
            config.RunModifiers.SandSpearExhaustCardsPlayed = _run.V09SandSpearExhaustCardsPlayed;
            ApplyEngravingLocksToBattle(config);

            if (_run.PendingEventBattleKey == MirrorPhantomEncounterBuilder.BattleKey)
                MirrorPhantomEncounterBuilder.FinalizeMirrorEnemyLoadout(config);

            if (_run.IsTutorialRun)
                config.SkipFloorScaling = true;

            return config;
        }

        /// <summary>
        /// 亵渎圣堂：消耗挂起；由调用方把本场战斗的敌人 +20% 增伤写入本场 BattleConfig（仅本场）。
        /// </summary>
        bool ConsumePendingDivinePunishment()
        {
            // 清掉旧版误写到远征的跨场增伤
            _run.Modifiers.EnemyOutgoingDamagePercentBonus = 0;

            if (!_run.Modifiers.DivinePunishmentActive)
                return false;

            _run.Modifiers.DivinePunishmentActive = false;
            return true;
        }

        void ApplyEngravingLocksToBattle(BattleConfig config)
        {
            if (config?.Combatants == null || _run.PendingCardEngravings == null
                || _run.PendingCardEngravings.Count == 0)
                return;

            var locked = new HashSet<string>();
            foreach (var pending in _run.PendingCardEngravings)
            {
                if (pending != null && !string.IsNullOrEmpty(pending.DeckInstanceId))
                    locked.Add(pending.DeckInstanceId);
            }

            if (locked.Count == 0)
                return;

            foreach (var cc in config.Combatants)
            {
                if (cc?.DeckTemplates == null)
                    continue;
                foreach (var template in cc.DeckTemplates)
                {
                    if (template == null || string.IsNullOrEmpty(template.DeckInstanceId))
                        continue;
                    if (!locked.Contains(template.DeckInstanceId))
                        continue;
                    if (template.Keywords == null)
                        continue;
                    if (!template.Keywords.Contains(CardEngravingRules.LockKeyword))
                        template.Keywords.Add(CardEngravingRules.LockKeyword);
                }
            }
        }

        BattleConfig BuildBossBattle(bool applyPartyHp, bool resume = false)
        {
            if (!resume)
            {
                _run.AchievementBattleStartConsumableCount = 0;
                foreach (var id in _run.ConsumableSlots)
                    if (!string.IsNullOrEmpty(id)) _run.AchievementBattleStartConsumableCount++;
            }
            BattleConfig template;
            var bossFloor = CurrentBattleNumber;
            var isAbyssBoss = bossFloor >= ExpeditionRegionRules.AbyssBossLayer;
            var isDungeonBoss = !isAbyssBoss && bossFloor >= ExpeditionRegionRules.DungeonBossLayer;
            var standard = _config.CombatEncounters.Count > 0
                ? _config.CombatEncounters[0]
                : null;
            var monsterTemplates = MonsterTemplateRegistry.BuildTemplateMap(_config);

            if (resume && TryBuildBossTemplateFromSavedName(standard, monsterTemplates, out template))
            {
                // 沿用进战已写入的 Boss 名，不再重 roll。
            }
            else if (isAbyssBoss)
            {
                template = CorruptedOceanGoddessBossEncounterBuilder.BuildTemplate(standard);
                _run.CurrentBossDisplayName = CorruptedOceanGoddessBossEncounterBuilder.DisplayName;
            }
            else if (isDungeonBoss)
            {
                template = Floor40BossEncounterBuilder.BuildRandomTemplate(standard, _rng, monsterTemplates);
                _run.CurrentBossDisplayName = ResolveBossDisplayName(template);
            }
            else if (_config.BossEncounters.Count > 1)
            {
                template = _config.BossEncounters[_rng.NextIndex(_config.BossEncounters.Count)];
                _run.CurrentBossDisplayName = ResolveBossDisplayName(template);
            }
            else if (_config.BossEncounters.Count == 1)
            {
                template = _config.BossEncounters[0];
                _run.CurrentBossDisplayName = ResolveBossDisplayName(template);
            }
            else
            {
                template = Floor10BossEncounterBuilder.BuildRandomTemplate(standard, _rng);
                _run.CurrentBossDisplayName = ResolveBossDisplayName(template);
            }

            var seed = ResolveBattleSeed(resume);
            var applyDivinePunishment = !resume && ConsumePendingDivinePunishment();

            ExpeditionPartyStatsRules.SyncPartyEffectiveMaxHp(_run.Party, _run.Relics, _run.RelicGrowthTiers);
            var config = ExpeditionBattleConfigBuilder.BuildEncounter(
                template,
                _run.Party,
                _run.Relics,
                seed,
                applyPartyHp,
                _run.MiracleLeafUsesRemaining,
                CurrentBattleNumber,
                _run.Modifiers,
                _config.PlayerCardCatalog,
                _config,
                _run.TalentRun,
                isBossBattle: true,
                _run.RelicGrowthTiers,
                _run.RunWideBonusCards);
            DifficultyRules.ApplyToBattle(config, _run.Difficulty, isElite: false, isBoss: true);

            if (applyDivinePunishment && config.RunModifiers != null)
                config.RunModifiers.EnemyOutgoingDamagePercentBonus = 20;

            config.EnergyCap += _run.Modifiers.EnergyCapBonus;
            // 手牌上限固定 10；旧 HandLimitBonus 与 DrawPerTurnBonus 均计入每回合抽牌。
            config.HandLimit = 10;
            config.CardsDrawnPerTurn += _run.Modifiers.DrawPerTurnBonus + _run.Modifiers.HandLimitBonus;
            config.TurnStartEnergyRegen = System.Math.Max(config.TurnStartEnergyRegen, 4);
            config.RunModifiers.EtherealEntryCount = _run.V09EtherealEntryCount;
            config.RunModifiers.ExpeditionRespondSuccessCount = _run.V09ExpeditionRespondSuccessCount;
            config.RunModifiers.SandSpearExhaustCardsPlayed = _run.V09SandSpearExhaustCardsPlayed;
            ApplyEngravingLocksToBattle(config);

            if (_run.PendingEventBattleKey == MirrorPhantomEncounterBuilder.BattleKey)
                MirrorPhantomEncounterBuilder.FinalizeMirrorEnemyLoadout(config);

            return config;
        }

        bool TryBuildBossTemplateFromSavedName(
            BattleConfig standard,
            System.Collections.Generic.IReadOnlyDictionary<string, CombatantConfig> monsterTemplates,
            out BattleConfig template)
        {
            template = null;
            var name = _run.CurrentBossDisplayName;
            if (string.IsNullOrEmpty(name))
                return false;

            if (name == Floor10BossEncounterBuilder.GhostQueenDisplayName)
            {
                template = Floor10BossEncounterBuilder.BuildTemplate(standard, Floor10BossKind.GhostQueen);
                return true;
            }

            if (name == Floor10BossEncounterBuilder.SkeletonKingDisplayName)
            {
                template = Floor10BossEncounterBuilder.BuildTemplate(standard, Floor10BossKind.SkeletonKing);
                return true;
            }

            if (name == DarkKnightBossEncounterBuilder.DisplayName)
            {
                template = Floor40BossEncounterBuilder.BuildTemplate(
                    standard, Floor40BossKind.DarkKnight, monsterTemplates);
                return true;
            }

            if (name == WardenBossEncounterBuilder.DisplayName)
            {
                template = Floor40BossEncounterBuilder.BuildTemplate(
                    standard, Floor40BossKind.Warden, monsterTemplates);
                return true;
            }

            if (name == CorruptedOceanGoddessBossEncounterBuilder.DisplayName)
            {
                template = CorruptedOceanGoddessBossEncounterBuilder.BuildTemplate(standard);
                return true;
            }

            if (_config.BossEncounters != null)
            {
                foreach (var encounter in _config.BossEncounters)
                {
                    if (encounter == null)
                        continue;
                    if (ResolveBossDisplayName(encounter) != name)
                        continue;
                    template = encounter;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 首次进战：从远征 RNG 取种子并写入存档；Continue 重建：复用已存种子，不推进远征 RNG。
        /// </summary>
        int ResolveBattleSeed(bool resume)
        {
            if (_run.CurrentBattleSeed > 0)
                return _run.CurrentBattleSeed;

            if (resume)
            {
                _run.CurrentBattleSeed = DeriveStableBattleSeed();
                return _run.CurrentBattleSeed;
            }

            _run.CurrentBattleSeed = _rng.NextInt(1, int.MaxValue);
            return _run.CurrentBattleSeed;
        }

        int DeriveStableBattleSeed()
        {
            unchecked
            {
                var layer = (_run.Map?.NodesCompleted ?? 0) + 1;
                var option = 0;
                var mapLayer = _run.Map?.GetLayer(layer);
                if (mapLayer?.ChosenOptionIndex != null)
                    option = mapLayer.ChosenOptionIndex.Value;

                var h = (uint)_config.RunSeed;
                h = h * 16777619u ^ (uint)layer;
                h = h * 16777619u ^ (uint)option;
                if (!string.IsNullOrEmpty(_run.PendingEventBattleKey))
                    h = h * 16777619u ^ (uint)_run.PendingEventBattleKey.GetHashCode();
                if (!string.IsNullOrEmpty(_run.CurrentBossDisplayName))
                    h = h * 16777619u ^ (uint)_run.CurrentBossDisplayName.GetHashCode();
                if (h == 0)
                    h = 1;
                return (int)(h & 0x7FFFFFFF);
            }
        }

        void ClearCurrentBattleIdentity()
        {
            _run.CurrentBattleSeed = 0;
        }

        static string ResolveBossDisplayName(BattleConfig template)
        {
            if (template?.Combatants == null)
                return Floor10BossEncounterBuilder.SkeletonKingDisplayName;

            foreach (var cc in template.Combatants)
            {
                if (cc.Team != TeamSide.Enemy)
                    continue;

                if (cc.CharacterDefinitionId == GhostQueenBossEncounterBuilder.CharacterId)
                    return Floor10BossEncounterBuilder.GhostQueenDisplayName;

                if (cc.CharacterDefinitionId == StoneGolemBossEncounterBuilder.CharacterId)
                    return StoneGolemBossEncounterBuilder.DisplayName;

                if (cc.CharacterDefinitionId == WardenBossEncounterBuilder.CharacterId)
                    return WardenBossEncounterBuilder.DisplayName;

                if (cc.CharacterDefinitionId == DarkKnightBossEncounterBuilder.CharacterId)
                    return DarkKnightBossEncounterBuilder.DisplayName;

                if (cc.CharacterDefinitionId == CorruptedOceanGoddessBossEncounterBuilder.CharacterId)
                    return CorruptedOceanGoddessBossEncounterBuilder.DisplayName;

                if (cc.CharacterDefinitionId == "char_skeleton_king")
                    return Floor10BossEncounterBuilder.SkeletonKingDisplayName;

                if (!string.IsNullOrEmpty(cc.DisplayName))
                    return cc.DisplayName;
            }

            return Floor10BossEncounterBuilder.SkeletonKingDisplayName;
        }

        public bool CompleteEventInteractionStep(
            string selectedCharacterId = null,
            string selectedCardKey = null,
            string selectedSecondCardKey = null,
            IReadOnlyList<string> selectedCardKeys = null)
        {
            if (_run.Phase != ExpeditionPhase.EventInteraction || _run.EventInteraction == null)
                return false;

            var interaction = _run.EventInteraction;
            if (interaction.StepIndex < 0 || interaction.StepIndex >= interaction.Steps.Count)
                return false;

            var step = interaction.Steps[interaction.StepIndex];
            switch (step.Kind)
            {
                case ExpeditionEventStepKind.ShowTeamHpLoss:
                    ApplyEventStepTeamHpLoss(step);
                    ExpeditionPartyStatsRules.SyncPartyEffectiveMaxHp(_run.Party, _run.Relics, _run.RelicGrowthTiers);
                    break;
                case ExpeditionEventStepKind.PickMemberHpLoss:
                    if (!TryFindPartyMember(selectedCharacterId, out var lossMember))
                        return false;
                    ApplyEventStepMemberHpLoss(lossMember, step);
                    ExpeditionPartyStatsRules.SyncPartyEffectiveMaxHp(_run.Party, _run.Relics, _run.RelicGrowthTiers);
                    interaction.SelectedCharacterId = selectedCharacterId;
                    break;
                case ExpeditionEventStepKind.PickMemberForBuff:
                    if (interaction.StepIndex > 0 &&
                        interaction.Steps[interaction.StepIndex - 1].Kind == ExpeditionEventStepKind.PickMemberHpLoss &&
                        !string.IsNullOrEmpty(interaction.SelectedCharacterId))
                    {
                        selectedCharacterId = interaction.SelectedCharacterId;
                    }

                    if (!TryFindPartyMember(selectedCharacterId, out _))
                        return false;

                    interaction.SelectedCharacterId = selectedCharacterId;
                    break;
                case ExpeditionEventStepKind.PickCardRemove:
                    if (!TryResolveDeckEntry(selectedCardKey, out _))
                        return false;
                    QueuePendingCardAction(interaction, step.Kind, selectedCardKey, "", step.PersonalAttackBonus);
                    break;
                case ExpeditionEventStepKind.PickCardUpgrade:
                    if (!TryResolveDeckEntry(selectedCardKey, out _))
                        return false;
                    QueuePendingCardAction(interaction, step.Kind, selectedCardKey, "", step.PersonalAttackBonus);
                    break;
                case ExpeditionEventStepKind.PickThreeCardsUpgrade:
                    if (!TryQueuePendingThreeCardUpgrades(interaction, selectedCardKeys))
                        return false;
                    break;
                case ExpeditionEventStepKind.PickTwoCardsForFusion:
                    if (!TryResolveDeckEntry(selectedCardKey, out var firstEntry)
                        || !TryResolveDeckEntry(selectedSecondCardKey, out var secondEntry))
                    {
                        return false;
                    }

                    if (firstEntry.Key == secondEntry.Key)
                        return false;

                    var fusionRarityA = CardRarityTable.GetOrDefault(firstEntry.Template.DefinitionId);
                    var fusionRarityB = CardRarityTable.GetOrDefault(secondEntry.Template.DefinitionId);
                    if (fusionRarityA != fusionRarityB)
                        return false;

                    QueuePendingCardAction(
                        interaction,
                        step.Kind,
                        selectedCardKey,
                        selectedSecondCardKey,
                        step.PersonalAttackBonus);
                    break;
                case ExpeditionEventStepKind.ShowMessage:
                    if (!ApplyPendingCardAction(interaction))
                        return false;

                    if (!string.IsNullOrEmpty(step.Message))
                        _run.LastEventMessage = step.Message;
                    break;
                default:
                    return false;
            }

            if (step.Kind is ExpeditionEventStepKind.ShowTeamHpLoss or ExpeditionEventStepKind.PickMemberHpLoss)
            {
                if (TryFailRunIfPartyWiped())
                {
                    _run.EventInteraction = null;
                    return true;
                }
            }

            interaction.StepIndex++;
            if (interaction.StepIndex >= interaction.Steps.Count)
                FinishEventInteractionSequence();

            return true;
        }

        static void QueuePendingCardAction(
            ExpeditionEventInteractionState interaction,
            ExpeditionEventStepKind kind,
            string primaryKey,
            string secondaryKey,
            int upgradeBonus)
        {
            interaction.PendingApplyKind = kind;
            interaction.HasPendingCardAction = true;
            interaction.PendingPrimaryCardKey = primaryKey ?? "";
            interaction.PendingSecondaryCardKey = secondaryKey ?? "";
            interaction.PendingUpgradeBonus = upgradeBonus;
            interaction.PendingCardKeys.Clear();
        }

        bool TryQueuePendingThreeCardUpgrades(
            ExpeditionEventInteractionState interaction,
            IReadOnlyList<string> selectedCardKeys)
        {
            if (interaction == null)
                return false;

            // 无可升级卡时允许空确认跳过
            if (selectedCardKeys == null || selectedCardKeys.Count == 0)
            {
                interaction.HasPendingCardAction = false;
                interaction.PendingCardKeys.Clear();
                interaction.PendingPrimaryCardKey = "";
                interaction.PendingSecondaryCardKey = "";
                interaction.PendingUpgradeBonus = 0;
                return true;
            }

            if (selectedCardKeys.Count > 3)
                return false;

            if (string.IsNullOrEmpty(interaction.SelectedCharacterId))
                return false;

            var seen = new HashSet<string>();
            interaction.PendingCardKeys.Clear();
            foreach (var key in selectedCardKeys)
            {
                if (string.IsNullOrEmpty(key) || !seen.Add(key))
                    return false;

                if (!TryResolveDeckEntry(key, out var entry))
                    return false;

                if (entry.MemberId != interaction.SelectedCharacterId)
                    return false;

                if (!TryFindPartyMember(entry.MemberId, out var member))
                    return false;

                if (!CardUpgradeRules.CanUpgrade(member, entry.Template))
                    return false;

                interaction.PendingCardKeys.Add(key);
            }

            interaction.PendingApplyKind = ExpeditionEventStepKind.PickThreeCardsUpgrade;
            interaction.HasPendingCardAction = true;
            interaction.PendingPrimaryCardKey = interaction.PendingCardKeys.Count > 0
                ? interaction.PendingCardKeys[0]
                : "";
            interaction.PendingSecondaryCardKey = interaction.PendingCardKeys.Count > 1
                ? interaction.PendingCardKeys[1]
                : "";
            interaction.PendingUpgradeBonus = 1;
            return true;
        }

        bool ApplyPendingCardAction(ExpeditionEventInteractionState interaction)
        {
            if (interaction == null || !interaction.HasPendingCardAction)
                return true;

            switch (interaction.PendingApplyKind)
            {
                case ExpeditionEventStepKind.PickCardRemove:
                    if (!TryResolveDeckEntry(interaction.PendingPrimaryCardKey, out var removeEntry))
                        return false;
                    if (!ExpeditionRunDeckMutations.TryRemoveCard(_run, _config, removeEntry))
                        return false;
                    break;
                case ExpeditionEventStepKind.PickCardUpgrade:
                    if (!TryResolveDeckEntry(interaction.PendingPrimaryCardKey, out var upgradeEntry))
                        return false;
                    if (!TryFindPartyMember(upgradeEntry.MemberId, out var upgradeMember))
                        return false;
                    if (!ExpeditionRunDeckMutations.TryUpgradeCard(
                            upgradeMember,
                            upgradeEntry,
                            interaction.PendingUpgradeBonus > 0 ? interaction.PendingUpgradeBonus : 1))
                    {
                        return false;
                    }
                    break;
                case ExpeditionEventStepKind.PickThreeCardsUpgrade:
                    foreach (var key in interaction.PendingCardKeys)
                    {
                        if (!TryResolveDeckEntry(key, out var multiUpgradeEntry))
                            return false;
                        if (!TryFindPartyMember(multiUpgradeEntry.MemberId, out var multiMember))
                            return false;
                        if (!ExpeditionRunDeckMutations.TryUpgradeCard(multiMember, multiUpgradeEntry, 1))
                            return false;
                    }
                    break;
                case ExpeditionEventStepKind.PickTwoCardsForFusion:
                    if (!TryResolveDeckEntry(interaction.PendingPrimaryCardKey, out var firstFusionEntry)
                        || !TryResolveDeckEntry(interaction.PendingSecondaryCardKey, out var secondFusionEntry))
                    {
                        return false;
                    }

                    if (!ExpeditionRunDeckMutations.TryFuseCards(
                            _config,
                            _run,
                            firstFusionEntry,
                            secondFusionEntry,
                            _rng,
                            out var fused,
                            out var owner))
                    {
                        return false;
                    }

                    if (fused != null && owner != null)
                    {
                        _run.PendingDeferredReward =
                            ExpeditionRewardPickupFactory.Card(fused, owner, "流浪铁匠");
                    }
                    break;
                default:
                    return false;
            }

            interaction.HasPendingCardAction = false;
            interaction.PendingPrimaryCardKey = "";
            interaction.PendingSecondaryCardKey = "";
            interaction.PendingUpgradeBonus = 0;
            interaction.PendingCardKeys.Clear();
            return true;
        }

        void ApplyEventStepTeamHpLoss(ExpeditionEventInteractionStep step)
        {
            if (!string.IsNullOrEmpty(step.TargetCharacterId))
            {
                if (TryFindPartyMember(step.TargetCharacterId, out var target))
                    ApplyEventStepMemberHpChange(target, step);
                return;
            }

            foreach (var member in _run.Party)
                ApplyEventStepMemberHpChange(member, step);
        }

        static void ApplyPostBattleRelicHeals(ExpeditionRunState run)
        {
            if (run?.Party == null || run.Party.Count == 0)
                return;

            var mods = RelicDatabase.BuildModifiers(run.Relics, run.RelicGrowthTiers);
            if (mods.PostBattleTeamHealPercent <= 0f)
                return;

            foreach (var member in run.Party)
            {
                if (member == null || member.Hp <= 0)
                    continue;

                var heal = System.Math.Max(
                    1,
                    (int)System.Math.Round(member.MaxHp * mods.PostBattleTeamHealPercent / 100f));
                member.Hp = System.Math.Min(member.MaxHp, member.Hp + heal);
            }
        }

        static void ApplyEventStepMemberHpLoss(PartyMemberSnapshot member, ExpeditionEventInteractionStep step) =>
            ApplyEventStepMemberHpChange(member, step, null, null, null);

        void ApplyEventStepMemberHpChange(PartyMemberSnapshot member, ExpeditionEventInteractionStep step)
        {
            ApplyEventStepMemberHpChange(member, step, _run.Party, _run.Relics, _run.RelicGrowthTiers);
        }

        static void ApplyEventStepMemberHpChange(
            PartyMemberSnapshot member,
            ExpeditionEventInteractionStep step,
            IReadOnlyList<PartyMemberSnapshot> party,
            IReadOnlyList<string> relicIds,
            Dictionary<string, int> relicGrowthTiers)
        {
            if (member == null)
                return;

            var hpBonus = ExpeditionPartyStatsRules.GetPartyMaxHpBonus(party, relicIds, relicGrowthTiers);
            var maxHp = ExpeditionPartyStatsRules.GetEffectiveMaxHp(member, hpBonus);

            if (step.FlatHpDelta != 0)
            {
                if (step.FlatHpDelta > 0)
                    member.Hp = System.Math.Min(maxHp, member.Hp + step.FlatHpDelta);
                else
                    member.Hp = System.Math.Max(0, member.Hp - System.Math.Abs(step.FlatHpDelta));
                return;
            }

            if (step.PercentHpDelta == 0)
                return;

            if (step.PercentHpDelta > 0)
            {
                var heal = System.Math.Max(1, maxHp * step.PercentHpDelta / 100);
                member.Hp = System.Math.Min(maxHp, member.Hp + heal);
                return;
            }

            if (step.PercentFromMaxHp)
            {
                var maxHpLoss = System.Math.Max(1, maxHp * System.Math.Abs(step.PercentHpDelta) / 100);
                member.MaxHpPenalty += maxHpLoss;
                member.Hp = System.Math.Max(0, member.Hp - maxHpLoss);
                return;
            }

            var currentHpLoss = System.Math.Max(1, member.Hp * System.Math.Abs(step.PercentHpDelta) / 100);
            member.Hp = System.Math.Max(0, member.Hp - currentHpLoss);
        }

        bool TryFindPartyMember(string characterId, out PartyMemberSnapshot member)
        {
            member = null;
            if (string.IsNullOrEmpty(characterId))
                return false;

            foreach (var candidate in _run.Party)
            {
                if (candidate.CharacterDefinitionId != characterId)
                    continue;

                member = candidate;
                return true;
            }

            return false;
        }

        bool TryResolveDeckEntry(string cardKey, out ExpeditionRunDeckMutations.DeckCardEntry entry)
        {
            entry = null;
            if (string.IsNullOrEmpty(cardKey))
                return false;

            foreach (var candidate in ExpeditionRunDeckMutations.ListSelectableCards(_config, _run))
            {
                if (candidate.Key != cardKey)
                    continue;

                entry = candidate;
                return true;
            }

            return false;
        }

        void ApplyPendingTravelerGift()
        {
            var curseOwnerId = _run.PendingTravelerGiftCurseOwnerId;
            if (string.IsNullOrEmpty(curseOwnerId))
                return;

            _run.PendingTravelerGiftCurseOwnerId = "";
            AddChaosTouchCurse();
        }

        void AddChaosTouchCurse()
        {
            // 已在 RunWideBonusCards 中则不再重复塞入（Continue / 重入保护）。
            for (var i = 0; i < _run.RunWideBonusCards.Count; i++)
            {
                var existing = _run.RunWideBonusCards[i];
                if (existing != null && existing.DefinitionId == "curse_chaos_touch")
                    return;
            }

            var curseTemplate = FindCardTemplate("curse_chaos_touch") ?? CreateChaosTouchFallbackTemplate();
            var clone = ExpeditionBattleConfigBuilder.CloneTemplate(curseTemplate);
            // 诅咒牌无归属角色：进 RunWideBonusCards（特殊公共槽），不进升级/刻印列表，但会进抽弃循环。
            clone.OwnerCharacterId = "";
            clone.DefinitionId = "curse_chaos_touch";
            if (string.IsNullOrEmpty(clone.DisplayName))
                clone.DisplayName = "混沌之触";
            if (!clone.Keywords.Contains("curse"))
                clone.Keywords.Add("curse");

            ExpeditionRunDeckRules.TryAddRunWideBonusCard(_config, _run, clone, RecordRunAcquisition);
        }

        static CardTemplate CreateChaosTouchFallbackTemplate()
        {
            var template = new CardTemplate
            {
                DefinitionId = "curse_chaos_touch",
                DisplayName = "混沌之触",
                OwnerCharacterId = "",
                Cost = 1,
                CardType = CardType.Status
            };
            template.Keywords.Add("curse");
            return template;
        }

        void FinishEventInteractionSequence()
        {
            var interaction = _run.EventInteraction;
            _run.EventInteraction = null;

            if (_run.Phase != ExpeditionPhase.EventInteraction)
                return;

            interaction?.DeferredRunAction?.Invoke(_run);
            if (TryFailRunIfPartyWiped())
                return;

            if (interaction?.DeferredOutcome != null)
            {
                var deferred = interaction.DeferredOutcome;
                deferred.DeferredRunAction?.Invoke(_run);

                if (_run.PendingDeferredReward != null)
                {
                    if (deferred.PendingRewardPickup == null)
                        deferred.PendingRewardPickup = _run.PendingDeferredReward;
                    _run.PendingDeferredReward = null;
                }

                if (deferred.PendingRewardPickup != null
                    && deferred.PendingRewardPickup.ResolveStatCharacterFromInteraction
                    && !string.IsNullOrEmpty(interaction.SelectedCharacterId)
                    && TryFindPartyMember(interaction.SelectedCharacterId, out var statMember))
                {
                    deferred.PendingRewardPickup.StatCharacterId = statMember.CharacterDefinitionId;
                    deferred.PendingRewardPickup.StatCharacterName = statMember.DisplayName;
                }

                ApplyPendingTravelerGift();
                if (TryFailRunIfPartyWiped())
                    return;

                ApplyEventOutcome(deferred);
                return;
            }

            ApplyPendingTravelerGift();
            if (TryFailRunIfPartyWiped())
                return;

            ApplyEventOutcome(new ExpeditionEventOutcome { Message = _run.LastEventMessage });
        }

        static bool AreOnlyShowMessageSteps(IReadOnlyList<ExpeditionEventInteractionStep> steps)
        {
            if (steps == null || steps.Count == 0)
                return false;

            foreach (var step in steps)
            {
                if (step == null || step.Kind != ExpeditionEventStepKind.ShowMessage)
                    return false;
            }

            return true;
        }
    }
}
