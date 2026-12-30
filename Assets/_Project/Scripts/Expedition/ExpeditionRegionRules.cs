namespace Grimhand.Expedition
{
    /// <summary>三章结构：洞穴 1-15、地牢 16-30、海渊 31-45，每章最后一层是 Boss。</summary>
    public static class ExpeditionRegionRules
    {
        public const int LayersPerChapter = 15;
        public const int ChapterCount = 3;
        public const int CaveLayerCount = LayersPerChapter;
        public const int DungeonLayerCount = LayersPerChapter * 2;
        public const int FullLayerCount = LayersPerChapter * 3;
        public const int DungeonStartLayer = CaveLayerCount + 1;
        public const int AbyssStartLayer = DungeonLayerCount + 1;
        public const int CaveBossLayer = CaveLayerCount;
        public const int DungeonBossLayer = DungeonLayerCount;
        public const int AbyssBossLayer = FullLayerCount;

        /// <summary>v0.11 及更早的存档使用 60 层长图。</summary>
        public const int LegacyFullLayerCount = 60;

        /// <summary>洞窟/地牢/海渊关底：这些层必须是唯一可选的 Boss 房。</summary>
        public static bool IsMandatoryBossLayer(int layerNumber) =>
            layerNumber is CaveBossLayer or DungeonBossLayer or AbyssBossLayer;

        public static bool IsAbyssLayer(int layerNumber) => layerNumber >= AbyssStartLayer;

        public static bool IsDungeonLayer(int layerNumber) =>
            layerNumber >= DungeonStartLayer && layerNumber < AbyssStartLayer;

        public static bool IsBossTestStartLayer(int mapStartLayer) =>
            mapStartLayer is CaveBossLayer or DungeonBossLayer or AbyssBossLayer;

        /// <summary>第几章（1-3）。</summary>
        public static int ChapterOf(int layerNumber) =>
            layerNumber >= AbyssStartLayer ? 3 : layerNumber >= DungeonStartLayer ? 2 : 1;

        /// <summary>章内第几层（1-15）。</summary>
        public static int LayerInChapter(int layerNumber) =>
            layerNumber <= 0 ? 0 : (layerNumber - 1) % LayersPerChapter + 1;

        public static int ChapterStartLayer(int chapter) =>
            chapter >= 3 ? AbyssStartLayer : chapter == 2 ? DungeonStartLayer : 1;

        public static string ChapterName(int chapter) =>
            chapter switch { 3 => "海渊", 2 => "地牢", _ => "洞穴" };

        /// <summary>
        /// 层数 → 强度刻度（1-60）。怪物成长、怪物组合与掉落仍按原 60 层曲线配置，
        /// 缩短地图后每层对应 4/3 格强度，保证章首章尾强度不变。
        /// </summary>
        public static int ToThreatFloor(int layerNumber) =>
            layerNumber <= 1 ? 1 : (layerNumber * 8 + 3) / 6;

        public static void ApplyMapStartLayer(Grimhand.Expedition.Model.ExpeditionConfig config, int mapStartLayer)
        {
            if (config == null)
                return;

            config.ChapterLayerCount = FullLayerCount;
            config.TargetBattleCount = FullLayerCount - 1;

            config.MapStartLayer = mapStartLayer switch
            {
                CaveBossLayer => CaveBossLayer,
                DungeonBossLayer => DungeonBossLayer,
                AbyssBossLayer => AbyssBossLayer,
                >= AbyssStartLayer => AbyssStartLayer,
                >= DungeonStartLayer => DungeonStartLayer,
                _ => 1
            };
        }
    }
}
