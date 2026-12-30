using System.Collections.Generic;
using Grimhand.Battle.Model;

namespace Grimhand.Battle.Model
{
    public sealed class CardInstanceState
    {
        public int InstanceId { get; set; }
        /// <summary>Planning-only second play. Zero for real cards; never enters any deck pile.</summary>
        public int SpectralRepeatSourceId { get; set; }
        public string DefinitionId { get; set; } = "";
        public string OwnerCharacterId { get; set; } = "";
        public int Cost { get; set; }
        /// <summary>印刷/创建时费用，用于 UI 费用变色对比。</summary>
        public int BaseCost { get; set; }
        public CardType CardType { get; set; }
        /// <summary>出牌怪物的变种，只用于显示。</summary>
        public Grimhand.Battle.Rules.MonsterVariant OwnerVariant { get; set; }
        public bool IsUsable { get; set; } = true;
        /// <summary>Only death pollution is removed by revival; other locks remain intact.</summary>
        public bool DisabledByDeath { get; set; }
        /// <summary>Original cost before a discount that lasts until this card leaves the hand.</summary>
        public int? CostBeforeHandDiscount { get; set; }
        /// <summary>绑定到具体战斗单位（同 charId 多名召唤物时区分归属）。</summary>
        public string OwnerCombatantId { get; set; } = "";
        /// <summary>回合开始注入的手牌，不占抽牌上限；回合末移除。</summary>
        public bool IsBonusHandCard { get; set; }
        /// <summary>
        /// 额外手牌获得时所在回合号。&gt;0 时：获得当回合结束不清除（封印武装等同回合入手），
        /// 下一回合结束仍未打出则清除。0 表示按普通 IsBonusHandCard 于当回合末清除。
        /// </summary>
        public int BonusHandGrantedTurn { get; set; }
        /// <summary>已废弃：请使用 Keywords 中的 inherit。保留字段仅为序列化兼容。</summary>
        public bool RetainInHandOverTurnEnd { get; set; }
        public string DisplayName { get; set; } = "";
        /// <summary>祭坛/事件升级次数，用于卡名显示 +N。</summary>
        public int UpgradeLevel { get; set; }
        public List<string> Keywords { get; } = new();
        public List<EffectActionSpec> Actions { get; } = new();
    }
}
