using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AiProductivityCoach.Api.AiPublishing.Analytics
{
    /// <summary>The monthly report as a PDF in the platform's branding (its logo and its logo's accent color).</summary>
    public static class PerformanceReportPdf
    {
        static PerformanceReportPdf()
        {
            QuestPDF.Settings.License = LicenseType.Community;
        }

        public static byte[] Generate(PerformanceReport r, string platformLabel, byte[]? logoBytes, string accent, string language)
        {
            var en = language != "de";
            var culture = en ? CultureInfo.GetCultureInfo("en-GB") : CultureInfo.GetCultureInfo("de-DE");
            string N(long v) => v.ToString("N0", culture);

            return Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(0);
                    page.DefaultTextStyle(x => x.FontSize(10).FontFamily("Lato"));

                    page.Header().Background(accent).PaddingHorizontal(36).PaddingVertical(22).Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text(en ? "PERFORMANCE REPORT" : "LEISTUNGSBERICHT").FontSize(9).Bold().FontColor(Colors.White).LetterSpacing(0.15f);
                            c.Item().PaddingTop(4).Text(r.ProviderName).FontSize(21).Bold().FontColor(Colors.White);
                            c.Item().PaddingTop(2).Text($"{Date(r.From, culture)} – {Date(r.To, culture)}").FontSize(10).FontColor(Colors.White);
                        });

                        if (logoBytes is { Length: > 0 })
                            row.ConstantItem(110).AlignRight().AlignMiddle().Background(Colors.White).Padding(6).Height(34).Image(logoBytes).FitArea();
                    });

                    page.Content().PaddingHorizontal(36).PaddingTop(20).Column(col =>
                    {
                        col.Spacing(14);

                        if (!r.Published)
                        {
                            col.Item().Text(r.Summary).FontSize(11);
                            return;
                        }

                        // Key numbers.
                        col.Item().Row(row =>
                        {
                            row.Spacing(8);
                            Tile(row, en ? "Views" : "Aufrufe", r.ViewsTracked ? N(r.Views.Value) : "–", r.ViewsTracked ? r.Views : null, accent, en, culture);
                            Tile(row, en ? "Downloads" : "Downloads", N(r.Downloads.Value), r.Downloads, accent, en, culture);
                            Tile(row, "Leads", N(r.Leads.Value), r.Leads, accent, en, culture);
                            Tile(row, en ? "Bookings" : "Buchungen", N(r.Bookings.Value), r.Bookings, accent, en, culture);
                        });

                        // Summary.
                        col.Item().Background(Colors.Grey.Lighten4).Padding(12).Column(box =>
                        {
                            box.Item().Text(en ? "SUMMARY" : "ZUSAMMENFASSUNG").FontSize(8.5f).Bold().FontColor(accent).LetterSpacing(0.12f);
                            box.Item().PaddingTop(4).Text(r.Summary).LineHeight(1.35f);
                        });

                        if (!r.ViewsTracked)
                            col.Item().Text(en
                                ? "Note: visits are not counted for your platform yet. Leads and bookings are complete."
                                : "Hinweis: Besuche werden für Ihre Plattform noch nicht gezählt. Leads und Buchungen sind vollständig.")
                                .FontSize(8.5f).Italic().FontColor(Colors.Grey.Darken1);

                        // Daily views.
                        if (r.ViewsTracked && r.Series.Count > 0)
                            col.Item().Column(chart =>
                            {
                                chart.Item().Text(en ? "VIEWS PER DAY" : "AUFRUFE PRO TAG").FontSize(8.5f).Bold().FontColor(accent).LetterSpacing(0.12f);
                                var max = Math.Max(1, r.Series.Max(p => p.Views));

                                chart.Item().PaddingTop(6).Height(64).Row(bars =>
                                {
                                    bars.Spacing(1.5f);
                                    foreach (var point in r.Series)
                                    {
                                        var h = (float)Math.Max(point.Views == 0 ? 1 : 3, 64.0 * point.Views / max);
                                        bars.RelativeItem().AlignBottom().Height(h).Background(point.Views == 0 ? Colors.Grey.Lighten2 : accent);
                                    }
                                });

                                chart.Item().PaddingTop(3).Row(axis =>
                                {
                                    axis.RelativeItem().Text(Date(r.From, culture)).FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                                    axis.RelativeItem().AlignRight().Text($"{(en ? "peak" : "Spitze")}: {N(max)}").FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                                    axis.RelativeItem().AlignRight().Text(Date(r.To, culture)).FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                                });
                            });

                        // Types.
                        if (r.ByType.Count > 0)
                            col.Item().Column(block =>
                            {
                                block.Item().Text(en ? "WHAT WORKS BEST (LEADS PER 100 VIEWS)" : "WAS AM BESTEN FUNKTIONIERT (LEADS PRO 100 AUFRUFE)").FontSize(8.5f).Bold().FontColor(accent).LetterSpacing(0.12f);
                                var top = Math.Max(1, r.ByType.Max(t => t.ConversionPercent));

                                foreach (var t in r.ByType)
                                {
                                    var share = (float)Math.Clamp(t.ConversionPercent / top * 100, 2, 98);
                                    block.Item().PaddingTop(6).Row(line =>
                                    {
                                        line.ConstantItem(90).Text(PerformanceAnalyzer.TypeName(t.Type, en, true) is var n ? char.ToUpper(n[0]) + n[1..] : string.Empty).Bold();
                                        line.RelativeItem().AlignMiddle().Height(9).Background(Colors.Grey.Lighten3).Row(track =>
                                        {
                                            track.RelativeItem(share).Background(accent);
                                            track.RelativeItem(100 - share);
                                        });
                                        line.ConstantItem(150).AlignRight().Text($"{t.ConversionPercent.ToString("0.#", culture)} % · {N(t.Views)} {(en ? "views" : "Aufrufe")}, {N(t.Leads)} Leads").FontSize(9);
                                    });
                                }
                            });

                        // Top pieces.
                        if (r.TopPieces.Count > 0)
                            col.Item().Column(block =>
                            {
                                block.Item().Text(en ? "TOP CONTENT" : "BESTE INHALTE").FontSize(8.5f).Bold().FontColor(accent).LetterSpacing(0.12f);
                                block.Item().PaddingTop(6).Table(table =>
                                {
                                    table.ColumnsDefinition(c =>
                                    {
                                        c.RelativeColumn(5); c.ConstantColumn(70); c.ConstantColumn(50); c.ConstantColumn(50);
                                    });

                                    table.Header(h =>
                                    {
                                        foreach (var text in new[] { en ? "Title" : "Titel", en ? "Type" : "Typ", en ? "Views" : "Aufrufe", "Leads" })
                                            h.Cell().BorderBottom(1).BorderColor(accent).PaddingBottom(3).Text(text).FontSize(8.5f).Bold();
                                    });

                                    foreach (var row in r.TopPieces)
                                    {
                                        var type = PerformanceAnalyzer.TypeName(row.Type, en, false);
                                        table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(4).Text(row.Title).FontSize(9);
                                        table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(4).Text(char.ToUpper(type[0]) + type[1..]).FontSize(9);
                                        table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(4).Text(N(row.Views)).FontSize(9);
                                        table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(4).Text(N(row.Leads)).FontSize(9);
                                    }
                                });
                            });

                        // Tips.
                        if (r.Tips.Count > 0)
                            col.Item().Column(block =>
                            {
                                block.Item().Text(en ? "TIPS FOR NEXT MONTH" : "TIPPS FÜR DEN NÄCHSTEN MONAT").FontSize(8.5f).Bold().FontColor(accent).LetterSpacing(0.12f);
                                foreach (var tip in r.Tips)
                                    block.Item().PaddingTop(6).Row(line =>
                                    {
                                        line.ConstantItem(14).Text("•").Bold().FontColor(accent);
                                        line.RelativeItem().Text(tip).LineHeight(1.3f);
                                    });
                            });
                    });

                    page.Footer().PaddingHorizontal(36).PaddingBottom(16).Row(f =>
                    {
                        f.RelativeItem().Text($"{platformLabel} · {(en ? "Generated" : "Erstellt")} {DateTime.UtcNow.ToString("d", culture)}").FontSize(8).FontColor(Colors.Grey.Darken1);
                        f.ConstantItem(60).AlignRight().Text(t =>
                        {
                            t.DefaultTextStyle(s => s.FontSize(8).FontColor(Colors.Grey.Darken1));
                            t.CurrentPageNumber(); t.Span(" / "); t.TotalPages();
                        });
                    });
                });
            }).GeneratePdf();
        }

        private static void Tile(RowDescriptor row, string label, string value, Kpi? kpi, string accent, bool en, CultureInfo culture)
        {
            row.RelativeItem().Border(0.75f).BorderColor(Colors.Grey.Lighten2).Padding(10).Column(c =>
            {
                c.Item().Text(label.ToUpperInvariant()).FontSize(7.5f).Bold().FontColor(Colors.Grey.Darken1).LetterSpacing(0.1f);
                c.Item().PaddingTop(3).Text(value).FontSize(20).Bold().FontColor(accent);

                var change = kpi?.ChangePercent;
                var text = change == null
                    ? (en ? "no earlier data" : "keine früheren Daten")
                    : $"{(change >= 0 ? "+" : "-")}{Math.Abs(change.Value).ToString("0.#", culture)} %";
                var color = change == null ? Colors.Grey.Darken1 : change >= 0 ? Colors.Green.Darken2 : Colors.Red.Darken1;
                c.Item().PaddingTop(2).Text(text).FontSize(8).FontColor(color);
            });
        }

        private static string Date(string iso, CultureInfo culture) =>
            DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("d", culture) : iso;
    }
}
