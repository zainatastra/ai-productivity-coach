using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AiProductivityCoach.Api.AiPublishing.Pdf
{
    /// <summary>One number the whitepaper itself states, with the sentence it came from.</summary>
    public sealed record WhitepaperFact(string Value, string Label, double? Percent);

    /// <summary>
    /// Data-driven visuals for the whitepaper PDF: key-figure tiles, a bar chart and a roadmap diagram. They are
    /// built ONLY from what the text already says (every number comes from a sentence of the whitepaper, shown
    /// next to it), so a visual can never present a figure the text does not contain. A whitepaper with no
    /// numbers simply gets no figure tiles or chart; the roadmap needs only its section headings.
    /// </summary>
    public static class WhitepaperVisuals
    {
        public const int MaxTiles = 4;
        public const int MaxBars = 6;
        public const int MaxRoadmapSteps = 6;

        // number + unit: 73 %, 2,5 Mio. €, 40 Prozent, 3x, 5-fach, 120 million ...
        private static readonly Regex FactPattern = new(
            @"(?<![\w.,])(\d{1,3}(?:[.,]\d{3})*(?:[.,]\d+)?|\d+)\s?(%|\s?Prozent|percent|Mio\.?|Millionen|million|Mrd\.?|Milliarden|billion|€|Euro|EUR|x\b|-?fach|-fold|Jahre|years|Stunden|hours|Tage|days)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SentenceSplit = new(@"(?<=[.!?])\s+(?=[A-ZÄÖÜ0-9„""])", RegexOptions.Compiled);
        private static readonly Regex Tags = new("<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

        public static string PlainText(string html) =>
            Spaces.Replace(WebUtility.HtmlDecode(Tags.Replace(html ?? string.Empty, " ")), " ").Trim();

        /// <summary>The figures the text states, in reading order, one per sentence, without duplicates.</summary>
        public static List<WhitepaperFact> ExtractFacts(IEnumerable<string> paragraphHtml, int max = 12)
        {
            var facts = new List<WhitepaperFact>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var html in paragraphHtml)
            {
                foreach (var raw in SentenceSplit.Split(PlainText(html)))
                {
                    var sentence = raw.Trim();
                    if (sentence.Length < 25 || sentence.Length > 400) continue;
                    if (sentence.Contains("http", StringComparison.OrdinalIgnoreCase)) continue; // source lines

                    // One figure per sentence; a percentage wins because it can be drawn as a bar.
                    var matches = FactPattern.Matches(sentence).Cast<Match>().ToList();
                    if (matches.Count == 0) continue;

                    var match = matches.FirstOrDefault(m => m.Groups[2].Value.Trim() is "%" or "Prozent" or "percent") ?? matches[0];

                    var unit = match.Groups[2].Value.Trim();
                    var number = match.Groups[1].Value;
                    var value = unit is "%" ? $"{number} %" : $"{number} {NormalizeUnit(unit)}".Trim();

                    if (!seen.Add(value + "|" + sentence[..Math.Min(40, sentence.Length)])) continue;
                    if (!seen.Add(value)) continue; // the same figure twice adds nothing

                    double? percent = null;
                    if (unit is "%" or "Prozent" or "percent" && TryParseNumber(number, out var p) && p is >= 0 and <= 100) percent = p;

                    facts.Add(new WhitepaperFact(value, Shorten(sentence, 120), percent));
                    if (facts.Count >= max) return facts;
                }
            }

            return facts;
        }

        /// <summary>The section headings in order, without the last one (always the sources list), for a roadmap strip.</summary>
        public static List<string> RoadmapSteps(IEnumerable<string> headingHtml)
        {
            var headings = headingHtml.Select(PlainText).Where(h => h.Length > 0).ToList();
            if (headings.Count > 1) headings.RemoveAt(headings.Count - 1);

            return headings.Select(h => Shorten(h, 48)).Take(MaxRoadmapSteps).ToList();
        }

        private static string NormalizeUnit(string unit) => unit.ToLowerInvariant() switch
        {
            "prozent" or "percent" => "%",
            "-fach" or "fach" => "-fach",
            _ => unit
        };

        public static bool TryParseNumber(string text, out double value)
        {
            var t = text.Trim();
            var lastComma = t.LastIndexOf(',');
            var lastDot = t.LastIndexOf('.');
            var mark = Math.Max(lastComma, lastDot);

            // "1.250" / "1,250" are thousands; "12,5" / "12.5" are decimals; a trailing group of exactly 3 digits is a thousands group.
            if (mark >= 0 && t.Length - mark - 1 == 3 && t.Count(c => c is ',' or '.') >= 1)
                t = t.Replace(",", string.Empty).Replace(".", string.Empty);
            else
                t = t.Replace(',', '.');

            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static string Shorten(string text, int max)
        {
            var clean = Spaces.Replace(text, " ").Trim();
            if (clean.Length <= max) return clean;

            var cut = clean[..max];
            var space = cut.LastIndexOf(' ');
            return (space > max / 2 ? cut[..space] : cut).TrimEnd(',', ';', ':', ' ') + "…";
        }

        // ───────────── drawing ─────────────

        public static void RenderRoadmap(ColumnDescriptor column, IReadOnlyList<string> steps, string accent, string title)
        {
            if (steps.Count < 3) return;

            column.Item().PaddingTop(2).Column(block =>
            {
                block.Item().Text(title).FontSize(9).Bold().FontColor(accent).LetterSpacing(0.12f);
                block.Item().PaddingTop(6).Row(row =>
                {
                    for (var i = 0; i < steps.Count; i++)
                    {
                        var number = i + 1;
                        row.RelativeItem().Column(step =>
                        {
                            step.Item().Row(line =>
                            {
                                line.ConstantItem(22).Height(22).Background(accent).AlignCenter().AlignMiddle()
                                    .Text(number.ToString()).FontSize(10).Bold().FontColor(Colors.White);
                                line.RelativeItem().AlignMiddle().PaddingLeft(2).LineHorizontal(1.5f).LineColor(number < steps.Count ? accent : Colors.White);
                            });
                            step.Item().PaddingTop(4).PaddingRight(6).Text(steps[i]).FontSize(8).FontColor(Colors.Grey.Darken2).LineHeight(1.25f);
                        });
                    }
                });
            });
        }

        public static void RenderTiles(ColumnDescriptor column, IReadOnlyList<WhitepaperFact> facts, string accent, string title)
        {
            var tiles = facts.Take(MaxTiles).ToList();
            if (tiles.Count < 2) return;

            column.Item().PaddingTop(8).Column(block =>
            {
                block.Item().Text(title).FontSize(9).Bold().FontColor(accent).LetterSpacing(0.12f);
                block.Item().PaddingTop(6).Row(row =>
                {
                    row.Spacing(8);

                    foreach (var fact in tiles)
                    {
                        row.RelativeItem().Border(0.75f).BorderColor(Colors.Grey.Lighten2).Background(Colors.Grey.Lighten5)
                            .BorderTop(3).BorderColor(accent).Padding(8).Column(tile =>
                            {
                                tile.Item().Text(fact.Value).FontSize(19).Bold().FontColor(accent);
                                tile.Item().PaddingTop(3).Text(fact.Label).FontSize(7.5f).FontColor(Colors.Grey.Darken2).LineHeight(1.25f);
                            });
                    }
                });
            });
        }

        public static void RenderBarChart(ColumnDescriptor column, IReadOnlyList<WhitepaperFact> facts, string accent, string title)
        {
            var bars = facts.Where(f => f.Percent != null).Take(MaxBars).ToList();
            if (bars.Count < 2) return;

            column.Item().PaddingTop(8).Border(0.75f).BorderColor(Colors.Grey.Lighten2).Padding(12).Column(block =>
            {
                block.Spacing(7);
                block.Item().Text(title).FontSize(9).Bold().FontColor(accent).LetterSpacing(0.12f);

                foreach (var bar in bars)
                {
                    var share = (float)Math.Clamp(bar.Percent!.Value, 1, 99);

                    block.Item().Column(entry =>
                    {
                        entry.Item().Text(bar.Label).FontSize(8).FontColor(Colors.Grey.Darken2).LineHeight(1.2f);
                        entry.Item().PaddingTop(2).Row(line =>
                        {
                            line.RelativeItem().Height(11).Background(Colors.Grey.Lighten3).Row(track =>
                            {
                                track.RelativeItem(share).Background(accent);
                                track.RelativeItem(100 - share);
                            });
                            line.ConstantItem(46).AlignRight().Text(bar.Value).FontSize(9).Bold().FontColor(accent);
                        });
                    });
                }
            });
        }
    }
}
