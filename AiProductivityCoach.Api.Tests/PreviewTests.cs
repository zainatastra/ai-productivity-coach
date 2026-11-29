using System.Text.Json;
using Google.Cloud.Firestore;
using AiProductivityCoach.Api.AiPublishing.Preview;
using Xunit;

namespace AiProductivityCoach.Api.Tests
{
    public class PreviewTokenTests
    {
        private static readonly byte[] Key = PreviewToken.DeriveKey("a-secret-the-server-holds");
        private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

        private static PreviewClaims Claims(long? expires = null, long epoch = 0) =>
            new("provider-1", "uid-9", "midrange", expires ?? Now.AddDays(10).ToUnixTimeSeconds(), epoch);

        [Fact]
        public void ARoundTrip_GivesBackTheSameClaims()
        {
            var claims = Claims(epoch: 3);
            var read = PreviewToken.Read(Key, PreviewToken.Create(Key, claims), Now);

            Assert.Equal(claims, read);
        }

        [Fact]
        public void ATokenSignedWithAnotherKey_IsRefused()
        {
            var token = PreviewToken.Create(PreviewToken.DeriveKey("another-secret"), Claims());

            Assert.Null(PreviewToken.Read(Key, token, Now));
        }

        [Fact]
        public void AnExpiredToken_IsRefused()
        {
            var token = PreviewToken.Create(Key, Claims(expires: Now.AddSeconds(-1).ToUnixTimeSeconds()));

            Assert.Null(PreviewToken.Read(Key, token, Now));
        }

        [Fact]
        public void ATokenIsValidUpToItsExpiry()
        {
            var token = PreviewToken.Create(Key, Claims(expires: Now.AddSeconds(5).ToUnixTimeSeconds()));

            Assert.NotNull(PreviewToken.Read(Key, token, Now));
        }

        [Fact]
        public void ChangingAnythingInTheToken_IsRefused()
        {
            var token = PreviewToken.Create(Key, Claims());
            var parts = token.Split('.');

            // A different payload with the old signature: someone trying to point the link at another company.
            var forged = PreviewToken.Create(Key, Claims() with { ProviderId = "provider-2" }).Split('.')[0] + "." + parts[1];
            Assert.Null(PreviewToken.Read(Key, forged, Now));

            // A flipped character in the signature.
            var flipped = parts[0] + "." + (parts[1][0] == 'A' ? "B" : "A") + parts[1][1..];
            Assert.Null(PreviewToken.Read(Key, flipped, Now));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("abc")]
        [InlineData("a.b")]
        [InlineData("a.b.c")]
        [InlineData("!!!.???")]
        public void NonsenseIsRefused_WithoutCrashing(string? token) =>
            Assert.Null(PreviewToken.Read(Key, token, Now));

        [Fact]
        public void AnOversizedToken_IsRefused() =>
            Assert.Null(PreviewToken.Read(Key, new string('a', 700) + "." + new string('b', 20), Now));

        [Fact]
        public void AnUnknownPlatformInsideAValidlySignedToken_IsRefused()
        {
            var token = PreviewToken.Create(Key, Claims() with { Platform = "twitter" });

            Assert.Null(PreviewToken.Read(Key, token, Now));
        }

        [Fact]
        public void TheEpochTravelsWithTheToken_SoRaisingItCanCancelOldLinks()
        {
            var old = PreviewToken.Read(Key, PreviewToken.Create(Key, Claims(epoch: 1)), Now)!;
            var fresh = PreviewToken.Read(Key, PreviewToken.Create(Key, Claims(epoch: 2)), Now)!;

            Assert.NotEqual(old.Epoch, fresh.Epoch);
        }

        [Fact]
        public void TheKeyDependsOnTheSecret()
        {
            Assert.Equal(PreviewToken.DeriveKey("same"), PreviewToken.DeriveKey("same"));
            Assert.NotEqual(PreviewToken.DeriveKey("same"), PreviewToken.DeriveKey("different"));
        }
    }

    public class PreviewPieceTests
    {
        private static (string, IDictionary<string, object>) Piece(string id, string type, string status, string[]? platforms = null, long current = 1, long? approved = null)
        {
            var data = new Dictionary<string, object> { ["type"] = type, ["status"] = status, ["currentVersion"] = current };
            if (approved != null) data["approvedVersion"] = approved.Value;
            if (platforms != null) data["reviewPlatforms"] = platforms.Cast<object>().ToList();
            return (id, data);
        }

        [Fact]
        public void OnlyPiecesOfTheContactsPlatformAreShown()
        {
            var pieces = new[]
            {
                Piece("a", "article", "approved", new[] { "midrange" }),
                Piece("b", "whitepaper", "company_review", new[] { "eyeric" }),
                Piece("c", "webinar", "published", new[] { "eyeric", "midrange" })
            };

            var shown = PreviewPieces.Select(pieces, "midrange");

            Assert.Equal(new[] { "a", "c" }, shown.Select(p => p.Id));
        }

        [Fact]
        public void APieceWithoutAPlatform_IsNeverShown() =>
            Assert.Empty(PreviewPieces.Select(new[] { Piece("a", "article", "approved") }, "midrange"));

        [Theory]
        [InlineData("draft")]
        [InlineData("archived")]
        [InlineData("unpublished")]
        public void PiecesThatWereNeverHandedOverOrAreOffline_AreNotShown(string status) =>
            Assert.Empty(PreviewPieces.Select(new[] { Piece("a", "article", status, new[] { "midrange" }) }, "midrange"));

