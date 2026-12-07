using AiProductivityCoach.Api.AiPublishing.Review;
using Xunit;

namespace AiProductivityCoach.Api.Tests
{
    public class MidrangeMailBrandTests
    {
        private static EmailSettings Settings(string name) => new(name, "auth@example.com",
            new Dictionary<string, SenderOverride>(), new Dictionary<string, Dictionary<string, object>>());

        [Fact]
        public void Midrange_mail_is_sent_as_MIDRANGE_even_when_the_shared_name_is_another_platform()
        {
            var sender = EmailTemplateStore.ResolveSender(Settings("Ey Eric!"), "midrange");
            Assert.Equal("MIDRANGE", sender.Name);
            Assert.Equal("auth@example.com", sender.Address);
        }

        [Fact]
        public void Other_mail_keeps_the_shared_name()
        {
            Assert.Equal("Ey Eric!", EmailTemplateStore.ResolveSender(Settings("Ey Eric!"), "eyeric").Name);
        }

        [Fact]
        public void Invitation_text_speaks_as_the_platform()
        {
            var html = InvitationMailer.BuildInvitationHtml("Acme", "a@b.de", "https://x.y/z", "en", "midrange");
            Assert.Contains("editorial team of MIDRANGE", html);
            Assert.DoesNotContain("AI-Productivity Coach", html);
        }
    }
}
