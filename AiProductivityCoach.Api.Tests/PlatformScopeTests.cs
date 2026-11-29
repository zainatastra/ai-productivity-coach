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
        [InlineData(new[] { "midrange" }, new[] { "midrange" }, true)]
        [InlineData(new[] { "midrange" }, new[] { "eyeric" }, false)]           // a different platform: hidden
        [InlineData(new[] { "eyeric" }, new[] { "midrange" }, false)]           // and the other way round
        [InlineData(new[] { "eyeric", "midrange" }, new[] { "midrange" }, true)] // a piece for both platforms
        [InlineData(new[] { "eyeric", "midrange" }, new[] { "eyeric" }, true)]
        [InlineData(new string[0], new[] { "eyeric" }, false)]                  // no platform on the piece: hidden from everyone
        [InlineData(new string[0], new[] { "midrange" }, false)]
        [InlineData(new string[0], new string[0], false)]
        [InlineData(new[] { "midrange" }, new string[0], false)]                // a contact without any platform sees nothing
        public void AContactSeesAPieceOnlyWhenItBelongsToTheirPlatform(string[] piece, string[] member, bool visible) =>
            Assert.Equal(visible, PlatformScope.IsVisible(piece, member));

        [Fact]
        public void APieceOnOnePlatform_IsNeverSeenByTheOtherPlatformsContact()
        {
            var midrangeOnly = new[] { "midrange" };

            Assert.True(PlatformScope.IsVisible(midrangeOnly, new[] { "midrange" }));
            Assert.False(PlatformScope.IsVisible(midrangeOnly, new[] { "eyeric" }));
            Assert.False(PlatformScope.ShouldReceive(midrangeOnly, new[] { "eyeric" }));   // and does not get the email either
        }
    }

    public class OnePlatformPerPersonTests
    {
        [Theory]
        [InlineData(new string[0], "midrange", false)]                 // holds nothing yet: free to be invited
        [InlineData(new[] { "midrange" }, "midrange", false)]          // same platform again (another provider): fine
        [InlineData(new[] { "eyeric" }, "midrange", true)]             // already on EY ERIC: cannot also be on MIDRANGE
        [InlineData(new[] { "midrange" }, "eyeric", true)]             // ...and the other way round
        [InlineData(new[] { "eyeric", "midrange" }, "eyeric", true)]   // anything that is not the invited platform conflicts
        [InlineData(new[] { "EYERIC" }, "eyeric", false)]              // case does not matter
        public void ApersonBelongsToOnePlatform(string[] held, string invited, bool conflicts) =>
            Assert.Equal(conflicts, PlatformScope.ConflictsWithHeld(held, invited));
    }

    public class HandoverChoiceTests
    {
        private static bool SentToEyEric(string p) => p == "eyeric";                 // sent to EY ERIC only
        private static bool SentToBoth(string p) => p is "eyeric" or "midrange";

        [Fact]
        public void NamingNothing_WhenSentToExactlyOnePlatform_UsesThatOne()
        {
            var result = PlatformScope.ChooseHandover(null, SentToEyEric);

            Assert.True(result.Ok);
            Assert.Equal(new[] { "eyeric" }, result.Platforms);
        }

        [Fact]
        public void NamingNothing_WhenSentToBoth_MustBeChosen()
        {
            var result = PlatformScope.ChooseHandover(Array.Empty<string>(), SentToBoth);

            Assert.False(result.Ok);
            Assert.Equal("platform_required", result.Code);
        }

        [Fact]
        public void NamingNothing_WhenSentToNothing_IsRefused() =>
            Assert.Equal("no_platform_sent", PlatformScope.ChooseHandover(null, _ => false).Code);

        [Fact]
        public void AChosenPlatformThatWasSent_IsAccepted() =>
            Assert.Equal(new[] { "midrange" }, PlatformScope.ChooseHandover(new[] { "MidRange" }, SentToBoth).Platforms);

        [Fact]
        public void APlatformTheProfileWasNotSentTo_IsRefused()
        {
            var result = PlatformScope.ChooseHandover(new[] { "midrange" }, SentToEyEric);

            Assert.False(result.Ok);
            Assert.Equal("not_sent_to_platform", result.Code);
        }

        [Fact]
        public void AnUnknownPlatform_IsRefused() =>
            Assert.Equal("invalid_platform", PlatformScope.ChooseHandover(new[] { "twitter" }, SentToEyEric).Code);

        [Fact]
        public void BlankEntriesAreIgnored() =>
            Assert.Equal(new[] { "eyeric" }, PlatformScope.ChooseHandover(new[] { "", " " }, SentToEyEric).Platforms);

        [Fact]
        public void SettingPlatformsDirectly_CanClearThemToHideAPiece()
        {
            var result = PlatformScope.ChooseAssignment(Array.Empty<string>(), SentToBoth);

            Assert.True(result.Ok);
            Assert.Empty(result.Platforms);
        }

        [Fact]
        public void SettingPlatformsDirectly_StillRefusesUnsentOrUnknownOnes()
        {
            Assert.Equal("not_sent_to_platform", PlatformScope.ChooseAssignment(new[] { "midrange" }, SentToEyEric).Code);
            Assert.Equal("invalid_platform", PlatformScope.ChooseAssignment(new[] { "twitter" }, SentToEyEric).Code);
            Assert.Equal(new[] { "eyeric", "midrange" }, PlatformScope.ChooseAssignment(new[] { "midrange", "eyeric" }, SentToBoth).Platforms);
        }
    }
}
