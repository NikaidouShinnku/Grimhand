using System;
using System.Collections.Generic;
using Grimhand.Battle.Events;
using Grimhand.Battle.Model;
using Grimhand.Battle.Reactions;
using Grimhand.Battle.Rules;
using Grimhand.Battle.Status;
using Grimhand.Battle.V09;
using Grimhand.Battle.V091;
using Grimhand.Core;

namespace Grimhand.Battle.Effects
{
    public static class DamageRules
    {
        public static void ApplyDamage(
            BattleState state,
            CombatantState actor,
            CombatantState target,
            int power,
            CardType cardType,
            System.Collections.Generic.List<BattleEvent> events,
            bool canTriggerParry = true,
            bool isSacrificeDamage = false,
            BattleRng rng = null,
            string logSuffix = "",
            int cardCost = 0,
            int ignoreDefPercent = 0,
            bool redirectedByGuard = false,
            int sourceCardInstanceId = 0,
            bool isAoEWave = false)
        {
            if (target == null || !target.IsAlive)
                return;

            if (state != null)
            {
                state.LastDamageHadRespondDefense = false;
                // A fully negated hit must not inherit damage/kill flags from a
                // previous hit (otherwise lifesteal and on-kill healing misfire).
                state.LastAction = new LastActionSnapshot(actor?.Id ?? "", ActionKind.Attack, target.Id, false, 0);
            }

            var recipient = CombatMechanicsRules.ResolveDamageRecipient(state, actor, target);
            var isGuardRedirect = recipient.Id != target.Id;
            if (isGuardRedirect)
                redirectedByGuard = true;

            var outgoingPower = RelicBattleRules.ComputeOutgoingPower(
                state,
                actor,
                cardType,
                power,
                isSacrificeDamage,
                cardCost,
                applyPositionMultiplier: false,
                sourceCardInstanceId > 0 ? state?.GetCard(sourceCardInstanceId) : null);

            RelicEffectRules.AdjustRelicOutgoingDamage(
                state, actor, recipient, cardType, ref outgoingPower, ref ignoreDefPercent);

            if (actor != null)
                ignoreDefPercent = System.Math.Max(
                    ignoreDefPercent,
                    V091MechanicsRules.GetIgnoreDefPercentForAttacker(actor));

            RelicBattleRules.MarkFirstAttackConsumed(state, actor, cardType);

            var raw = outgoingPower;

            // 女王的命令等：在扣护甲前转嫁，避免原目标吞掉护甲后 hpDamage=0 导致转伤失效
            var defenderMitigated = 0;
            var hadDefenderArm = false;
            var originalRecipientId = recipient.Id;
            DefenderRespondArm consumedArm = null;
            if (raw > 0 && !isSacrificeDamage)
            {
                var redirectHp = raw;
                hadDefenderArm = DefenderRespondArmRules.TryConsumeForIncomingPlayerAttack(
                    state, actor, ref recipient, ref redirectHp, events, out defenderMitigated,
                    out consumedArm, rng, sourceCardInstanceId);
                if (hadDefenderArm)
                    raw = redirectHp;
            }

            var respondBlockerId = hadDefenderArm ? originalRecipientId : "";

            // 无敌/闪避必须在扣甲与「首击加甲」之前：完全不受伤害时不应消耗或凭空叠甲。
            if (raw > 0
                && !isSacrificeDamage
                && TryNegateIncomingBeforeBlock(
                    state, actor, recipient, cardType, rng, events,
                    respondBlockerId, defenderMitigated, hadDefenderArm,
                    sourceCardInstanceId, isAoEWave))
            {
                return;
            }

            if (raw > 0)
                BossTraitRules.TryApplyFirstHitBlock(state, recipient, events);

            // 城堡骑士：先加本回合首击护甲，再进入打甲结算（否则会变成「打完后凭空多出护甲」）。
            if (raw > 0
                && !isSacrificeDamage
                && cardType == CardType.Attack)
            {
                RelicBattleRules.TryApplyWarriorFirstHitBlock(state, recipient, actor, events);
            }

            // 圣骑之盾：本回合首次被攻击的友方，整段伤害（含打甲）-30%
            raw = RelicBattleRules.ApplyTeamFirstAttackDamageReduction(
                state, actor, recipient, cardType, isSacrificeDamage, raw);

            if (!isSacrificeDamage)
                raw = MonsterVariantRules.ReduceFirstHit(recipient, raw);

            var blockBeforeHit = recipient.Block;
            var effectiveBlock = CombatModifierRules.ComputeEffectiveBlock(recipient, ignoreDefPercent);
            var blocked = Math.Min(effectiveBlock, raw);
            // 无视 N% 护甲：按有效护甲折算格挡量，仍扣减真实护甲（例：10 护甲 + 50% 无视 + 10 伤 → 护甲 -5，HP -5）
            recipient.Block = Math.Max(0, recipient.Block - blocked);

            // 攻击命中（含全额被护甲吸收）：荆棘/受击计数等按「受到攻击」结算，不要求掉血
            if (raw > 0
                && !isSacrificeDamage
                && actor != null
                && actor.Team != recipient.Team
                && cardType == CardType.Attack)
            {
                V091MechanicsRules.OnAttacked(state, recipient, actor, events, rng);
                PassiveCardMechanicsRules.TryTriggerBloodPuppetShelter(state, recipient, events);
            }

            var afterBlock = raw - blocked;

            var hpDamage = CombatModifierRules.ApplyIncomingDamageModifiers(
                recipient, afterBlock, ignoreDefPercent);

            if (redirectedByGuard)
                hpDamage = CombatMechanicsRules.ApplyGuardReduction(hpDamage, recipient);

            hpDamage = RelicBattleRules.ApplyIncomingDamageRelics(
                state, actor, recipient, hpDamage, rng, events, out var talentBlocked, blockBeforeHit);
            if (talentBlocked > 0)
                blocked += talentBlocked;

            var beforeRespondMitigation = hpDamage;
            hpDamage = RespondEffectExecutor.ApplyMitigation(
                state, sourceCardInstanceId, recipient.Id, hpDamage);
            var respondMitigated = beforeRespondMitigation - hpDamage + defenderMitigated;
            var hadRespondDefense = hadDefenderArm
                || respondMitigated > 0
                || RespondEffectExecutor.HasRespondDefenseForHit(
                    state, sourceCardInstanceId, recipient.Id);

            hpDamage = ProtectHealthLoss(state, recipient, hpDamage, events);
            hpDamage = ApplySurvivalEffects(state, recipient, hpDamage, events, out var survivalBlocked);
            blocked += survivalBlocked;

            if (!isSacrificeDamage && cardType == CardType.Attack && actor != null && actor.Id != recipient.Id)
                recipient.HitThisTurn = true;

            if (hpDamage > 0)
                recipient.HitThisTurn = true;

            hpDamage = MinionTraitRules.ApplySpiderPoisonVulnerability(state, recipient, hpDamage);

            var hpBefore = recipient.Hp;
            var wasAlive = recipient.IsAlive;
            if (hpDamage > 0)
            {
                // v0.9 背水一战：HP将降至0以下时保留1HP
                recipient.Hp = Math.Max(0, recipient.Hp - hpDamage);
            }

            BossTraitRules.TryTriggerGhostQueenEnrage(state, recipient, hpBefore, events);
            if (hpDamage > 0)
                MinionTraitRules.OnDamageTaken(state, recipient, hpDamage, events);

            if (!recipient.IsAlive && wasAlive
                && CombatMechanicsRules.TryPreventDeathWithReviveBlessing(state, recipient, events))
            {
                wasAlive = true;
            }

            var killed = wasAlive && !recipient.IsAlive;

            if (killed)
            {
                state.AchievementTelemetry.DirectKill(actor, recipient, sourceCardInstanceId);
                state.AchievementTelemetry.Died(state, recipient);
            }

            events.Add(new BattleEvent(BattleEventKind.DamageApplied, $"{actor.DisplayName} -> {recipient.DisplayName}{logSuffix}")
            {
                CombatantId = actor.Id,
                TargetId = recipient.Id,
                Amount = hpDamage,
                BlockedAmount = blocked,
                RespondMitigatedAmount = respondMitigated,
                HadRespondDefense = hadRespondDefense,
                RespondBlockerId = respondBlockerId,
                IsSacrificeDamage = isSacrificeDamage,
                IsAoEWave = isAoEWave,
                CardType = cardType,
                CardInstanceId = sourceCardInstanceId
            });

            // 深渊被动上毒等：必须在 DamageApplied 之后，保证演出「伤害 → 中毒」
            if (hpDamage > 0)
                BerserkerRules.IncomingAttack(state, actor, recipient, hpDamage, sourceCardInstanceId, isSacrificeDamage, events);

            if (hpDamage > 0)
                MinionTraitRules.OnDamageDealt(state, actor, recipient, hpDamage, events);

            // 腐蚀蟹：受击（含打甲）后上毒，同样须在 DamageApplied 之后
            if (raw > 0)
                MinionTraitRules.OnIncomingDamageHit(state, actor, recipient, events, rng);

            if (state != null)
                state.LastDamageHadRespondDefense = hadRespondDefense;

            // 铁壁牢门等：主伤害事件之后再打副作用，保证演出顺序
            if (consumedArm != null)
            {
                var armOwner = state.GetCombatant(originalRecipientId) ?? recipient;
                DefenderRespondArmRules.ApplyConsumedSideEffects(state, armOwner, consumedArm, events, rng);
            }

            state.LastAction = new LastActionSnapshot(actor.Id, ActionKind.Attack, recipient.Id, killed, hpDamage);

            if (hpDamage > 0)
            {
                CombatMechanicsRules.TryTriggerUnyielding(state, recipient, events);
                PassiveCardMechanicsRules.OnDamageTakenBattleWill(state, recipient, hpDamage, events);
                // v0.9 两界行者：受击后获虚化
                V09NewMechanicsRules.AfterDamageResolveEtherealOnNextHit(state, recipient, hpDamage, events);
                V091MechanicsRules.OnHpDamageTaken(state, recipient, hpDamage, events);
                // v0.9 蛇 s2_lv2：单次受到超过25%最大HP伤害后清负面
                TalentBattleRules.OnDamageTakenV09(state, recipient, hpDamage, events);
            }

            if (killed)
            {
                BerserkerRules.Killed(state, actor, recipient, sourceCardInstanceId, events);
                events.Add(new BattleEvent(BattleEventKind.CharacterDied, recipient.DisplayName)
                {
                    CombatantId = recipient.Id
                });
                CombatantDeathRules.OnCharacterDied(state, recipient, events, rng);

                if (recipient.Team == TeamSide.Enemy && actor != null)
                    RelicEffectRules.OnEnemyKilled(state, actor, events, rng);
            }
            else if (hpDamage > 0 && actor != null && recipient.Team == TeamSide.Enemy)
            {
                TalentBattleRules.OnMageDamageDealt(state, actor, recipient, hpDamage, events);
            }
        }