        [Fact]
        public void EachPieceCarriesItsMarker()
        {
            var shown = PreviewPieces.Select(new[]
            {
                Piece("live", "article", "approved", new[] { "midrange" }, 2, 2),
                Piece("new", "whitepaper", "company_review", new[] { "midrange" }),
                Piece("edit", "webinar", "published", new[] { "midrange" }, 3, 2)
            }, "midrange").ToDictionary(p => p.Id, p => p.Marker);

            Assert.Equal("live", shown["live"]);
            Assert.Equal("unapproved", shown["new"]);
            Assert.Equal("pending_changes", shown["edit"]);
        }

        [Fact]
        public void CountsArePerType_WithTheNotApprovedOnesSeparate()
        {
            var shown = PreviewPieces.Select(new[]
            {
                Piece("a1", "article", "approved", new[] { "midrange" }, 2, 2),
                Piece("a2", "article", "company_review", new[] { "midrange" }),
                Piece("w1", "whitepaper", "published", new[] { "midrange" }, 3, 2)
            }, "midrange");

            var counts = PreviewPieces.Count(shown);

            Assert.Equal(new PreviewCount(2, 1), counts["article"]);
            Assert.Equal(new PreviewCount(1, 1), counts["whitepaper"]);
            Assert.False(counts.ContainsKey("webinar"));
        }
    }

    public class PreviewPayloadTests
    {
        private static PreviewPiece Piece(string type = "whitepaper")
        {
            var data = new Dictionary<string, object>
            {
                ["type"] = type, ["status"] = "company_review", ["title"] = "Titel", ["subtitle"] = "Untertitel",
                ["excerpt"] = "Kurz", ["bodyHtml"] = "<p>Text</p>", ["coverUrl"] = "https://img/x.png", ["wordCount"] = 120L,
                ["currentVersion"] = 2L, ["updatedAt"] = Timestamp.FromDateTime(new DateTime(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc)),
                // internal data that must never reach the page
                ["notes"] = "internal AI note", ["quality"] = new Dictionary<string, object> { ["state"] = "ok" },
                ["model"] = "claude", ["llmProvider"] = "anthropic", ["createdBy"] = "uid-admin", ["sources"] = new List<object> { "x" }, ["platforms"] = "x"
            };

            return new PreviewPiece("piece-1", data, "unapproved", new List<string> { "midrange" });
        }

        [Fact]
        public void APieceCarriesWhatThePageDisplays()
        {
            var json = PreviewPayload.Piece(Piece(), "https://site/publisher/ai-review");

            Assert.Equal("piece-1", json["id"]);
            Assert.Equal("Titel", json["title"]);
            Assert.Equal("<p>Text</p>", json["bodyHtml"]);
            Assert.Equal("unapproved", json["marker"]);
            Assert.Equal(true, json["canBook"]);
            Assert.Equal("https://site/publisher/ai-review?content=piece-1", json["reviewUrl"]);
            Assert.Equal("2026-11-30T10:00:00.0000000Z", json["updatedAt"]);
        }

        [Fact]
        public void InternalFieldsNeverLeakIntoThePage()
        {
            var text = JsonSerializer.Serialize(PreviewPayload.Piece(Piece(), "https://site/x"));

            foreach (var secret in new[] { "internal AI note", "anthropic", "uid-admin", "\"notes\"", "\"quality\"", "\"model\"", "\"sources\"", "\"createdBy\"" })
                Assert.DoesNotContain(secret, text);
        }

        [Theory]
        [InlineData("whitepaper", true)]
        [InlineData("webinar", true)]
        [InlineData("article", false)]
        public void OnlyWhitepapersAndWebinarsCanBeBooked(string type, bool canBook) =>
            Assert.Equal(canBook, PreviewPayload.Piece(Piece(type), "https://site/x")["canBook"]);

        [Fact]
        public void ThePieceIdIsEncodedInTheReviewLink()
        {
            var piece = Piece() with { Id = "a b&c" };

            Assert.Equal("https://site/r?content=a%20b%26c", PreviewPayload.Piece(piece, "https://site/r")["reviewUrl"]);
        }

        [Fact]
        public void TheCompanyShowsOnlyProfileFields_NotInternalOnes()
        {
            var provider = new Dictionary<string, object>
            {
                ["name"] = "Astra", ["website"] = "https://astra.example", ["logoUrl"] = "https://l/x.png", ["headerImageUrl"] = "https://h/x.png",
                ["createdBy"] = "uid-admin", ["previewTokenHash"] = "secret-hash", ["eyEricCompanyId"] = "c1"
            };

            var json = PreviewPayload.Company(provider);
            var text = JsonSerializer.Serialize(json);

            Assert.Equal("Astra", json["name"]);
            Assert.Equal("https://l/x.png", json["logoUrl"]);
            foreach (var secret in new[] { "uid-admin", "secret-hash", "c1", "createdBy" })
                Assert.DoesNotContain(secret, text);
        }

        [Fact]
        public void TheWholePayloadTurnsIntoJsonWithoutTrouble()
        {
            var payload = new Dictionary<string, object?>
            {
                ["company"] = PreviewPayload.Company(new Dictionary<string, object> { ["name"] = "Astra" }),
                ["pieces"] = new List<Dictionary<string, object?>> { PreviewPayload.Piece(Piece(), "https://site/x") },
                ["counts"] = PreviewPieces.Count(new[] { Piece() }).ToDictionary(p => p.Key, p => (object?)new { total = p.Value.Total, notApproved = p.Value.NotApproved })
            };

            var text = JsonSerializer.Serialize(payload);

            Assert.Contains("\"notApproved\":1", text);
            Assert.Contains("\"title\":\"Titel\"", text);
        }
    }
}
