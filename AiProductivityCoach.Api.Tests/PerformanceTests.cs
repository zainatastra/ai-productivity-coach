using AiProductivityCoach.Api.AiPublishing.Analytics;
using Xunit;

namespace AiProductivityCoach.Api.Tests
{
    public class PerformanceTests
    {
        private static readonly DateTime From = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime To = new(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);

        private static DayStats Day(DateTime date, long profile, params (string Key, long Views)[] pieces) =>
            new(StatsStore.DayKey(date), profile, pieces.ToDictionary(p => p.Key, p => p.Views));

        private static readonly PieceInfo Webinar = new("w1", "webinar", "Live demo");
        private static readonly PieceInfo Paper = new("p1", "whitepaper", "Guide");
        private static readonly PieceInfo Article = new("a1", "article", "Blog post");

        private static PerformanceReport Report(
            IReadOnlyList<DayStats>? days = null, IReadOnlyList<LeadEvent>? leads = null, IReadOnlyList<BookingEvent>? bookings = null,
            IReadOnlyList<PieceInfo>? pieces = null, bool tracked = true, bool published = true, string lang = "en") =>
            PerformanceAnalyzer.Build("p", "Acme", From, To, pieces ?? new[] { Webinar, Paper, Article },
                days ?? Array.Empty<DayStats>(), leads ?? Array.Empty<LeadEvent>(), bookings ?? Array.Empty<BookingEvent>(), tracked, published, lang);

        [Fact]
        public void Change_IsAPercentage_AndEmptyWhenThereIsNothingBefore()
        {
            Assert.Equal(50, PerformanceAnalyzer.Compare(15, 10).ChangePercent);
            Assert.Equal(-20, PerformanceAnalyzer.Compare(8, 10).ChangePercent);
            Assert.Null(PerformanceAnalyzer.Compare(5, 0).ChangePercent);
        }

        [Fact]
        public void Rate_IsLeadsPer100Views_AndNeverDividesByZero()
        {
            Assert.Equal(5, PerformanceAnalyzer.Rate(5, 100));
            Assert.Equal(0, PerformanceAnalyzer.Rate(3, 0));
            Assert.Equal(100, PerformanceAnalyzer.Rate(9, 4)); // never more than every view
        }

        [Fact]
        public void Views_AreCountedForThePeriod_AgainstThePeriodBefore()
        {
            var days = new[]
            {
                Day(new DateTime(2026, 10, 10), 5, ("post_a1", 5)),              // previous period: 10
                Day(new DateTime(2026, 11, 3), 10, ("post_a1", 10)),              // this period: 20
                Day(new DateTime(2026, 11, 4), 5, ("whitepaper_p1", 5)),          // + 10 = 30
                Day(new DateTime(2025, 1, 1), 99)                                 // far outside: ignored
            };

            var report = Report(days);

            Assert.Equal(30, report.Views.Value);
            Assert.Equal(10, report.Views.Previous);
            Assert.Equal(200, report.Views.ChangePercent);
            Assert.Equal(15, report.ProfileViews.Value);
        }

        [Fact]
        public void Series_HasEveryDayOfThePeriod_EvenQuietOnes()
        {
            var report = Report(new[] { Day(new DateTime(2026, 11, 3), 4) });

            Assert.Equal(30, report.Series.Count);
            Assert.Equal("2026-11-01", report.Series[0].Day);
            Assert.Equal(4, report.Series[2].Views);
            Assert.Equal(0, report.Series[10].Views);
        }

        [Fact]
        public void Leads_AreSplitIntoDownloads_AndCountedPerPiece()
        {
            var leads = new[]
            {
                new LeadEvent("p1", "whitepaper", new DateTime(2026, 11, 5)),
                new LeadEvent("p1", "whitepaper", new DateTime(2026, 11, 6)),
                new LeadEvent("w1", "webinar", new DateTime(2026, 11, 7)),
                new LeadEvent("w1", "webinar", new DateTime(2026, 10, 7))          // before the period
            };

            var report = Report(leads: leads, days: new[] { Day(new DateTime(2026, 11, 2), 0, ("whitepaper_p1", 10), ("webinar_w1", 10)) });

            Assert.Equal(3, report.Leads.Value);
            Assert.Equal(1, report.Leads.Previous);
            Assert.Equal(2, report.Downloads.Value);
            Assert.Equal("Guide", report.TopPieces[0].Title);
            Assert.Equal(20, report.TopPieces[0].ConversionPercent);
        }

        [Fact]
        public void Bookings_AreCountedInThePeriod()
        {
            var report = Report(bookings: new[] { new BookingEvent(new DateTime(2026, 11, 9), 5000), new BookingEvent(new DateTime(2026, 9, 9), 5000) });

            Assert.Equal(1, report.Bookings.Value);
        }