        /// <summary>
        /// 真实伤害：无视护甲、减伤、易伤等，直接扣 HP。
        /// 不触发深渊「造成 HP 伤害上毒」等 OnDamageDealt，避免与主伤害被动叠算。
        /// </summary>
        public static void ApplyTrueDamage(
            BattleState state,
            CombatantState actor,
            CombatantState recipient,
            int amount,
            List<BattleEvent> events,
            int sourceCardInstanceId = 0)
        {
            if (state == null || recipient == null || amount <= 0 || !recipient.IsAlive)
                return;

            var wasAlive = recipient.IsAlive;
            var hpBefore = recipient.Hp;
            amount = ProtectHealthLoss(state, recipient, amount, events);
            if (amount <= 0)
                return;

            amount = ApplySurvivalEffects(state, recipient, amount, events, out _);
            if (amount <= 0)
                return;

            recipient.Hp = Math.Max(0, recipient.Hp - amount);
            BossTraitRules.TryTriggerGhostQueenEnrage(state, recipient, hpBefore, events);
            recipient.HitThisTurn = true;

            if (!recipient.IsAlive && wasAlive
                && CombatMechanicsRules.TryPreventDeathWithReviveBlessing(state, recipient, events))
            {
                wasAlive = true;
            }

            var killed = wasAlive && !recipient.IsAlive;
            if (killed)
            {
                state.AchievementTelemetry.DirectKill(actor, recipient, sourceCardInstanceId);
                state.AchievementTelemetry.Died(state, recipient);
            }
            var actorName = actor?.DisplayName ?? "真实伤害";
            events.Add(new BattleEvent(BattleEventKind.DamageApplied, $"{actorName} -> {recipient.DisplayName}（真实）")
            {
                CombatantId = actor?.Id,
                TargetId = recipient.Id,
                Amount = amount,
                CardInstanceId = sourceCardInstanceId
            });

            MinionTraitRules.OnDamageTaken(state, recipient, amount, events);
            CombatMechanicsRules.TryTriggerUnyielding(state, recipient, events);
            PassiveCardMechanicsRules.OnDamageTakenBattleWill(state, recipient, amount, events);
            V09NewMechanicsRules.AfterDamageResolveEtherealOnNextHit(state, recipient, amount, events);
            V091MechanicsRules.OnHpDamageTaken(state, recipient, amount, events);
            TalentBattleRules.OnDamageTakenV09(state, recipient, amount, events);

            if (killed)
            {
                events.Add(new BattleEvent(BattleEventKind.CharacterDied, recipient.DisplayName)
                {
                    CombatantId = recipient.Id
                });
                CombatantDeathRules.OnCharacterDied(state, recipient, events, null);

                if (recipient.Team == TeamSide.Enemy && actor != null)
                    RelicEffectRules.OnEnemyKilled(state, actor, events, null);
            }
        }

