using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Grimhand.Core;
using NUnit.Framework;

namespace Grimhand.Battle.Tests
{
    public class TextTranslatorTests
    {
        static string Table => File.ReadAllText("Assets/_Project/Resources/Localization/en.txt");

        [Test]
        public void EveryEntryKeepsItsPlaceholdersAndHasNoChinese()
        {
            foreach (var line in Table.Split('\n').Where(x => x.Length > 0 && x[0] != '#'))
            {
                var parts = line.TrimEnd('\r').Split('\t');
                Assert.AreEqual(2, parts.Length, line);
                Assert.IsFalse(Regex.IsMatch(parts[1], "[\u4e00-\u9fff]"), line);
                var holes = Regex.Matches(parts[0], @"\{\d*\}").Count;
                foreach (Match hole in Regex.Matches(parts[1], @"\{(\d+)\}"))
                    Assert.Less(int.Parse(hole.Groups[1].Value), holes, line);
                Assert.LessOrEqual(Regex.Matches(parts[1], @"\{\}").Count, holes, line);
            }
        }

        [TestCase("【前/中】造成 12 点伤害", "[Front/Mid] Deal 12 damage")]
        [TestCase("自身获得 22% 增伤（2 回合）", "Gain 22% DMG Up (2 turns)")]
        [TestCase("获得20%增伤（3回合）", "Gain 20% DMG Up (3 turns)")]
        [TestCase("哥布林1→战士", "Goblin 1 → Warrior")]
        [TestCase("[污] 撕咬", "[Tainted] Bite")]
        public void DynamicTextIsTranslated(string source, string expected) =>
            Assert.AreEqual(expected, new TextTranslator(Table).Translate(source));
    }
}
