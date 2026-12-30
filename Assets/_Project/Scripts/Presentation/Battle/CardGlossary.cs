using System.Collections.Generic;
using System.Text.RegularExpressions;
using Grimhand.Battle.Model;
using Grimhand.Battle.Rules;

namespace Grimhand.Presentation.Battle
{
    /// <summary>从牌面文字和关键词里找出需要解释的词条。所有显示卡牌的界面共用。</summary>
    public static class CardGlossary
    {
        public readonly struct Entry
        {
            public Entry(string title, string body)
            {
                Title = title;
                Body = body;
            }

            public string Title { get; }
            public string Body { get; }
        }

        const int MaxEntries = 5;
        static readonly Regex RichTag = new("<[^>]+>", RegexOptions.Compiled);
        static readonly Regex Bracket = new("【([^】]+)】", RegexOptions.Compiled);
        static readonly Regex Amount = new(@"[0-9%]+.*$", RegexOptions.Compiled);

        /// <summary>牌面词 → 规则词条编号；长词在前，避免“突击易伤”先被“易伤”吃掉。</summary>
        static readonly (string Word, string KeywordId)[] StatusWords =
        {
            ("中毒", "poison"), ("灼烧", "burn"), ("易伤", "vulnerable"), ("虚弱", "weaken"),
            ("破损", "armor_down"), ("减速", "slow"), ("增伤", "damage_up"), ("减伤", "damage_reduction"),
            ("强固", "armor_up"), ("虚化", "ethereal"), ("烙印", "brand")
        };

        static readonly (string Word, string Body)[] ExtraWords =
        {
            ("狂怒", "裂斧的专属资源，上限4点；从第2回合起，每回合开始时流失1点"),
            ("缠绕", "每回合开始时受到伤害，期间可能无法出牌"),
            ("加速", "每层使角色增加1点SPD"),
            ("涨潮", "每层提供15%减伤和10%增伤；层数叠满后全部消耗并转为退潮"),
            ("闪避", "按概率完全躲开一次攻击"),
            ("真实伤害", "无视护甲、减伤和易伤，直接扣除生命"),
            ("复活", "HP归零时恢复25%HP，每场限1次")
        };

        static readonly Dictionary<string, string> BracketKeywords = new()
        {
            ["消耗"] = "exhaust", ["AOE"] = "aoe", ["快速启动"] = "quick_start", ["应对攻击"] = "parry",
            ["应对状态"] = "respond_status", ["应对防御"] = "respond_defense", ["献祭"] = "sacrifice",
            ["继承"] = "inherit", ["先手"] = "order_opener", ["压轴"] = "order_finisher", ["接力"] = "order_relay",
            ["截击"] = "order_intercept", ["死斗"] = "berserker_duel", ["再战"] = "berserker_repeat",
            ["衍生"] = "token", ["虚化"] = "ethereal", ["烙印"] = "brand"
        };

        public static List<Entry> Collect(CardInstanceState card, string description)
        {
            var found = new List<(int Position, Entry Entry)>();
            var seen = new HashSet<string>();
            var text = RichTag.Replace(description ?? "", "");

            foreach (Match match in Bracket.Matches(text))
            {
                var word = Amount.Replace(match.Groups[1].Value, "");
                if (BracketKeywords.TryGetValue(word, out var id))
                    Add(found, seen, id, match.Index);
            }

            if (card?.Keywords != null)
            {
                foreach (var id in card.Keywords)
                    Add(found, seen, id, -1);
            }

            foreach (var (word, id) in StatusWords)
            {
                var at = text.IndexOf(word, System.StringComparison.Ordinal);
                if (at >= 0)
                    Add(found, seen, id, at);
            }

            foreach (var (word, body) in ExtraWords)
            {
                var at = text.IndexOf(word, System.StringComparison.Ordinal);
                if (at >= 0 && seen.Add(word))
                    found.Add((at, new Entry(word, body)));
            }

            found.Sort((a, b) => a.Position.CompareTo(b.Position));
            var result = new List<Entry>();
            for (var i = 0; i < found.Count && i < MaxEntries; i++)
                result.Add(found[i].Entry);
            return result;
        }

        static void Add(List<(int, Entry)> found, HashSet<string> seen, string keywordId, int position)
        {
            if (!KeywordCatalog.TryGet(keywordId, out var keyword) || !seen.Add(keyword.DisplayName))
                return;

            var title = keyword.DisplayName;
            var times = title.IndexOf('×');
            found.Add((position, new Entry(times > 0 ? title.Substring(0, times) : title, keyword.Description)));
        }
    }
}