        /// <summary>All damage sources share ethereal and immortality protections.</summary>
        public static int ProtectHealthLoss(
            BattleState state, CombatantState target, int amount, List<BattleEvent> events)
        {
            if (target == null || !target.IsAlive || amount <= 0)
                return 0;
            if (StatusRules.HasStatus(target, StatusCatalog.Ethereal)
                && !TalentBattleRules.TryHandleEtherealDamage(state, target, ref amount, events))
                amount = 1;
            PassiveCardMechanicsRules.TryTriggerLastStand(state, target, ref amount, events);
            return Math.Max(0, amount);
        }

        static int ApplySurvivalEffects(
            BattleState state, CombatantState target, int amount, List<BattleEvent> events, out int blocked)
        {
            blocked = 0;
            if (amount <= 0)
                return 0;
            RelicEffectRules.TryMiracleLeafSave(state, target, events, ref amount);
            TalentBattleRules.TryMageRevive(state, target, events, ref amount);
            return TalentBattleRules.ApplyIncomingDamageTalents(state, target, amount, events, ref blocked);
        }

        /// <summary>
        /// Non-card damage (DoT, delayed effects and relic pulses). It is not an attack:
        /// no parry, thorns, outgoing attack modifiers or damage-dealt poison proc.
        /// </summary>
        public static int ApplyPeriodicDamage(
            BattleState state, CombatantState target, int damage, List<BattleEvent> events,
            string label, string statusId = "", string sourceId = "", bool ignoresBlock = true,
            BattleRng rng = null, Action<int> afterDamage = null,
            BattleEventKind eventKind = BattleEventKind.StatusTickDamage, bool isAoE = false)
        {
            if (state == null || target == null || !target.IsAlive || damage <= 0)
                return 0;
            var blocked = ignoresBlock ? 0 : Math.Min(target.Block, damage);
            target.Block -= blocked;
            var amount = ProtectHealthLoss(state, target, damage - blocked, events);
            amount = ApplySurvivalEffects(state, target, amount, events, out var extraBlocked);
            var before = target.Hp;
            target.Hp = Math.Max(0, target.Hp - amount);
            BossTraitRules.TryTriggerGhostQueenEnrage(state, target, before, events);
            events.Add(new BattleEvent(eventKind, label)
            {
                CombatantId = eventKind == BattleEventKind.StatusTickDamage ? target.Id : sourceId,
                TargetId = eventKind == BattleEventKind.StatusTickDamage ? statusId : target.Id,
                SourceCombatantId = sourceId,
                Amount = amount,
                BlockedAmount = blocked + extraBlocked,
                IsAoEWave = isAoE
            });
            afterDamage?.Invoke(amount);
            if (!target.IsAlive && CombatMechanicsRules.TryPreventDeathWithReviveBlessing(state, target, events))
                return amount;
            if (!target.IsAlive)
            {
                if (target.Team == TeamSide.Enemy && statusId == StatusCatalog.Poison
                    && !state.AchievementTelemetry.DeadEnemyIds.Contains(target.Id))
                    state.AchievementTelemetry.PoisonKilled();
                state.AchievementTelemetry.Died(state, target);
            }
            if (amount > 0)
            {
                target.HitThisTurn = true;
                MinionTraitRules.OnDamageTaken(state, target, amount, events);
                CombatMechanicsRules.TryTriggerUnyielding(state, target, events);
                PassiveCardMechanicsRules.OnDamageTakenBattleWill(state, target, amount, events);
                V09NewMechanicsRules.AfterDamageResolveEtherealOnNextHit(state, target, amount, events);
                V091MechanicsRules.OnHpDamageTaken(state, target, amount, events);
                TalentBattleRules.OnDamageTakenV09(state, target, amount, events);
            }
            if (!target.IsAlive)
            {
                events.Add(new BattleEvent(BattleEventKind.CharacterDied, target.DisplayName) { CombatantId = target.Id });
                CombatantDeathRules.OnCharacterDied(state, target, events, rng);
            }
            return amount;
        }

