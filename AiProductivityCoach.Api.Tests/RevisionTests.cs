using AiProductivityCoach.Api.AiPublishing.Media;
using AiProductivityCoach.Api.AiPublishing.Pdf;
using AiProductivityCoach.Api.AiPublishing.Review;
using SkiaSharp;
using Xunit;

namespace AiProductivityCoach.Api.Tests
{
    public class RevisionTests
    {
        // ───────────── banner ─────────────

        private static GeneratedImage Picture(int width, int height)
        {
            using var bitmap = new SKBitmap(width, height);
            bitmap.Erase(SKColors.SteelBlue);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 80);
            return new GeneratedImage(data.ToArray(), "image/jpeg", "jpg", "test", width, height);
        }

        [Fact]
        public void Banner_IsCroppedToAWideStrip_AndStaysAValidJpeg()
        {
            var banner = BannerCropper.ToBanner(Picture(1536, 1024));

            Assert.Equal(1536, banner.Width);
            Assert.Equal(384, banner.Height);
            Assert.True(ImageSignature.IsJpeg(banner.Bytes));

            using var decoded = SKBitmap.Decode(banner.Bytes);
            Assert.Equal(1536, decoded.Width);
            Assert.Equal(384, decoded.Height);
        }

        [Fact]
        public void Banner_AlreadyWideEnough_IsLeftAlone()
        {
            var wide = Picture(2000, 400);
            Assert.Same(wide, BannerCropper.ToBanner(wide));
        }

        [Fact]
        public void Banner_UnreadableBytes_AreReturnedUnchanged()
        {
            var broken = new GeneratedImage(new byte[] { 1, 2, 3 }, "image/jpeg", "jpg", "test", 10, 10);
            Assert.Same(broken, BannerCropper.ToBanner(broken));
        }

        [Fact]
        public void AdminPrompt_KeepsTheSafetyAndFormatRules()
        {
            var prompt = ProfileHeaderPlanner.FromAdminPrompt("  a modern IT control room  ");

            Assert.Contains("a modern IT control room", prompt);
            Assert.Contains("No text", prompt);
            Assert.Contains("no logos", prompt);
            Assert.Contains("panoramic", prompt);
        }

        // ───────────── invitation email ─────────────

        [Fact]
        public void Invitation_ListsTitlesAndLinks_AndEncodesThem()
        {
            var docs = new[]
            {
                new InviteDocument("whitepaper", "KI <script>alert(1)</script> im Mittelstand", "https://x.de/publisher/ai-review?content=a1"),
                new InviteDocument("webinar", "Webinar eins", "https://x.de/publisher/ai-review?content=b2"),
                new InviteDocument("article", "Ein Artikel", "https://x.de/publisher/ai-review?content=c3")
            };

            var (_, html) = InvitationMailer.Render(EmailKinds.Invitation, "de", EmailTemplates.Default(EmailKinds.Invitation, "de"),
                EmailTemplates.SampleValues(EmailKinds.Invitation, "de"), "https://x.de/i?token=1", "midrange", docs);

            Assert.Contains("Webinar eins", html);
            Assert.Contains("Ein Artikel", html);
            Assert.Contains("content=a1", html);
            Assert.DoesNotContain("<script>", html);
            Assert.Contains("&lt;script&gt;", html);
        }

        [Fact]
        public void Invitation_WithoutDocuments_HasNoDocumentBlock()
        {
            var (_, html) = InvitationMailer.Render(EmailKinds.Invitation, "de", EmailTemplates.Default(EmailKinds.Invitation, "de"),
                EmailTemplates.SampleValues(EmailKinds.Invitation, "de"), "https://x.de/i?token=1", "midrange", null);

            Assert.DoesNotContain("Für Sie vorbereitete Inhalte", html);
        }

        [Fact]
        public void MidrangeEmails_CarryTheMidrangeLogo_OthersKeepTheirOwn()
        {
            var content = EmailTemplates.Default(EmailKinds.Invitation, "de");
            var values = EmailTemplates.SampleValues(EmailKinds.Invitation, "de");

            var midrange = InvitationMailer.Render(EmailKinds.Invitation, "de", content, values, "https://x.de", "midrange").Html;
            var eyEric = InvitationMailer.Render(EmailKinds.Invitation, "de", content, values, "https://x.de", "eyeric").Html;

            Assert.Contains("/midrange-logo.png", midrange);
            Assert.DoesNotContain("/logo.png'", midrange);
            Assert.Contains("/logo.png", eyEric);
            Assert.DoesNotContain("midrange-logo", eyEric);
        }

        // ───────────── whitepaper visuals ─────────────

