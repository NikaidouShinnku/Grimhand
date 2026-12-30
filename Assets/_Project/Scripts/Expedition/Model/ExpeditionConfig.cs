using System.Collections.Generic;
using Grimhand.Battle.Model;

namespace Grimhand.Expedition.Model
{
    public sealed class ExpeditionConfig
    {
        public int RunSeed { get; set; } = 42;
        public int ChapterLayerCount { get; set; } = 20;
        public int TargetBattleCount { get; set; } = 19;
        /// <summary>远征起始层（1=洞穴，16=地牢，31=海渊）。</summary>
        public int MapStartLayer { get; set; } = 1;
        public int RoutesPerVictory { get; set; } = 3;

        public int GoldMinPerVictory { get; set; } = 15;

        public int GoldMaxPerVictory { get; set; } = 25;

        public int XpPerVictory { get; set; } = 16;

        public int RelicDropChancePercent { get; set; } = 25;
        public int CardDropChancePercent { get; set; } = 25;

        public int TreasureGoldMin { get; set; } = 20;
        public int TreasureGoldMax { get; set; } = 35;
        public int TreasureRelicChancePercent { get; set; } = 66;
        public int TreasureCardChancePercent { get; set; } = 33;
        public int TreasureConsumableChancePercent { get; set; } = 33;

        public int CombatRouteWeight { get; set; } = 55;
        public int TreasureRouteWeight { get; set; } = 45;

        public List<BattleConfig> CombatEncounters { get; } = new();
        public List<BattleConfig> BossEncounters { get; } = new();
        public List<CardTemplate> PlayerCardCatalog { get; } = new();
        public List<CombatantConfig> MonsterTemplates { get; } = new();
    }
}