        /// <summary>
        /// 无敌/闪避：在扣甲与首击加甲前完全取消本次伤害。
        /// </summary>
        static bool TryNegateIncomingBeforeBlock(
            BattleState state,
            CombatantState actor,
            CombatantState recipient,
            CardType cardType,
            BattleRng rng,
            List<BattleEvent> events,
            string respondBlockerId,
            int defenderMitigated,
            bool hadDefenderArm,
            int sourceCardInstanceId,
            bool isAoEWave)
        {
            if (recipient == null)
                return false;

            string message = null;
            if (recipient.InvulnerableTurnsRemaining > 0 || recipient.InvulnerableRestOfTurn)
            {
                message = $"{recipient.DisplayName} 无敌";
            }
            else if (MinionTraitRules.TryFirstHitDodge(state, recipient, rng, events))
            {
                // TryFirstHitDodge 已写入闪避事件
                return true;
            }
            else if (rng != null
                     && RelicEffectRules.TryDodgeIncoming(
                         state, state?.Config?.RunModifiers, recipient, rng))
            {
                message = $"{recipient.DisplayName} 闪避";
            }

            if (string.IsNullOrEmpty(message))
                return false;

            events?.Add(new BattleEvent(BattleEventKind.DamageApplied, message)
            {
                CombatantId = actor?.Id,
                TargetId = recipient.Id,
                Amount = 0,
                BlockedAmount = 0,
                RespondMitigatedAmount = defenderMitigated,
                HadRespondDefense = hadDefenderArm
                    || RespondEffectExecutor.HasRespondDefenseForHit(
                        state, sourceCardInstanceId, recipient.Id),
                RespondBlockerId = respondBlockerId,
                IsSacrificeDamage = false,
                IsAoEWave = isAoEWave,
                CardType = cardType,
                CardInstanceId = sourceCardInstanceId
            });
            return true;
        }

