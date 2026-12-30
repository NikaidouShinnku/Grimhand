using Grimhand.Battle.Model;
using Grimhand.Expedition;
using NUnit.Framework;

namespace Grimhand.Battle.Tests
{
    public class EnemyFloorScalingTests
    {
        [Test]
        public void Floor1_AppliesOnlyFirstChapterPercent()
        {
            var cc = BuildEnemy(20, 10);

            EnemyFloorScaling.Apply(cc, 1, null);

            Assert.AreEqual(Percent(20, EnemyFloorScaling.ChapterHpPercent[0]), cc.MaxHp);
            Assert.AreEqual(0, cc.BaseAttack);
            Assert.AreEqual(Percent(10, EnemyFloorScaling.ChapterDamagePercent[0]), cc.DeckTemplates[0].Actions[0].Value);
        }

        [Test]
        public void Floor5_ScalesHpAndCardValues()
        {
            var cc = BuildEnemy(20, 10);

            EnemyFloorScaling.Apply(cc, 5, null);

            var threat = ExpeditionRegionRules.ToThreatFloor(5);
            Assert.AreEqual(
                Percent(20 + EnemyFloorScaling.HpBonusPerFloor * (threat - 1), EnemyFloorScaling.ChapterHpPercent[0]),
                cc.MaxHp);
            Assert.AreEqual(0, cc.BaseAttack);
            Assert.AreEqual(
                Percent(10 + threat / EnemyFloorScaling.DamageBonusEveryFloors, EnemyFloorScaling.ChapterDamagePercent[0]),
                cc.DeckTemplates[0].Actions[0].Value);
            Assert.IsFalse(cc.DeckTemplates[0].Actions[0].ScaleWithAttack);
        }

        [Test]
        public void EveryFloorIsAtLeastAsStrongAsTheOneBeforeInsideAChapter()
        {
            for (var floor = 2; floor <= ExpeditionRegionRules.FullLayerCount; floor++)
            {
                if (ExpeditionRegionRules.ChapterOf(floor) != ExpeditionRegionRules.ChapterOf(floor - 1))
                    continue;

                var previous = BuildEnemy(50, 10);
                var current = BuildEnemy(50, 10);
                EnemyFloorScaling.Apply(previous, floor - 1, null);
                EnemyFloorScaling.Apply(current, floor, null);
                Assert.GreaterOrEqual(current.MaxHp, previous.MaxHp, $"floor {floor}");
            }
        }

        static int Percent(float value, int percent) => (int)System.Math.Round(value * percent / 100f);

        static CombatantConfig BuildEnemy(int hp, int damage)
        {
            var cc = new CombatantConfig
            {
                Team = TeamSide.Enemy,
                MaxHp = hp,
                BaseAttack = 0,
                BaseDefense = 0
            };
            cc.DeckTemplates.Add(new CardTemplate
            {
                Actions =
                {
                    new EffectActionSpec
                    {
                        Type = EffectActionType.DealDamage,
                        Value = damage,
                        ScaleWithAttack = false
                    }
                }
            });
            return cc;
        }
    }
}
