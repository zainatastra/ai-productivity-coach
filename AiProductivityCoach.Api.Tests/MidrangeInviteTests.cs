using AiProductivityCoach.Api.AiPublishing.Preview;
using Xunit;

namespace AiProductivityCoach.Api.Tests
{
    public class MidrangeInviteTests
    {
        [Theory]
        [InlineData("https://midrange.example", "abc", "https://midrange.example/ai-einladung/?token=abc")]
        [InlineData("https://midrange.example/", "abc", "https://midrange.example/ai-einladung/?token=abc")]
        public void TheInviteAddress_PointsToTheAccountScreenOnTheMidrangeSite(string site, string token, string expected) =>
            Assert.Equal(expected, MidrangePreviewService.BuildInviteUrl(site, token));

        [Fact]
        public void TheInviteAddress_EscapesTheToken() =>
            Assert.Equal("https://m.example/ai-einladung/?token=a%2Bb%2Fc%3Dd",
                MidrangePreviewService.BuildInviteUrl("https://m.example", "a+b/c=d"));
    }
}