        public static void ApplyBlock(
            CombatantState actor,
            int amount,
            System.Collections.Generic.List<BattleEvent> events,
            BattleState state = null,
            BattleRng rng = null)
        {
            if (actor == null || amount <= 0)
                return;

            if (state != null
                && actor.TalentDisableBlockGain
                && TalentBattleRules.HasTalent(state, "talent_knight_s2_lv10"))
            {
                actor.TalentIronWallPendingDamageBonus += amount;
                events.Add(new BattleEvent(BattleEventKind.IronWallConverted, $"{actor.DisplayName} 铁壁转化")
                {
                    CombatantId = actor.Id,
                    Amount = amount
                });
                return;
            }

            if (state != null)
                RelicBattleRules.RefreshDerivedStats(state, actor, state.Config?.RunModifiers);

            amount = CombatModifierRules.ApplyBlockGainModifiers(actor, amount);
            // v0.9 重甲强化：获得护甲时额外 +20%
            amount = PassiveCardMechanicsRules.ApplyHeavyArmorBlockBonus(actor, amount);
            if (amount <= 0)
                return;

            actor.Block += amount;
            events.Add(new BattleEvent(BattleEventKind.BlockGained, actor.DisplayName)
            {
                CombatantId = actor.Id,
                Amount = amount
            });

            if (state != null)
            {
                PassiveCardMechanicsRules.TryTriggerGodDescendsOnBlockGain(state, actor, amount, events, rng);
                V091MechanicsRules.OnBlockGained(state, actor, amount, events);
            }
        }

