using System.Collections.Generic;
using Grimhand.Battle.Model;
using Grimhand.Battle.Rules;
using Grimhand.Core;
using Grimhand.Expedition.Model;

namespace Grimhand.Expedition
{
    /// <summary>
    /// 深渊契约：打通全程后逐级解锁的额外难度，每一级多一条规则，前面的规则继续生效。
    /// </summary>
    public static class DifficultyRules
    {
        public const int MaxLevel = 10;

        public const int VariantEverywhere = 1;
        public const int EliteAmbush = 2;
        public const int StartingCurse = 3;
        public const int MapFog = 4;
        public const int EliteVariants = 5;
        public const int BrokenAltars = 6;
        public const int BossSecondWind = 7;
        public const int HiddenIntents = 8;
        public const int LastingWounds = 9;
        public const int ReturningBoss = 10;

        public const int GoldBonusPercentPerLevel = 10;
        public const int EliteGoldPercent = 150;
        public const int FogVisibleLayers = 2;
        public const int AltarServiceLimit = 2;
        public const int WoundPercent = 10;
        public const int ReturningBossLayer = 38;

        public readonly struct Entry
        {
            public Entry(string title, string description)
            {
                Title = title;
                Description = description;
            }

            public string Title { get; }
            public string Description { get; }
        }

        static readonly Entry[] Entries =
        {
            new("异色遍野", "从第 2 层起，每场普通战斗至少有一只变种怪物。"),
            new("伏击", "精英战的第一回合，敌人速度 +3。"),
            new("旧日诅咒", "出发时，牌库里混入一张「混沌之触」。"),
            new("浓雾", "地图只显示前方两层的关卡类型，首领除外。"),
            new("精锐异变", "精英战必定出现变种，胜利金币增加一半。"),
            new("残破祭坛", "每座祭坛只能使用两种服务。"),
            new("首领余烬", "首领生命首次低于一半时，清除减益并获得护甲。"),
            new("诡诈", "敌人每回合多隐藏一个意图。"),
            new("旧伤", "英雄每次倒下，本次远征的最大生命减少 10%。"),
            new("宿敌", "海渊第 38 层，一名旧日首领拦在路上。")
        };

        public static IReadOnlyList<Entry> All => Entries;

        public static bool Has(int difficulty, int rule) => difficulty >= rule;

        public static int Clamp(int level) => System.Math.Max(0, System.Math.Min(MaxLevel, level));

        public static int ResolveSelected(CampMetaState meta) =>
            meta == null ? 0 : System.Math.Min(Clamp(meta.DifficultySelected), Clamp(meta.DifficultyUnlocked));

        /// <summary>带回营地的金币，按难度加成。</summary>
        public static int ScaleCarriedGold(int gold, int difficulty) =>
            gold * (100 + GoldBonusPercentPerLevel * Clamp(difficulty)) / 100;

        /// <summary>打通当前最高等级（击败终点首领）后解锁下一级；中途撤离不算。</summary>
        public static void RecordClear(ExpeditionRunState run, CampMetaState meta)
        {
            if (run == null
                || meta == null
                || run.IsTutorialRun
                || run.IsTrainingGround
                || run.MapStartLayer > 1
                || !run.LastBattleWasBoss
                || run.LastBattleFloor < ExpeditionRegionRules.AbyssBossLayer
                || run.Difficulty < meta.DifficultyUnlocked
                || meta.DifficultyUnlocked >= MaxLevel)
                return;

            meta.DifficultyUnlocked = Clamp(meta.DifficultyUnlocked) + 1;
            meta.DifficultySelected = meta.DifficultyUnlocked;
            run.NewlyUnlockedDifficulty = meta.DifficultyUnlocked;
        }

        public static void ApplyToBattle(BattleConfig config, int difficulty, bool isElite, bool isBoss)
        {
            if (config == null || difficulty <= 0)
                return;

            config.ExtraHiddenIntents = Has(difficulty, HiddenIntents);
            foreach (var combatant in config.Combatants)
            {
                if (combatant.Team != TeamSide.Enemy)
                    continue;

                if (isElite && Has(difficulty, EliteAmbush))
                    combatant.Traits.Add(DifficultyTraitRules.Ambush);
                if (isBoss && Has(difficulty, BossSecondWind))
                    combatant.Traits.Add(DifficultyTraitRules.SecondWind);
            }
        }

        /// <summary>残破祭坛：每座祭坛只能动用有限种服务，用过的种类可以继续用。</summary>
        public static bool CanUseAltarService(ExpeditionRunState run, AltarService service)
        {
            if (run?.CardAltar == null)
                return false;

            return !Has(run.Difficulty, BrokenAltars)
                || (run.CardAltar.UsedServices & service) != 0
                || RemainingAltarServices(run) > 0;
        }

        /// <summary>还能动用几种新服务；没有限制时返回 -1。</summary>
        public static int RemainingAltarServices(ExpeditionRunState run)
        {
            if (run?.CardAltar == null || !Has(run.Difficulty, BrokenAltars))
                return -1;

            var used = 0;
            for (var bits = (int)run.CardAltar.UsedServices; bits != 0; bits &= bits - 1)
                used++;
            return System.Math.Max(0, AltarServiceLimit - used);
        }

        public static void MarkAltarService(ExpeditionRunState run, AltarService service)
        {
            if (run?.CardAltar != null)
                run.CardAltar.UsedServices |= service;
        }

        /// <summary>旧伤：在战后唤醒倒下的英雄之前调用。</summary>
        public static void ApplyWounds(ExpeditionRunState run)
        {
            if (run == null || !Has(run.Difficulty, LastingWounds))
                return;

            foreach (var member in run.Party)
            {
                if (member != null && member.Hp <= 0 && member.MaxHp > 0)
                    member.MaxHpPenalty += System.Math.Max(1, member.MaxHp * WoundPercent / 100);
            }
        }
    }
}
