using AiProductivityCoach.Api.AiPublishing.Review;
using Xunit;

namespace AiProductivityCoach.Api.Tests
{
    public class MemberPlatformTests
    {
        private static Dictionary<string, object> Member(string? legacy = null, params string[] platforms)
        {
            var data = new Dictionary<string, object>();
            if (legacy != null) data["platform"] = legacy;
            if (platforms.Length > 0) data["platforms"] = platforms.Cast<object>().ToList();
            return data;
        }

        [Fact]
        public void ReadsTheListOfPlatforms() =>
            Assert.Equal(new[] { "eyeric", "midrange" }, PlatformScope.MemberPlatforms(Member(null, "midrange", "eyeric")));

        [Fact]
        public void AnOlderEntryWithOnePlatformFieldStillWorks() =>
            Assert.Equal(new[] { "midrange" }, PlatformScope.MemberPlatforms(Member("midrange")));

        [Fact]
        public void TheListWinsOverTheOlderField() =>
            Assert.Equal(new[] { "eyeric" }, PlatformScope.MemberPlatforms(Member("midrange", "eyeric")));

        [Fact]
        public void UnknownAndDuplicatePlatforms_AreIgnored() =>
            Assert.Equal(new[] { "eyeric" }, PlatformScope.MemberPlatforms(Member(null, "eyeric", "EyEric", "twitter", "")));

        [Fact]
        public void NothingValid_MeansNoPlatform() =>
            Assert.Empty(PlatformScope.MemberPlatforms(Member("nonsense")));

        [Theory]
        [InlineData("midrange", new[] { "eyeric", "midrange" })]
        [InlineData("eyeric", new[] { "eyeric" })]       // already there: unchanged
        [InlineData("twitter", new[] { "eyeric" })]      // unknown: unchanged
        [InlineData(null, new[] { "eyeric" })]
        public void AddingAPlatformKeepsTheOnesTheyAlreadyHave(string? add, string[] expected) =>
            Assert.Equal(expected, PlatformScope.Merge(new[] { "eyeric" }, add));

        [Fact]
        public void AddingToNobody_StartsTheList() =>
            Assert.Equal(new[] { "midrange" }, PlatformScope.Merge(Array.Empty<string>(), "midrange"));
    }

    public class PiecePlatformTests
    {
        private static Dictionary<string, object> Piece(string[]? review = null, (string Platform, long Version)[]? published = null)
        {
            var data = new Dictionary<string, object>();
            if (review != null) data["reviewPlatforms"] = review.Cast<object>().ToList();
            if (published != null) data["publishedVersions"] = published.ToDictionary(p => p.Platform, p => (object)p.Version);
            return data;
        }

        [Fact]
        public void APieceHandedOverForOnePlatform_BelongsToIt() =>
            Assert.Equal(new[] { "midrange" }, PlatformScope.PiecePlatforms(Piece(new[] { "midrange" })));

        [Fact]
        public void APieceAlsoBelongsToThePlatformsItWasPublishedTo() =>
            Assert.Equal(new[] { "eyeric", "midrange" },
                PlatformScope.PiecePlatforms(Piece(new[] { "midrange" }, new[] { ("eyeric", 2L) })));

        [Fact]
        public void ANeverPublishedPlatform_DoesNotCount() =>
            Assert.Empty(PlatformScope.PiecePlatforms(Piece(null, new[] { ("eyeric", 0L) })));

        [Fact]
        public void APieceWithNoInformation_BelongsToNoPlatform() =>
            Assert.Empty(PlatformScope.PiecePlatforms(Piece()));
    }

    public class VisibilityTests
    {
        [Theory]
        [InlineData(new string[0], new[] { "eyeric" }, true)]                   // belongs to no platform: everybody sees it
        [InlineData(new string[0], new string[0], true)]
        [InlineData(new[] { "midrange" }, new[] { "midrange" }, true)]
        [InlineData(new[] { "midrange" }, new[] { "eyeric" }, false)]           // a different platform: hidden
        [InlineData(new[] { "midrange" }, new string[0], false)]                // no platform at all: only unscoped pieces
        [InlineData(new[] { "eyeric", "midrange" }, new[] { "midrange" }, true)]
        [InlineData(new[] { "midrange" }, new[] { "eyeric", "midrange" }, true)] // holds both: sees both
        public void AContactSeesAPieceOnlyWhenTheyShareAPlatformWithIt(string[] piece, string[] member, bool visible) =>
            Assert.Equal(visible, PlatformScope.IsVisible(piece, member));
    }

    public class HandoverChoiceTests
    {
        private static bool Sent(string p) => p == "eyeric";   // the profile was sent to EY ERIC only

        [Fact]
        public void NamingNothing_UsesThePlatformsTheProfileWasSentTo()
        {
            var result = PlatformScope.ChooseHandover(null, Sent);

            Assert.True(result.Ok);
            Assert.Equal(new[] { "eyeric" }, result.Platforms);
        }

        [Fact]
        public void NamingNothing_WhenNothingWasSent_MeansNoPlatform()
        {
            var result = PlatformScope.ChooseHandover(Array.Empty<string>(), _ => false);

            Assert.True(result.Ok);
            Assert.Empty(result.Platforms);
        }

        [Fact]
        public void AChosenPlatformThatWasSent_IsAccepted() =>
            Assert.Equal(new[] { "eyeric" }, PlatformScope.ChooseHandover(new[] { "EyEric" }, Sent).Platforms);

        [Fact]
        public void APlatformTheProfileWasNotSentTo_IsRefused()
        {
            var result = PlatformScope.ChooseHandover(new[] { "midrange" }, Sent);

            Assert.False(result.Ok);
            Assert.Equal("not_sent_to_platform", result.Code);
        }

        [Fact]
        public void AnUnknownPlatform_IsRefused() =>
            Assert.Equal("invalid_platform", PlatformScope.ChooseHandover(new[] { "twitter" }, Sent).Code);

        [Fact]
        public void BlankEntriesAreIgnored() =>
            Assert.Equal(new[] { "eyeric" }, PlatformScope.ChooseHandover(new[] { "", " " }, Sent).Platforms);
    }
}
