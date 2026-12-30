using System.Collections.Generic;
using Grimhand.Battle.Model;
using Grimhand.Battle.Rules;
using Grimhand.Core;

namespace Grimhand.Expedition
{
    /// <summary>
    /// 决定一场战斗里谁是变种。只看本场战斗种子，读档重进结果不变。
    /// 优先挑重复出现的怪物，避免三只一模一样站成一排。
    /// </summary>
    public static class MonsterVariantAssigner
    {
        public const int FirstLayer = 2;
        const int SeedSalt = 0x5A71C0DE;

        /// <summary>原色相近、换了颜色也看不出来的搭配不使用。</summary>
        static readonly Dictionary<string, MonsterVariant[]> Excluded = new()
        {
            ["char_goblin"] = new[] { MonsterVariant.Venom },
            ["char_slime"] = new[] { MonsterVariant.Frost },
            ["char_skeleton"] = new[] { MonsterVariant.Stone, MonsterVariant.Frost },
            ["char_skeleton_elite"] = new[] { MonsterVariant.Stone, MonsterVariant.Frost },
            ["char_wraith"] = new[] { MonsterVariant.Stone, MonsterVariant.Frost },
            ["char_wraith_elite"] = new[] { MonsterVariant.Stone, MonsterVariant.Frost },
            ["char_ogre"] = new[] { MonsterVariant.Venom },
            ["char_rat"] = new[] { MonsterVariant.Gold },
            ["char_chain_wraith"] = new[] { MonsterVariant.Stone, MonsterVariant.Frost },
            ["char_gargoyle"] = new[] { MonsterVariant.Stone },
            ["char_spider_lady"] = new[] { MonsterVariant.Stone },
            ["char_stone_golem"] = new[] { MonsterVariant.Stone },
            ["char_seahorse_guard"] = new[] { MonsterVariant.Frost },
            ["char_jellyfish_caster"] = new[] { MonsterVariant.Frost },
            ["char_mermaid_warrior"] = new[] { MonsterVariant.Frost },
            ["char_abyss_creature"] = new[] { MonsterVariant.Stone },
            ["char_corrupted_crab"] = new[] { MonsterVariant.Shadow },
            ["char_phantom_captain"] = new[] { MonsterVariant.Frost }
        };

        public static void Apply(BattleConfig config, int layer, bool isElite, int seed, int difficulty)
        {
            if (config == null || layer < FirstLayer)
                return;

            var enemies = new List<CombatantConfig>();
            foreach (var combatant in config.Combatants)
            {
                if (combatant.Team == TeamSide.Enemy)
                    enemies.Add(combatant);
            }

            var rng = new BattleRng(seed ^ SeedSalt);
            var count = System.Math.Min(RollCount(layer, isElite, difficulty, rng), enemies.Count);
            var usedKinds = new HashSet<MonsterVariant>();
            var candidates = OrderCandidates(enemies, rng);
            for (var i = 0; i < count; i++)
            {
                var kind = PickKind(candidates[i], enemies.Count, usedKinds, rng);
                if (kind == MonsterVariant.None)
                    continue;

                usedKinds.Add(kind);
                Turn(candidates[i], kind);
            }
        }

        public static void Turn(CombatantConfig enemy, MonsterVariant kind)
        {
            enemy.Traits.Add(MonsterVariantCatalog.TraitIdOf(kind));
            enemy.DisplayName = MonsterVariantCatalog.PrefixOf(kind) + enemy.DisplayName;
            enemy.MaxHp = System.Math.Max(
                1, (int)System.Math.Round(enemy.MaxHp * MonsterVariantCatalog.HpPercentOf(kind) / 100f));
            if (enemy.StartHp.HasValue)
                enemy.StartHp = enemy.MaxHp;
        }

        static int RollCount(int layer, bool isElite, int difficulty, BattleRng rng)
        {
            var roll = rng.NextInt(0, 100);
            if (isElite)
            {
                if (DifficultyRules.Has(difficulty, DifficultyRules.EliteVariants))
                    return roll < 30 ? 2 : 1;
                return roll < 45 ? 1 : 0;
            }

            var chapter = ExpeditionRegionRules.ChapterOf(layer);
            var one = chapter == 1 ? layer < 6 ? 45 : 65 : 75;
            var two = chapter == 1 ? 0 : chapter == 2 ? 20 : 30;
            var count = roll < two ? 2 : roll < one ? 1 : 0;
            return DifficultyRules.Has(difficulty, DifficultyRules.VariantEverywhere)
                ? System.Math.Max(1, count)
                : count;
        }

        static List<CombatantConfig> OrderCandidates(List<CombatantConfig> enemies, BattleRng rng)
        {
            var duplicates = new List<CombatantConfig>();
            var others = new List<CombatantConfig>();
            foreach (var enemy in enemies)
            {
                var same = 0;
                foreach (var other in enemies)
                {
                    if (other.CharacterDefinitionId == enemy.CharacterDefinitionId)
                        same++;
                }

                (same > 1 ? duplicates : others).Add(enemy);
            }

            Shuffle(duplicates, rng);
            Shuffle(others, rng);
            duplicates.AddRange(others);
            return duplicates;
        }

        static MonsterVariant PickKind(
            CombatantConfig enemy, int enemyCount, HashSet<MonsterVariant> used, BattleRng rng)
        {
            Excluded.TryGetValue(enemy.CharacterDefinitionId ?? "", out var excluded);
            var pool = new List<MonsterVariant>();
            for (var kind = MonsterVariant.Flame; kind <= MonsterVariant.Shadow; kind++)
            {
                // 单独一只怪永远是“最后一只”，暗影对它没有取舍
                if (used.Contains(kind) || kind == MonsterVariant.Shadow && enemyCount < 2
                    || excluded != null && System.Array.IndexOf(excluded, kind) >= 0)
                    continue;

                pool.Add(kind);
            }

            return pool.Count == 0 ? MonsterVariant.None : pool[rng.NextIndex(pool.Count)];
        }

        static void Shuffle(List<CombatantConfig> list, BattleRng rng)
        {
            for (var i = list.Count - 1; i > 0; i--)
            {
                var j = rng.NextIndex(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