        private const string Body =
            "<h2>Einleitung</h2><p>Laut Studie nutzen 73 % der Unternehmen bereits KI im Alltag. Die Kosten sanken um 40 Prozent innerhalb von 2 Jahren.</p>" +
            "<h2>Markt</h2><p>Der Markt wächst auf 2,5 Mrd. € bis 2030, und 12,5 % der Betriebe planen Investitionen.</p>" +
            "<h2>Fazit</h2><p>Kurz gesagt lohnt es sich zu starten, ohne Zahlen.</p>" +
            "<h2>Quellen</h2><ol><li>[S1] <a href=\"https://example.com\">Quelle mit 99 % Zahl</a></li></ol>";

        [Fact]
        public void Facts_AreTakenOnlyFromTheText_AndSourcesAreIgnored()
        {
            var paragraphs = new[]
            {
                "Laut Studie nutzen 73 % der Unternehmen bereits KI im Alltag. Die Kosten sanken um 40 Prozent innerhalb von 2 Jahren.",
                "Der Markt wächst auf 2,5 Mrd. € bis 2030, und 12,5 % der Betriebe planen Investitionen."
            };

            var facts = WhitepaperVisuals.ExtractFacts(paragraphs);

            Assert.Contains(facts, f => f.Value == "73 %" && f.Percent == 73);
            Assert.Contains(facts, f => f.Value == "40 %" && f.Percent == 40);
            Assert.Contains(facts, f => f.Value == "12,5 %" && f.Percent == 12.5);
            Assert.All(facts, f => Assert.Contains(f.Value.Split(' ')[0], f.Label.Replace("Prozent", "")));
        }

        [Fact]
        public void Facts_NoNumbers_GiveNothing() =>
            Assert.Empty(WhitepaperVisuals.ExtractFacts(new[] { "Dieser Absatz enthält keinerlei Zahlen und nur normalen Text." }));

        [Fact]
        public void Numbers_ParseGermanAndEnglishStyles()
        {
            Assert.True(WhitepaperVisuals.TryParseNumber("12,5", out var a)); Assert.Equal(12.5, a);
            Assert.True(WhitepaperVisuals.TryParseNumber("12.5", out var b)); Assert.Equal(12.5, b);
            Assert.True(WhitepaperVisuals.TryParseNumber("1.250", out var c)); Assert.Equal(1250, c);
            Assert.True(WhitepaperVisuals.TryParseNumber("73", out var d)); Assert.Equal(73, d);
        }

        [Fact]
        public void Roadmap_DropsTheSourcesHeading()
        {
            var steps = WhitepaperVisuals.RoadmapSteps(new[] { "Einleitung", "Markt", "Fazit", "Quellen" });
            Assert.Equal(new[] { "Einleitung", "Markt", "Fazit" }, steps);
        }

        [Fact]
        public void Pdf_WithFiguresAndSections_RendersValidPdf()
        {
            var bytes = WhitepaperPdfService.Generate(new WhitepaperPdfRequest(
                "Astra Soft Digital", "KI im Mittelstand", Body, null, null, false));

            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
            Assert.True(bytes.Length > 2000);
        }
    }
}

namespace AiProductivityCoach.Api.Tests
{
    public class BannerSceneTests
    {
        [Fact]
        public void Question_ContainsTheCompanysOwnFacts()
        {
            var brief = new BannerBrief("IGS Systemmanagement", "ERP auf IBM i", "Modulare ERP-Software", "Seit 40 Jahren ERP.",
                new[] { "IBM-i-Modernisierung" }, new[] { "ERP" }, new[] { "Warenwirtschaft" }, new[] { "Industrie" }, new[] { "IGS ERP" });

            var user = BannerSceneWriter.BuildUser(brief);

            Assert.Contains("IGS Systemmanagement", user);
            Assert.Contains("IBM-i-Modernisierung", user);
            Assert.Contains("Warenwirtschaft", user);
            Assert.Contains("IGS ERP", user);
        }

        [Fact]
        public void Instructions_ForbidGenericPicturesAndText()
        {
            Assert.Contains("generic", BannerSceneWriter.System);
            Assert.Contains("No text", BannerSceneWriter.System);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("not json")]
        [InlineData("{\"scene\":\"too short\"}")]
        [InlineData("{\"other\":\"x\"}")]
        public void BadAnswers_AreRejected(string? json) => Assert.Null(BannerSceneWriter.ParseScene(json));

        [Fact]
        public void GoodAnswer_IsUsedAndWrapped()
        {
            var scene = BannerSceneWriter.ParseScene("{\"scene\":\"A bright data centre aisle with IBM Power servers in racks, cool blue light, wide view.\"}");

            Assert.NotNull(scene);
            var prompt = ProfileHeaderPlanner.FromScene(scene!);
            Assert.Contains("IBM Power servers", prompt);
            Assert.Contains("No text", prompt);
        }
    }
}