        public static void ApplyHeal(
            BattleState state,
            CombatantState actor,
            int amount,
            System.Collections.Generic.List<BattleEvent> events,
            CombatantState healer = null,
            bool isLifesteal = false)
        {
            if (actor == null || !actor.IsAlive || amount <= 0)
                return;

            if (state != null && !state.ActiveHealingRecipients.Add(actor.Id))
                return;
            try
            {
                ApplyHealCore(state, actor, amount, events, healer, isLifesteal);
            }
            finally
            {
                state?.ActiveHealingRecipients.Remove(actor.Id);
            }
        }

        static void ApplyHealCore(
            BattleState state, CombatantState actor, int amount, List<BattleEvent> events,
            CombatantState healer, bool isLifesteal)
        {

            var mods = state?.Config?.RunModifiers;
            var boosted = RelicBattleRules.ApplyHealBonus(mods, healer ?? actor, amount);
            var before = actor.Hp;
            actor.Hp = Math.Min(actor.MaxHp, actor.Hp + boosted);
            var healed = actor.Hp - before;
            var overflow = boosted - healed;
            if (healed <= 0 && overflow <= 0)
                return;

            if (healed > 0)
            {
                actor.HealedThisTurn = true;
                events.Add(new BattleEvent(BattleEventKind.HealApplied, actor.DisplayName)
                {
                    CombatantId = actor.Id,
                    Amount = healed,
                    IsLifesteal = isLifesteal
                });
                // v0.9 分血仪式：恶魔回复HP时治疗其他我方30%
                PassiveCardMechanicsRules.TryTriggerBloodSharingOnHeal(state, actor, healed, events);
                V091MechanicsRules.OnHealApplied(state, actor, healed, events, healer);
                BerserkerRules.Healed(state, actor, healer, healed, events);
            }

            if (overflow > 0)
            {
                if (isLifesteal
                    && actor.CharacterDefinitionId == TalentBattleRules.RangerId
                    && TalentBattleRules.HasTalent(state, "talent_ranger_s2_lv2"))
                {
                    ApplyBlock(actor, overflow, events, state);
                }
                else if (healer?.CharacterDefinitionId == TalentBattleRules.MageId
                         && TalentBattleRules.HasTalent(state, "talent_mage_s1_lv8"))
                {
                    ApplyBlock(actor, overflow, events, state);
                }
            }

            if (mods != null && mods.HealGrantsBlock > 0 && healed > 0)
                ApplyBlock(actor, mods.HealGrantsBlock, events);
        }

        public static void ApplyRevive(
            BattleState state,
            CombatantState actor,
            int amount,
            System.Collections.Generic.List<BattleEvent> events,
            CombatantState healer = null)
        {
            if (actor == null || actor.IsAlive)
                return;

            var mods = state?.Config?.RunModifiers;
            var boosted = RelicBattleRules.ApplyHealBonus(mods, healer ?? actor, amount);
            var restored = Math.Max(1, Math.Min(actor.MaxHp, boosted));
            actor.Hp = restored;

            CombatantDeathRules.RestoreUsableCards(state, actor);
            RelicBattleRules.RefreshDerivedStats(state, actor, mods);

            events.Add(new BattleEvent(BattleEventKind.CharacterRevived, actor.DisplayName)
            {
                CombatantId = actor.Id,
                Amount = restored
            });

            if (mods != null && mods.HealGrantsBlock > 0)
                ApplyBlock(actor, mods.HealGrantsBlock, events);
        }
    }
}
