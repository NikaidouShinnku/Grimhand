using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Grimhand.Core
{
    /// <summary>
    /// 中文 → 目标语言的界面文本翻译。规则与数据一律使用中文原文，只在显示前翻译。
    /// 词表每行「中文⇥译文」：{} 为可变片段（译文可用 {0}{1} 调整次序），数字按数值自动对应，
    /// 因此同一条描述升级后数值变化也能匹配。
    /// </summary>
    public sealed class TextTranslator
    {
        const string NumberPattern = @"<color=[^>]*>\d+(?:\.\d+)?%?</color>|\d+(?:\.\d+)?";
        static readonly Regex Number = new(NumberPattern, RegexOptions.Compiled);
        static readonly Regex Tag = new(@"(<[^>]+>)", RegexOptions.Compiled);
        static readonly Regex Hole = new(@"\{(\d*)\}", RegexOptions.Compiled);
        static readonly Regex PluralOne = new(
            @"(?<![\d.])1 (turns|cards|stacks|layers|times|heroes|enemies|victories)\b", RegexOptions.Compiled);
        static readonly Regex PluralMany = new(
            @"(?<![\d.])((?!1\b)\d+) (turn|card|stack|layer|time|hero|enemy)\b", RegexOptions.Compiled);
        static readonly Regex TrailingLevel = new(@"^(.*?)\s*([+＋]?\d+)$", RegexOptions.Compiled);

        static readonly Regex MidSentenceVerb = new(
            @"(?<=[a-z)\]] and |, )(Gain|Deal|Apply|Restore|Clear|Draw)\b", RegexOptions.Compiled);

        /// <summary>按层级拆句：先句号、再逗号、再标点括号。右侧为译文里的写法。</summary>
        static readonly (string Source, string Target)[][] Separators =
        {
            new[] { ("。", ". "), ("；", "; "), ("！", "! "), ("？", "? ") },
            new[] { ("，", ", ") },
            new[] { ("：", ": "), (": ", ": "), (" · ", " · "), (" — ", " — "), ("·", " · "), ("|", "|") },
            new[] { ("（", " ("), ("）", ") "), ("(", "("), (")", ")") },
            new[] { ("【", "["), ("】", "] "), ("「", "\""), ("」", "\" "), ("[", "["), ("]", "]") },
            new[] { ("、", ", "), ("→", " → "), ("↔", " ↔ "), ("＋", " + "), (" + ", " + "), ("/", "/") },
            new[] { (" ", " "), ("　", "  "), ("×", " ×") }
        };

        sealed class Template
        {
            public Regex Pattern;
            public string Anchor;
            public string Output;
            public int Weight;
            public bool Bracketed;
        }

        readonly Dictionary<string, (string Output, bool Direct)> _exact = new();
        readonly Dictionary<string, string> _phrases = new();
        readonly List<string> _phrasesByLength = new();
        readonly List<Template> _templates = new();
        readonly Dictionary<string, string> _cache = new();

        /// <summary>没能完整翻译的原文，供开发时补词表。</summary>
        public HashSet<string> Missing { get; } = new();

        public int EntryCount => _exact.Count + _templates.Count;

        public TextTranslator(string table)
        {
            foreach (var rawLine in (table ?? "").Split('\n'))
            {
                var line = rawLine.TrimEnd('\r');
                var tab = line.IndexOf('\t');
                if (tab <= 0 || line[0] == '#')
                    continue;

                AddEntry(line.Substring(0, tab), line.Substring(tab + 1));
            }

            _phrasesByLength.AddRange(_phrases.Keys);
            _phrasesByLength.Sort((a, b) => b.Length - a.Length);
            _templates.Sort((a, b) => b.Weight - a.Weight);
        }

        public static bool ContainsSource(string text)
        {
            if (string.IsNullOrEmpty(text))
                return false;

            foreach (var c in text)
            {
                if (c is >= '\u4e00' and <= '\u9fff' or '【' or '】' or '（' or '）' or '，' or '。' or '「' or '」' or '：' or '；')
                    return true;
            }

            return false;
        }

        static bool ContainsHan(string text)
        {
            foreach (var c in text)
            {
                if (c is >= '\u4e00' and <= '\u9fff')
                    return true;
            }

            return false;
        }

        public string Translate(string source)
        {
            if (!ContainsSource(source))
                return source;

            if (_cache.TryGetValue(source, out var cached))
                return cached;

            if (_cache.Count > 6000)
                _cache.Clear();

            var lines = source.Split('\n');
            for (var i = 0; i < lines.Length; i++)
                lines[i] = TranslateLine(lines[i]);
            var result = string.Join("\n", lines);
            if (ContainsHan(result))
                Missing.Add(source);

            _cache[source] = result;
            return result;
        }

        string TranslateLine(string line)
        {
            if (!ContainsSource(line))
                return line;

            var start = 0;
            while (start < line.Length && char.IsWhiteSpace(line[start]))
                start++;
            var end = line.Length;
            while (end > start && (char.IsWhiteSpace(line[end - 1]) || line[end - 1] is '○' or '●' or '★' or '☆'))
                end--;

            var text = Polish(TranslateSegment(line.Substring(start, end - start), 0));
            return line.Substring(0, start) + text + line.Substring(end);
        }

        static string Polish(string text)
        {
            text = PluralOne.Replace(text, match => match.Groups[1].Value switch
            {
                "heroes" => "1 hero",
                "enemies" => "1 enemy",
                "victories" => "1 victory",
                _ => "1 " + match.Groups[1].Value.Substring(0, match.Groups[1].Value.Length - 1)
            });
            text = PluralMany.Replace(text, match => match.Groups[1].Value + " " + (match.Groups[2].Value switch
            {
                "hero" => "heroes",
                "enemy" => "enemies",
                _ => match.Groups[2].Value + "s"
            }));
            text = MidSentenceVerb.Replace(text, match => match.Value.ToLowerInvariant());
            var builder = new StringBuilder(text.Length);
            foreach (var c in text)
            {
                if (c == ' ' && (builder.Length == 0 || builder[^1] is ' ' or '(' or '['))
                    continue;
                if (builder.Length > 0 && builder[^1] == ' ' && c is ',' or '.' or ';' or ':' or ')' or ']' or '%')
                {
                    if (builder.Length > 0 && builder[^1] == ' ')
                        builder.Length--;
                }

                builder.Append(c);
            }

            return builder.ToString().TrimEnd();
        }

        string TranslateSegment(string text, int tier)
        {
            if (!ContainsSource(text))
                return text;

            var trimmed = text.Trim();
            if (trimmed.Length != text.Length)
            {
                var lead = text.Length - text.TrimStart().Length;
                var tail = text.Length - text.TrimEnd().Length;
                return text.Substring(0, lead) + TranslateSegment(trimmed, tier) + text.Substring(text.Length - tail);
            }

            if (TryExact(text, out var result))
                return result;

            var bracketed = text[0] == '【' && text.IndexOf('】') is > 0 and var close && close < text.Length - 1;
            if (TryTemplate(text, bracketed, out result))
                return result;

            if (bracketed)
            {
                var prefix = text.IndexOf('】') + 1;
                return TranslateSegment(text.Substring(0, prefix), tier) + " "
                       + TranslateSegment(text.Substring(prefix), tier);
            }

            if (text.IndexOf('<') >= 0)
            {
                var parts = Tag.Split(text);
                if (parts.Length > 1)
                {
                    var tagged = new StringBuilder();
                    foreach (var part in parts)
                        tagged.Append(part.StartsWith("<") ? part : TranslateSegment(part, tier));
                    return tagged.ToString();
                }
            }

            for (var t = tier; t < Separators.Length; t++)
            {
                if (TrySplit(text, t, out result))
                    return result;
            }

            var level = TrailingLevel.Match(text);
            if (level.Success && level.Groups[1].Length > 0 && ContainsHan(level.Groups[1].Value))
            {
                var suffix = level.Groups[2].Value;
                return TranslateSegment(level.Groups[1].Value, Separators.Length)
                       + (suffix[0] is '+' or '＋' ? "" : " ") + suffix;
            }

            return ReplacePhrases(text);
        }

        bool TrySplit(string text, int tier, out string result)
        {
            result = null;
            StringBuilder builder = null;
            var from = 0;
            for (var i = 0; i < text.Length; i++)
            {
                foreach (var (source, target) in Separators[tier])
                {
                    if (string.CompareOrdinal(text, i, source, 0, source.Length) != 0)
                        continue;

                    builder ??= new StringBuilder();
                    builder.Append(TranslateSegment(text.Substring(from, i - from), tier)).Append(target);
                    i += source.Length - 1;
                    from = i + 1;
                    break;
                }
            }

            if (builder == null)
                return false;

            builder.Append(TranslateSegment(text.Substring(from), tier));
            result = builder.ToString();
            return true;
        }

        bool TryExact(string text, out string result)
        {
            result = null;
            if (_exact.TryGetValue(text, out var direct))
            {
                if (direct.Direct)
                {
                    result = direct.Output;
                    return true;
                }
            }

            var numbers = Number.Matches(text);
            if (numbers.Count == 0)
                return false;

            if (!_exact.TryGetValue(Number.Replace(text, "#"), out var entry))
                return false;

            result = Hole.Replace(entry.Output, match => numbers[int.Parse(match.Groups[1].Value)].Value);
            return true;
        }

        bool TryTemplate(string text, bool bracketedOnly, out string result)
        {
            result = null;
            foreach (var template in _templates)
            {
                if (bracketedOnly && !template.Bracketed)
                    continue;

                if (text.IndexOf(template.Anchor, System.StringComparison.Ordinal) < 0)
                    continue;

                var match = template.Pattern.Match(text);
                if (!match.Success)
                    continue;

                result = Hole.Replace(template.Output, hole =>
                    TranslateSegment(match.Groups[int.Parse(hole.Groups[1].Value) + 1].Value, 0));
                return true;
            }

            return false;
        }

        string ReplacePhrases(string text)
        {
            if (!ContainsHan(text))
                return text;

            foreach (var phrase in _phrasesByLength)
            {
                if (phrase.Length > text.Length)
                    continue;

                var index = text.IndexOf(phrase, System.StringComparison.Ordinal);
                if (index < 0)
                    continue;

                var before = ReplacePhrases(text.Substring(0, index));
                var after = ReplacePhrases(text.Substring(index + phrase.Length));
                return Join(Join(before, _phrases[phrase]), after);
            }

            return text;
        }

        static string Join(string left, string right)
        {
            if (left.Length == 0 || right.Length == 0)
                return left + right;

            var needsSpace = (char.IsLetterOrDigit(left[^1]) || left[^1] == '%') && (char.IsLetterOrDigit(right[0]) || right[0] == '+');
            return needsSpace ? left + " " + right : left + right;
        }

        void AddEntry(string source, string output)
        {
            var holeCount = Hole.Matches(source).Count;
            var next = 0;
            var ordered = Hole.Replace(output, match =>
                "{" + (match.Groups[1].Length > 0 ? int.Parse(match.Groups[1].Value) : next++) + "}");
            if (holeCount > 0)
            {
                AddTemplate(source, ordered);
                return;
            }

            _exact[source] = (output, true);
            var numbers = Number.Matches(source);
            if (numbers.Count == 0)
            {
                if (source.Length > 1 && ContainsHan(source))
                    _phrases[source] = output.Trim();
                return;
            }

            _exact[Number.Replace(source, "#")] = (MapNumbers(numbers, output), false);
        }

        /// <summary>译文里的数字按数值对应到原文第几个数字；原文没有的数字原样保留。</summary>
        static string MapNumbers(MatchCollection numbers, string output)
        {
            var used = new bool[numbers.Count];
            return Number.Replace(output, match =>
            {
                var last = -1;
                for (var i = 0; i < numbers.Count; i++)
                {
                    if (numbers[i].Value != match.Value)
                        continue;

                    last = i;
                    if (used[i])
                        continue;

                    used[i] = true;
                    return "{" + i + "}";
                }

                return last >= 0 ? "{" + last + "}" : match.Value;
            });
        }

        void AddTemplate(string source, string output)
        {
            var anchor = "";
            var weight = 0;
            foreach (var piece in Hole.Split(source))
            {
                weight += piece.Length;
                if (piece.Length > anchor.Length)
                    anchor = piece;
            }

            if (!ContainsHan(anchor) && weight < 4)
                return;

            var pattern = new StringBuilder("^");
            var from = 0;
            foreach (Match hole in Hole.Matches(source))
            {
                pattern.Append(Regex.Escape(source.Substring(from, hole.Index - from)))
                    .Append(hole.Index == 0 ? "([^，。；：]+?)" : "(.*?)");
                from = hole.Index + hole.Length;
            }

            pattern.Append(Regex.Escape(source.Substring(from))).Append('$');
            _templates.Add(new Template
            {
                Pattern = new Regex(pattern.ToString()),
                Anchor = anchor,
                Output = output,
                Weight = weight,
                Bracketed = source[0] == '【'
            });
        }
    }
}
