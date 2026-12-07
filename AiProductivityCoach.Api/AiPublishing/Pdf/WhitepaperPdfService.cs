using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AiProductivityCoach.Api.AiPublishing.Pdf
{
    /// <summary>What one whitepaper PDF needs, independent of who is downloading it or why.</summary>
    public sealed record WhitepaperPdfRequest(
        string CompanyName,
        string WhitepaperTitle,
        string BodyHtml,
        byte[]? LogoBytes,
        string? WatermarkText,
        bool Restricted,
        IReadOnlyList<byte[]>? DiagramImages = null,
        /// <summary>
        /// Hex color (e.g. "#1F2937") used for headings and the header rule, so the document
        /// carries this provider's own branding. Pass <see cref="BrandColorExtractor.ExtractAccentColor"/>
        /// on the same logo bytes, or omit to use the service's own neutral default.
        /// </summary>
        string? AccentColor = null,
        /// <summary>The small label above the title on the cover ("WHITEPAPER" by default, "ARTICLE", "WEBINAR", ...).</summary>
        string? DocumentLabel = null,
        /// <summary>The whitepaper's cover picture; shown on the cover page when present.</summary>
        byte[]? CoverImage = null);

    /// <summary>
    /// Renders a whitepaper's already-generated HTML (from <see cref="AiPublishing.Content.HtmlRenderer"/>,
    /// so only the fixed, whitelisted tag set below ever appears - h2/h3/p/ul/ol/li/blockquote/strong/a)
    /// into a branded, downloadable PDF. Diagrams and per-download watermark text are both optional and
    /// layered on top of the same base document, not separate pipelines.
    /// </summary>
    public static class WhitepaperPdfService
    {
        private static readonly Regex BlockPattern = new(
            @"<(h2|h3|p|ul|ol|blockquote)(?:\s+[^>]*)?>(.*?)</\1>",
            RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex ListItemPattern = new(
            @"<li(?:\s+[^>]*)?>(.*?)</li>", RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex InnerPPattern = new(
            @"<p(?:\s+[^>]*)?>(.*?)</p>", RegexOptions.Singleline | RegexOptions.Compiled);

        private static readonly Regex InlinePattern = new(
            @"<strong>(.*?)</strong>|<a\s+href=""(.*?)""[^>]*>(.*?)</a>",
            RegexOptions.Singleline | RegexOptions.Compiled);

        static WhitepaperPdfService()
        {
            QuestPDF.Settings.License = LicenseType.Community;
        }

        public static byte[] Generate(WhitepaperPdfRequest request, ILogger? logger = null)
        {
            var blocks = ParseBlocks(request.BodyHtml);
            var diagramPositions = PlanDiagramPositions(blocks, request.DiagramImages?.Count ?? 0);
            var diagramQueue = new Queue<byte[]>(request.DiagramImages ?? Array.Empty<byte[]>());
            string accent = IsValidHexColor(request.AccentColor) ? request.AccentColor! : Colors.Blue.Medium;

            // Sources are always the last section: figures quoted there are references, not findings.
            var lastHeading = blocks.FindLastIndex(b => b.Tag == "h2");
            var bodyBlocks = lastHeading > 0 ? blocks.Take(lastHeading).ToList() : blocks;
            var facts = WhitepaperVisuals.ExtractFacts(
                bodyBlocks.Where(b => b.Tag is "p" or "ul" or "ol" or "blockquote").Select(b => b.Html));
            var roadmap = WhitepaperVisuals.RoadmapSteps(blocks.Where(b => b.Tag == "h2").Select(b => b.Html));

            // A banner-like crop of the picture so it fills the cover band without being stretched.
            var coverPicture = PdfImage.BlurredCover(request.CoverImage, 595.0 / 340.0);

            var bytes = QuestPDF.Fluent.Document.Create(container =>
            {
                // Cover page - its own design (colored band, large title), no running header/footer.
                container.Page(cover =>
                {
                    cover.Size(PageSizes.A4);
                    cover.Margin(0);

                    cover.Content().Column(column =>
                    {
                        var label = string.IsNullOrWhiteSpace(request.DocumentLabel) ? "WHITEPAPER" : request.DocumentLabel!;

                        // The top of the cover: the whitepaper's own picture, softly blurred (plain brand colour when there is
                        // none), the company in a logo box at the top and the title at the bottom. Fixed height, so it never
                        // spills onto the next page.
                        column.Item().Height(340).Layers(layers =>
                        {
                            layers.Layer().Background(accent);

                            if (coverPicture != null)
                            {
                                layers.Layer().Image(coverPicture).FitUnproportionally();
                                layers.Layer().Background(Color.FromARGB(105, 8, 12, 20));
                            }

                            layers.Layer().AlignBottom().Padding(32).Column(hero =>
                            {
                                hero.Item().Text(label).FontSize(11).Bold().FontColor(Colors.White).LetterSpacing(0.18f);
                                hero.Item().PaddingTop(8)
                                    .Text(request.WhitepaperTitle).FontSize(26).ExtraBold().FontColor(Colors.White).LineHeight(1.2f);
                                hero.Item().PaddingTop(14).Width(70).LineHorizontal(3f).LineColor(Colors.White);
                            });

                            layers.PrimaryLayer().Padding(32).Height(58).Row(row =>
                            {
                                row.AutoItem().Width(58).Height(58).CornerRadius(14).Background(Colors.White).Padding(8)
                                    .AlignMiddle().AlignCenter().Element(box =>
                                    {
                                        if (request.LogoBytes is { Length: > 0 }) box.Image(request.LogoBytes).FitArea();
                                    });

                                row.RelativeItem().PaddingLeft(14).AlignMiddle()
                                    .Text(request.CompanyName).FontSize(15).Bold().FontColor(Colors.White);
                            });
                        });

                        column.Item().PaddingHorizontal(40).PaddingTop(36).Column(body =>
                        {
                            body.Item().Text(label).FontSize(11).Bold().FontColor(accent).LetterSpacing(0.15f);
                            body.Item().PaddingTop(6).Text($"{request.CompanyName} · {DateTime.UtcNow:MMMM yyyy}")
                                .FontSize(11).FontColor(Colors.Grey.Darken1);
                            body.Item().PaddingTop(14).Width(70).LineHorizontal(2.5f).LineColor(accent);
                        });
                    });

                    if (!string.IsNullOrWhiteSpace(request.WatermarkText))
                    {
                        cover.Background().AlignCenter().AlignMiddle().Rotate(-40)
                            .Text(request.WatermarkText).FontSize(22).FontColor(Colors.Grey.Lighten3).Bold();
                    }

                    cover.Footer().Padding(24).AlignCenter()
                        .Text($"{request.CompanyName} · {DateTime.UtcNow:MMMM yyyy}").FontSize(9).FontColor(Colors.Grey.Darken1);
                });

                // Body - flows across as many pages as the content needs, with a running header/footer.
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(2.2f, Unit.Centimetre);
                    page.DefaultTextStyle(x => x.FontSize(10.5f).FontFamily("Lato"));

                    if (!string.IsNullOrWhiteSpace(request.WatermarkText))
                    {
                        page.Background().AlignCenter().AlignMiddle().Rotate(-40)
                            .Text(request.WatermarkText).FontSize(22).FontColor(Colors.Grey.Lighten3).Bold();
                    }

                    page.Header().Column(column =>
                    {
                        column.Item().Row(row =>
                        {
                            if (request.LogoBytes is { Length: > 0 })
                                row.ConstantItem(90).Height(28).Image(request.LogoBytes).FitArea();

                            row.RelativeItem().AlignRight().AlignMiddle()
                                .Text(request.WhitepaperTitle).FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                        });
                        column.Item().PaddingTop(8).LineHorizontal(1.5f).LineColor(accent);
                    });

                    page.Content().PaddingTop(18).Column(column =>
                    {
                        column.Spacing(7);

                        // Visuals built only from what the text says (see WhitepaperVisuals): roadmap, key figures, chart.
                        var en = IsEnglish(request.BodyHtml);
                        WhitepaperVisuals.RenderRoadmap(column, roadmap, accent, en ? "OVERVIEW" : "ÜBERBLICK");
                        WhitepaperVisuals.RenderTiles(column, facts, accent, en ? "KEY FIGURES" : "KENNZAHLEN");
                        WhitepaperVisuals.RenderBarChart(column, facts, accent, en ? "FIGURES IN COMPARISON" : "ZAHLEN IM VERGLEICH");

                        for (var i = 0; i < blocks.Count; i++)
                        {
                            RenderBlock(column, blocks[i], accent);

                            if (diagramPositions.Contains(i) && diagramQueue.Count > 0)
                            {
                                column.Item().PaddingVertical(6).MaxHeight(220)
                                    .Border(0.75f).BorderColor(Colors.Grey.Lighten2)
                                    .Image(diagramQueue.Dequeue()).FitArea();
                            }
                        }
                    });

                    page.Footer().Row(row =>
                    {
                        row.RelativeItem().Text(request.CompanyName).FontSize(8).FontColor(Colors.Grey.Medium);
                        row.RelativeItem().AlignRight().Text(x =>
                        {
                            x.DefaultTextStyle(s => s.FontSize(8).FontColor(Colors.Grey.Medium));
                            x.CurrentPageNumber();
                            x.Span(" / ");
                            x.TotalPages();
                        });
                    });
                });
            }).GeneratePdf();

            return request.Restricted ? PdfEncryption.Restrict(bytes, logger) : bytes;
        }

        private sealed record Block(string Tag, string Html);

        // A rough language check on the body text, only to label the visuals in the same language as the text.
        private static bool IsEnglish(string html)
        {
            var text = " " + WhitepaperVisuals.PlainText(html).ToLowerInvariant() + " ";
            var english = new[] { " the ", " and ", " of ", " with ", " that ", " for " }.Sum(w => Regex.Matches(text, Regex.Escape(w)).Count);
            var german = new[] { " der ", " die ", " und ", " das ", " mit ", " für " }.Sum(w => Regex.Matches(text, Regex.Escape(w)).Count);
            return english > german;
        }

        private static List<Block> ParseBlocks(string html) =>
            BlockPattern.Matches(html ?? string.Empty)
                .Select(m => new Block(m.Groups[1].Value, m.Groups[2].Value))
                .ToList();

        /// <summary>
        /// Spreads the available diagrams evenly across the whitepaper's section headings, each
        /// placed right under the heading it illustrates - never under the final heading, which is
        /// always the sources/citations section (<see cref="AiPublishing.Content.HtmlRenderer.RenderReferences"/>),
        /// not a place for an illustration.
        /// </summary>
        private static HashSet<int> PlanDiagramPositions(List<Block> blocks, int diagramCount)
        {
            var positions = new HashSet<int>();
            if (diagramCount == 0) return positions;

            var headingIndices = blocks
                .Select((b, i) => (b, i))
                .Where(t => t.b.Tag == "h2")
                .Select(t => t.i)
                .ToList();

            if (headingIndices.Count > 1) headingIndices.RemoveAt(headingIndices.Count - 1);
            if (headingIndices.Count == 0) return positions;

            for (var d = 0; d < Math.Min(diagramCount, headingIndices.Count); d++)
            {
                var slot = (int)((d + 1) * (double)headingIndices.Count / (diagramCount + 1));
                slot = Math.Clamp(slot, 0, headingIndices.Count - 1);
                positions.Add(headingIndices[slot]);
            }

            return positions;
        }

        private static void RenderBlock(ColumnDescriptor column, Block block, string accent)
        {
            switch (block.Tag)
            {
                case "h2":
                    column.Item().PaddingTop(14).Width(28).LineHorizontal(2.5f).LineColor(accent);
                    column.Item().PaddingTop(4).Text(x =>
                    {
                        x.DefaultTextStyle(s => s.FontSize(15).Bold().FontColor(Colors.Black));
                        RenderInline(x, block.Html);
                    });
                    break;

                case "h3":
                    column.Item().PaddingTop(4).Text(x =>
                    {
                        x.DefaultTextStyle(s => s.FontSize(12.5f).Bold());
                        RenderInline(x, block.Html);
                    });
                    break;

                case "p":
                    column.Item().Text(x => RenderInline(x, block.Html));
                    break;

                case "blockquote":
                    var quoteText = InnerPPattern.Match(block.Html) is { Success: true } m ? m.Groups[1].Value : block.Html;
                    column.Item().BorderLeft(2).BorderColor(Colors.Grey.Lighten1).PaddingLeft(10).Text(x =>
                    {
                        x.DefaultTextStyle(s => s.Italic().FontColor(Colors.Grey.Darken2));
                        RenderInline(x, quoteText);
                    });
                    break;

                case "ul":
                case "ol":
                    var ordered = block.Tag == "ol";
                    var number = 1;
                    foreach (Match li in ListItemPattern.Matches(block.Html))
                    {
                        var marker = ordered ? $"{number}." : "•";
                        column.Item().Row(row =>
                        {
                            row.ConstantItem(18).Text(marker);
                            row.RelativeItem().Text(x => RenderInline(x, li.Groups[1].Value));
                        });
                        number++;
                    }
                    break;
            }
        }

        /// <summary>Only &lt;strong&gt; and &lt;a href&gt; ever appear inline - the fixed set HtmlRenderer produces.</summary>
        private static void RenderInline(TextDescriptor text, string html)
        {
            var pos = 0;
            foreach (Match m in InlinePattern.Matches(html ?? string.Empty))
            {
                if (m.Index > pos) AppendPlain(text, html![pos..m.Index]);

                if (m.Groups[1].Success)
                    text.Span(Decode(m.Groups[1].Value)).Bold();
                else
                    text.Hyperlink(Decode(m.Groups[3].Value), m.Groups[2].Value);

                pos = m.Index + m.Length;
            }

            if (pos < (html?.Length ?? 0)) AppendPlain(text, html![pos..]);
        }

        private static void AppendPlain(TextDescriptor text, string segment)
        {
            var decoded = Decode(segment);
            if (decoded.Length > 0) text.Span(decoded);
        }

        private static string Decode(string value) =>
            System.Net.WebUtility.HtmlDecode(value ?? string.Empty);

        private static readonly Regex HexColorPattern = new(@"^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

        private static bool IsValidHexColor(string? value) =>
            !string.IsNullOrWhiteSpace(value) && HexColorPattern.IsMatch(value);
    }
}

namespace AiProductivityCoach.Api.AiPublishing.Pdf
{
    /// <summary>Fetches a picture for a PDF; a missing or broken picture is never an error, the PDF just goes without.</summary>
    public static class PdfImage
    {
        /// <summary>Crops the picture around its centre to width : height = <paramref name="ratio"/>; null stays null.</summary>
        public static byte[]? CropToRatio(byte[]? bytes, double ratio)
        {
            if (bytes is not { Length: > 0 }) return null;

            try
            {
                using var source = SkiaSharp.SKBitmap.Decode(bytes);
                if (source == null || source.Width < 16 || source.Height < 16) return bytes;

                int width = source.Width, height = source.Height;
                if (width / (double)height > ratio) width = (int)Math.Round(height * ratio);
                else height = (int)Math.Round(width / ratio);

                var left = (source.Width - width) / 2;
                var top = (source.Height - height) / 2;

                using var cropped = new SkiaSharp.SKBitmap(width, height);
                if (!source.ExtractSubset(cropped, new SkiaSharp.SKRectI(left, top, left + width, top + height))) return bytes;

                using var picture = SkiaSharp.SKImage.FromBitmap(cropped);
                using var data = picture.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90);
                return data?.ToArray() ?? bytes;
            }
            catch (Exception)
            {
                return bytes;
            }
        }

        /// <summary>Crops to the ratio, then softens the picture so text on top stays readable without a dark overlay.</summary>
        public static byte[]? BlurredCover(byte[]? bytes, double ratio)
        {
            var cropped = CropToRatio(bytes, ratio);
            if (cropped == null) return null;

            try
            {
                using var source = SkiaSharp.SKBitmap.Decode(cropped);
                if (source == null) return cropped;

                // Work at a modest size: a blur needs no detail and it keeps the PDF small.
                var width = Math.Min(source.Width, 1000);
                var height = (int)Math.Round(width * (source.Height / (double)source.Width));
                using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(width, height));
                using var paint = new SkiaSharp.SKPaint
                {
                    ImageFilter = SkiaSharp.SKImageFilter.CreateBlur(Math.Max(2f, width / 200f), Math.Max(2f, width / 200f), SkiaSharp.SKShaderTileMode.Clamp)
                };
                using var image = SkiaSharp.SKImage.FromBitmap(source);
                // Draw slightly oversized so the blurred edges don't fade to transparent.
                var margin = width / 60f;
                surface.Canvas.DrawImage(image, new SkiaSharp.SKRect(-margin, -margin, width + margin, height + margin), paint);

                using var blurred = surface.Snapshot();
                using var data = blurred.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 85);
                return data?.ToArray() ?? cropped;
            }
            catch (Exception)
            {
                return cropped;
            }
        }

        /// <summary>Only public internet addresses are fetched, never this server's own network (loopback, private ranges).</summary>
        private static async Task<bool> IsPublicHostAsync(string host, CancellationToken ct)
        {
            try
            {
                var addresses = System.Net.IPAddress.TryParse(host, out var literal)
                    ? new[] { literal }
                    : await System.Net.Dns.GetHostAddressesAsync(host, ct);

                return addresses.Length > 0 && addresses.All(IsPublicAddress);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool IsPublicAddress(System.Net.IPAddress ip)
        {
            if (System.Net.IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast) return false;
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            if (ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return !ip.Equals(System.Net.IPAddress.IPv6None) && !ip.Equals(System.Net.IPAddress.IPv6Any);

            var b = ip.GetAddressBytes();
            return !(b[0] == 10 || b[0] == 0 || b[0] == 127 ||
                     (b[0] == 172 && b[1] is >= 16 and <= 31) ||
                     (b[0] == 192 && b[1] == 168) ||
                     (b[0] == 169 && b[1] == 254) ||
                     (b[0] == 100 && b[1] is >= 64 and <= 127) ||
                     b[0] >= 224);
        }

        public static async Task<byte[]?> TryFetchAsync(IHttpClientFactory http, string? url, ILogger? logger, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return null;

            try
            {
                if (!await IsPublicHostAsync(uri.Host, ct)) return null;

                var client = http.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(25);
                var bytes = await client.GetByteArrayAsync(uri, ct);
                return bytes.Length is > 0 and < 12_000_000 ? bytes : null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger?.LogWarning(ex, "[Pdf] Could not fetch the cover picture; the PDF gets none.");
                return null;
            }
        }
    }
}
