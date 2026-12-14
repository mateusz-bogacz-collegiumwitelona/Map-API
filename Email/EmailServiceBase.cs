using Email.Templates;
using Services.Interfaces;

namespace Email
{
    public abstract class EmailServiceBase : IEmailService
    {
        public Task SendEmailChangeCodeAsync(string toEmail, string firstName, string code, int validForMinutes, CancellationToken ct = default)
            => SendAsync(toEmail, EmailTemplates.EmailChangeCode(firstName, code, validForMinutes), ct);

        public Task SendEmailChangedNotificationAsync(string toEmail, string firstName, string newEmail, CancellationToken ct = default)
            => SendAsync(toEmail, EmailTemplates.EmailChangedNotification(firstName, newEmail), ct);

        public Task SendRegistrationVerificationCodeAsync(string toEmail, string firstName, string code, int validForMinutes, CancellationToken ct = default)
            => SendAsync(toEmail, EmailTemplates.RegistrationVerificationCode(firstName, code, validForMinutes), ct);

        public Task SendAccountBannedNotificationAsync(string toEmail, string firstName, string reason, DateTime? bannedUntil, CancellationToken ct = default)
            => SendAsync(toEmail, EmailTemplates.AccountBannedNotification(firstName, reason, bannedUntil), ct);

        public Task SendAdminWelcomeEmailAsync(string toEmail, string firstName, CancellationToken ct = default)
            => SendAsync(toEmail, EmailTemplates.AdminWelcome(firstName), ct);

        public Task SendAdminProfileUpdatedEmailAsync(string toEmail, string firstName, string oldFirstName, string oldLastName, string oldEmail, string newFirstName, string newLastName, string newEmail, CancellationToken ct = default)
            => SendAsync(toEmail, EmailTemplates.AdminProfileUpdated(firstName, oldFirstName, oldLastName, oldEmail, newFirstName, newLastName, newEmail), ct);

        public Task SendAdminPasswordResetEmailAsync(string toEmail, string firstName, string resetLink, int validForMinutes, CancellationToken ct = default)
            => SendAsync(toEmail, EmailTemplates.AdminPasswordReset(firstName, resetLink, validForMinutes), ct);

        protected abstract Task SendAsync(string toEmail, EmailContent content, CancellationToken cancellationToken);
    }
}