        [Fact]
        public void Tip_NamesTheTypeThatConvertsBetter()
        {
            var days = new[] { Day(new DateTime(2026, 11, 2), 0, ("webinar_w1", 50), ("whitepaper_p1", 50)) };
            var leads = Enumerable.Range(0, 6).Select(i => new LeadEvent("w1", "webinar", new DateTime(2026, 11, 3)))
                .Append(new LeadEvent("p1", "whitepaper", new DateTime(2026, 11, 3))).ToList();

            var tip = Report(days, leads).Tips.First();

            Assert.Contains("webinars get 6× more leads", tip);
            Assert.Contains("whitepapers", tip);
        }

        [Fact]
        public void Tip_ArticlesThatBringNoLeads_AndAStuckPiece()
        {
            var days = new[] { Day(new DateTime(2026, 11, 2), 0, ("post_a1", 40), ("whitepaper_p1", 30), ("webinar_w1", 12)) };
            var leads = new[] { new LeadEvent("w1", "webinar", new DateTime(2026, 11, 3)) };

            var tips = Report(days, leads).Tips;

            Assert.Contains(tips, t => t.Contains("articles are read but bring no leads"));
            Assert.Contains(tips, t => t.Contains("\"Guide\" was opened 30 times"));
        }

        [Fact]
        public void Tip_FallingViews_AreCalledOut()
        {
            var days = new[] { Day(new DateTime(2026, 10, 10), 50), Day(new DateTime(2026, 11, 10), 20) };

            Assert.Contains(Report(days).Tips, t => t.Contains("Views fell by 60%"));
        }

        [Fact]
        public void Tips_AreGerman_WhenAsked_AndNeverMoreThanFour()
        {
            var tips = Report(lang: "de").Tips;

            Assert.All(tips, t => Assert.DoesNotContain("Share", t));
            Assert.InRange(tips.Count, 1, 4);
        }

        [Fact]
        public void NothingPublished_GivesTheFirstStepsTip_AndNoViewTips()
        {
            var report = Report(pieces: Array.Empty<PieceInfo>());

            Assert.Contains(report.Tips, t => t.Contains("No content is published yet"));
        }

        [Fact]
        public void WithoutViewTracking_NoViewTipsAreMade_AndTheSummarySaysSo()
        {
            var report = Report(tracked: false);

            Assert.DoesNotContain(report.Tips, t => t.Contains("visited") || t.Contains("Views"));
            Assert.Contains("not counted", report.Summary);
        }

        [Fact]
        public void UnpublishedProfile_ExplainsItself()
        {
            Assert.Contains("not published yet", Report(published: false).Summary);
        }

        [Fact]
        public void Summary_UsesOnlyTheRealNumbers()
        {
            var report = Report(new[] { Day(new DateTime(2026, 11, 2), 7) },
                new[] { new LeadEvent("p1", "whitepaper", new DateTime(2026, 11, 3)) });

            Assert.Contains("viewed 7 times", report.Summary);
            Assert.Contains("1 lead (1 whitepaper download)", report.Summary);
        }

        [Fact]
        public void PreviousMonth_IsTheCalendarMonthBefore()
        {
            var (from, to) = ReportDelivery.PreviousMonth(new DateTime(2027, 1, 15, 8, 0, 0, DateTimeKind.Utc));
            Assert.Equal(new DateTime(2026, 12, 1), from);
            Assert.Equal(new DateTime(2026, 12, 31), to);

            var (f2, t2) = ReportDelivery.PreviousMonth(new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
            Assert.Equal(new DateTime(2026, 2, 1), f2);
            Assert.Equal(new DateTime(2026, 2, 28), t2);
            Assert.Equal("202602", ReportDelivery.MonthKey(f2));
        }

        [Theory]
        [InlineData("abcDEF123_-", true)]
        [InlineData("a/b", false)]
        [InlineData("a.b", false)]
        [InlineData("", false)]
        [InlineData("x y", false)]
        public void PieceIds_AreChecked_SoNoOneCanWriteOddFieldNames(string id, bool ok) =>
            Assert.Equal(ok, StatsStore.IsSafeId(id));

        [Fact]
        public void TrackKinds_AcceptOnlyKnownPages()
        {
            Assert.True(TrackKinds.IsValid("profile"));
            Assert.True(TrackKinds.IsPiece("post"));
            Assert.False(TrackKinds.IsValid("admin"));
            Assert.False(TrackKinds.IsPiece("profile"));
            Assert.Equal("article", TrackKinds.ReportType("post"));
        }

        [Fact]
        public void Pdf_IsMadeInBothLanguages()
        {
            var days = new[] { Day(new DateTime(2026, 11, 2), 7, ("webinar_w1", 12)) };
            var leads = new[] { new LeadEvent("w1", "webinar", new DateTime(2026, 11, 3)) };

            foreach (var lang in new[] { "en", "de" })
            {
                var pdf = PerformanceReportPdf.Generate(Report(days, leads, lang: lang), "EY ERIC", null, "#1F2937", lang);
                Assert.True(pdf.Length > 1500);
                Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
            }

            var empty = PerformanceReportPdf.Generate(Report(published: false), "MIDRANGE", null, "#1F2937", "en");
            Assert.True(empty.Length > 1000);
        }
    }
}
