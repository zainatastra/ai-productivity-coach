using System.Globalization;

namespace AiProductivityCoach.Api.AiPublishing.Analytics
{
    /// <summary>
    /// Turns raw counts into the report: totals against the period before, the daily line, the top pieces, how
    /// each content type converts views into leads, and a few plain tips. Pure logic (no database), so every rule is tested.
    /// </summary>
    public static class PerformanceAnalyzer
    {
        private const int MinViewsForRule = 10;
        private const int TopPieceCount = 8;

        public static PerformanceReport Build(
            string providerId, string providerName,
            DateTime from, DateTime to,
            IReadOnlyList<PieceInfo> pieces,
            IReadOnlyList<DayStats> days,
            IReadOnlyList<LeadEvent> leads,
            IReadOnlyList<BookingEvent> bookings,
            bool viewsTracked, bool published, string language)
        {
            var length = (to.Date - from.Date).Days + 1;
            var prevFrom = from.Date.AddDays(-length);
            var prevTo = from.Date.AddDays(-1);

            bool InCurrent(DateTime d) => d.Date >= from.Date && d.Date <= to.Date;
            bool InPrevious(DateTime d) => d.Date >= prevFrom && d.Date <= prevTo;

            DateTime? Parse(string day) =>
                DateTime.TryParseExact(day, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

            var currentDays = days.Where(d => Parse(d.Day) is { } x && InCurrent(x)).ToList();
            var previousDays = days.Where(d => Parse(d.Day) is { } x && InPrevious(x)).ToList();

            var profileNow = currentDays.Sum(d => d.ProfileViews);
            var profilePrev = previousDays.Sum(d => d.ProfileViews);
            var pieceNow = currentDays.Sum(d => d.PieceViews.Values.Sum());
            var piecePrev = previousDays.Sum(d => d.PieceViews.Values.Sum());

            var leadsNow = leads.Where(l => InCurrent(l.At)).ToList();
            var leadsPrev = leads.Count(l => InPrevious(l.At));
            var downloadsNow = leadsNow.Count(l => l.Type == "whitepaper");
            var downloadsPrev = leads.Count(l => InPrevious(l.At) && l.Type == "whitepaper");

            var bookingsNow = bookings.Count(b => InCurrent(b.At));
            var bookingsPrev = bookings.Count(b => InPrevious(b.At));

            // Per piece.
            var viewsByKey = new Dictionary<string, long>();
            foreach (var day in currentDays)
                foreach (var pair in day.PieceViews)
                    viewsByKey[pair.Key] = viewsByKey.GetValueOrDefault(pair.Key) + pair.Value;

            string Key(PieceInfo p) => StatsStore.PieceKey(p.Type == "article" ? TrackKinds.Post : p.Type, p.Id);

            var rows = pieces.Select(p =>
            {
                var views = viewsByKey.GetValueOrDefault(Key(p));
                var count = leadsNow.Count(l => l.PieceId == p.Id && l.Type == p.Type);
                return new PieceRow(p.Id, p.Type, p.Title, views, count, Rate(count, views));
            }).ToList();

            var top = rows
                .Where(r => r.Views > 0 || r.Leads > 0)
                .OrderByDescending(r => r.Leads).ThenByDescending(r => r.Views)
                .Take(TopPieceCount).ToList();

            var byType = new[] { "whitepaper", "webinar", "article" }
                .Select(type =>
                {
                    var of = rows.Where(r => r.Type == type).ToList();
                    var views = of.Sum(r => r.Views);
                    var count = of.Sum(r => r.Leads);
                    return new TypeRow(type, of.Count, views, count, Rate(count, views));
                })
                .Where(t => t.Pieces > 0)
                .ToList();

            // The line: every day of the period, even the quiet ones.
            var series = new List<SeriesPoint>();
            for (var day = from.Date; day <= to.Date; day = day.AddDays(1))
            {
                var stats = currentDays.FirstOrDefault(d => d.Day == StatsStore.DayKey(day));
                var views = stats == null ? 0 : stats.ProfileViews + stats.PieceViews.Values.Sum();
                series.Add(new SeriesPoint(day.ToString("yyyy-MM-dd"), views, leadsNow.Count(l => l.At.Date == day)));
            }

            var viewsKpi = Compare(profileNow + pieceNow, profilePrev + piecePrev);
            var report = new PerformanceReport(
                providerId, providerName, from.ToString("yyyy-MM-dd"), to.ToString("yyyy-MM-dd"), length,
                viewsTracked, published,
                viewsKpi, Compare(profileNow, profilePrev), Compare(downloadsNow, downloadsPrev),
                Compare(leadsNow.Count, leadsPrev), Compare(bookingsNow, bookingsPrev),
                series, top, byType, Array.Empty<string>(), string.Empty);

            var tips = Tips(report, rows, language);
            return report with { Tips = tips, Summary = FallbackSummary(report, language) };
        }

        public static Kpi Compare(long now, long previous) =>
            new(now, previous, previous > 0 ? Math.Round((now - previous) * 100.0 / previous, 1) : null);

        /// <summary>Leads per 100 views, one decimal. No views gives 0, never a division error.</summary>
        public static double Rate(long leads, long views) =>
            views <= 0 ? 0 : Math.Round(Math.Min(leads, views) * 100.0 / views, 1);

        // ───────────── tips ─────────────

        public static IReadOnlyList<string> Tips(PerformanceReport report, IReadOnlyList<PieceRow> rows, string language)
        {
            var en = language != "de";
            var tips = new List<string>();
            string Name(string type, bool plural) => TypeName(type, en, plural);

            if (report.ViewsTracked)
            {
                // 1. The type that turns visitors into leads best, against another type that does not.
                var comparable = report.ByType.Where(t => t.Views >= MinViewsForRule).ToList();
                var best = comparable.Where(t => t.Leads > 0).OrderByDescending(t => t.ConversionPercent).FirstOrDefault();

                if (best != null)
                {
                    var weaker = comparable.Where(t => t.Type != best.Type && t.ConversionPercent * 2 <= best.ConversionPercent)
                        .OrderBy(t => t.ConversionPercent).FirstOrDefault();

                    if (weaker != null)
                    {
                        var times = weaker.ConversionPercent > 0 ? Math.Round(best.ConversionPercent / weaker.ConversionPercent, 1) : 0;
                        tips.Add(times > 0
                            ? en
                                ? $"Your {Name(best.Type, true)} get {Num(times, en)}× more leads per visitor than your {Name(weaker.Type, true)} ({Num(best.ConversionPercent, en)}% against {Num(weaker.ConversionPercent, en)}%). Share them more often."
                                : $"Ihre {Name(best.Type, true)} bringen {Num(times, en)}× mehr Leads pro Besucher als Ihre {Name(weaker.Type, true)} ({Num(best.ConversionPercent, en)} % gegen {Num(weaker.ConversionPercent, en)} %). Teilen Sie sie öfter."
                            : en
                                ? $"Your {Name(best.Type, true)} turn {Num(best.ConversionPercent, en)}% of visitors into leads, your {Name(weaker.Type, true)} none yet. Share your {Name(best.Type, true)} more often."
                                : $"Ihre {Name(best.Type, true)} machen {Num(best.ConversionPercent, en)} % der Besucher zu Leads, Ihre {Name(weaker.Type, true)} noch keinen. Teilen Sie Ihre {Name(best.Type, true)} öfter.");
                    }
                }

                // 2. Articles that are read but lead nowhere.
                var articles = report.ByType.FirstOrDefault(t => t.Type == "article");
                if (articles is { Views: >= 20, Leads: 0 } && report.ByType.Any(t => t.Type != "article" && t.Leads > 0))
                    tips.Add(en
                        ? "Your articles are read but bring no leads. Add a link to one of your whitepapers or webinars inside them."
                        : "Ihre Artikel werden gelesen, bringen aber keine Leads. Verlinken Sie darin eines Ihrer Whitepaper oder Webinare.");

                // 3. A piece many people open and nobody answers.
                var stuck = rows.Where(r => r.Type != "article" && r.Views >= 20 && r.Leads == 0).OrderByDescending(r => r.Views).FirstOrDefault();
                if (stuck != null)
                    tips.Add(en
                        ? $"\"{Shorten(stuck.Title)}\" was opened {stuck.Views} times but nobody left their details. Try a clearer title or a stronger first paragraph."
                        : $"„{Shorten(stuck.Title)}“ wurde {stuck.Views}-mal geöffnet, aber niemand hat Daten hinterlassen. Versuchen Sie einen klareren Titel oder einen stärkeren ersten Absatz.");

                // 4. The trend.
                if (report.Views.ChangePercent is { } change && report.Views.Previous >= MinViewsForRule)
                {
                    if (change <= -20)
                        tips.Add(en
                            ? $"Views fell by {Num(Math.Abs(change), en)}% compared with the period before. Share your newest piece on LinkedIn or in your newsletter."
                            : $"Die Aufrufe sind um {Num(Math.Abs(change), en)} % gegenüber dem Zeitraum davor gesunken. Teilen Sie Ihren neuesten Inhalt auf LinkedIn oder im Newsletter.");
                    else if (change >= 20)
                        tips.Add(en
                            ? $"Views grew by {Num(change, en)}% compared with the period before. Keep the rhythm and publish again soon."
                            : $"Die Aufrufe sind um {Num(change, en)} % gegenüber dem Zeitraum davor gestiegen. Behalten Sie den Rhythmus bei und veröffentlichen Sie bald wieder.");
                }

                if (report.Views.Value == 0 && report.ByType.Count > 0)
                    tips.Add(en
                        ? "No one visited in this period. Share your profile link in your email signature and on your website."
                        : "In diesem Zeitraum gab es keine Besuche. Teilen Sie den Link zu Ihrem Profil in Ihrer E-Mail-Signatur und auf Ihrer Website.");
            }

            // 5. Content to publish or campaigns to book.
            if (report.ByType.Count == 0)
                tips.Add(en
                    ? "No content is published yet. Approve your first whitepaper, webinar or article to start getting visitors."
                    : "Es ist noch kein Inhalt veröffentlicht. Geben Sie Ihr erstes Whitepaper, Webinar oder Ihren ersten Artikel frei, um Besucher zu gewinnen.");
            else if (report.ByType.All(t => t.Type != "webinar"))
                tips.Add(en
                    ? "You have no webinar yet. Webinars are a strong way to get leads."
                    : "Sie haben noch kein Webinar. Webinare sind ein starker Weg zu Leads.");

            if (report.Bookings.Value == 0 && report.Leads.Value > 0)
                tips.Add(en
                    ? "Want more leads? Book a whitepaper or webinar campaign and we promote it to your target group."
                    : "Mehr Leads gewünscht? Buchen Sie eine Whitepaper- oder Webinar-Kampagne, wir bewerben sie bei Ihrer Zielgruppe.");

            return tips.Take(4).ToList();
        }

        // ───────────── words ─────────────

        public static string TypeName(string type, bool en, bool plural) => type switch
        {
            "whitepaper" => en ? (plural ? "whitepapers" : "whitepaper") : (plural ? "Whitepaper" : "Whitepaper"),
            "webinar" => en ? (plural ? "webinars" : "webinar") : (plural ? "Webinare" : "Webinar"),
            _ => en ? (plural ? "articles" : "article") : (plural ? "Artikel" : "Artikel")
        };

        private static string Num(double value, bool en) =>
            value.ToString(Math.Abs(value - Math.Round(value)) < 0.05 ? "0" : "0.0", en ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo("de-DE"));

        private static string Shorten(string title) => title.Length <= 70 ? title : title[..67] + "...";

        /// <summary>The summary used when no AI key is set or the AI fails: only the numbers, in two sentences.</summary>
        public static string FallbackSummary(PerformanceReport r, string language)
        {
            var en = language != "de";

            if (!r.Published)
                return en
                    ? "Your profile is not published yet, so there are no numbers to show. Once it is approved, visits and leads appear here."
                    : "Ihr Profil ist noch nicht veröffentlicht, daher gibt es noch keine Zahlen. Sobald es freigegeben ist, erscheinen hier Besuche und Leads.";

            var from = Pretty(r.From, en);
            var to = Pretty(r.To, en);

            var first = r.ViewsTracked
                ? en
                    ? $"Between {from} and {to} your profile and content were viewed {r.Views.Value} times{Delta(r.Views, en)}."
                    : $"Zwischen {from} und {to} wurden Ihr Profil und Ihre Inhalte {r.Views.Value}-mal aufgerufen{Delta(r.Views, en)}."
                : en
                    ? $"Between {from} and {to} visits are not counted for your platform."
                    : $"Zwischen {from} und {to} werden Besuche für Ihre Plattform nicht gezählt.";

            var second = en
                ? $"You received {r.Leads.Value} lead{(r.Leads.Value == 1 ? "" : "s")} ({r.Downloads.Value} whitepaper download{(r.Downloads.Value == 1 ? "" : "s")}) and {r.Bookings.Value} booking{(r.Bookings.Value == 1 ? "" : "s")}."
                : $"Sie erhielten {r.Leads.Value} Lead{(r.Leads.Value == 1 ? "" : "s")} ({r.Downloads.Value} Whitepaper-Download{(r.Downloads.Value == 1 ? "" : "s")}) und {r.Bookings.Value} Buchung{(r.Bookings.Value == 1 ? "" : "en")}.";

            return first + " " + second;
        }

        private static string Pretty(string iso, bool en) =>
            DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? d.ToString("d", CultureInfo.GetCultureInfo(en ? "en-GB" : "de-DE"))
                : iso;

        private static string Delta(Kpi kpi, bool en)
        {
            if (kpi.ChangePercent is not { } c) return string.Empty;
            var sign = c >= 0 ? "+" : "-";
            var text = Math.Abs(c).ToString("0.#", en ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo("de-DE"));
            return en ? $" ({sign}{text}% against the period before)" : $" ({sign}{text} % gegenüber dem Zeitraum davor)";
        }
    }
}
