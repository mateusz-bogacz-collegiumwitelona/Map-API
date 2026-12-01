using Email.Templates;

namespace Tests.Email
{
    public sealed class AdminEmailTemplatesTest
    {
        [Test]
        public async Task AdminWelcome_ShouldSayThatAnAdministratorAccountWasCreated()
        {
            var email = EmailTemplates.AdminWelcome("Jan");

            await Assert.That(email.HtmlBody).Contains("administrator account has been created");
            await Assert.That(email.TextBody).Contains("administrator account has been created");
        }

        [Test]
        public async Task AdminProfileUpdated_ShouldContainOldAndNewValues()
        {
            var email = EmailTemplates.AdminProfileUpdated(
                "Jan",
                "Jan",
                "Kowalski",
                "old@example.pl",
                "Adam",
                "Nowak",
                "new@example.pl");

            await Assert.That(email.HtmlBody).Contains("old@example.pl");
            await Assert.That(email.HtmlBody).Contains("new@example.pl");
            await Assert.That(email.TextBody).Contains("Jan Kowalski");
            await Assert.That(email.TextBody).Contains("Adam Nowak");
        }

        [Test]
        public async Task AdminPasswordReset_ShouldContainLinkAndExpiration()
        {
            var email = EmailTemplates.AdminPasswordReset(
                "Jan",
                "https://admin.example.com/reset?token=abc",
                30);

            await Assert.That(email.HtmlBody).Contains("https://admin.example.com/reset?token=abc");
            await Assert.That(email.HtmlBody).Contains("30 minutes");
            await Assert.That(email.TextBody).Contains("https://admin.example.com/reset?token=abc");
            await Assert.That(email.TextBody).Contains("30 minutes");
        }

        [Test]
        public async Task AdminTemplates_ShouldEncodeUserSuppliedHtml()
        {
            var email = EmailTemplates.AdminProfileUpdated(
                "<script>",
                "<script>",
                "Kowalski",
                "old@example.pl",
                "Adam",
                "Nowak",
                "new@example.pl");

            await Assert.That(email.HtmlBody).DoesNotContain("<script>");
            await Assert.That(email.HtmlBody).Contains("&lt;script&gt;");
        }
    }
}