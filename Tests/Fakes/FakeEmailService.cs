using Services.Interfaces;

namespace Tests.Fakes
{
    internal sealed record SentEmail(
        string To,
        string Type,
        string? Code = null,
        string? NewEmail = null,
        string? Reason = null,
        DateTime? BannedUntil = null,
        string? FirstName = null,
        string? OldFirstName = null,
        string? OldLastName = null,
        string? OldEmail = null,
        string? NewFirstName = null,
        string? NewLastName = null,
        string? ResetLink = null,
        int? ValidForMinutes = null);

    internal class FakeEmailService : IEmailService
    {
        public const string EmailChangeCodeType = "EmailChangeCode";
        public const string EmailChangedNotificationType = "EmailChangedNotification";
        public const string RegistrationVerificationCodeType = "RegistrationVerificationCode";
        public const string AccountBannedNotificationType = "AccountBannedNotification";
        public const string AdminWelcomeType = "AdminWelcome";
        public const string AdminProfileUpdatedType = "AdminProfileUpdated";
        public const string AdminPasswordResetType = "AdminPasswordReset";

        private readonly Lock _lock = new();

        public List<SentEmail> SentEmails { get; } = new();
        public bool ThrowOnSend { get; set; }

        public Task SendEmailChangeCodeAsync(
            string toEmail,
            string firstName,
            string code,
            int validForMinutes,
            CancellationToken cancellationToken = default)
        {
            ThrowIfConfigured();
            Record(new SentEmail(toEmail, EmailChangeCodeType, Code: code));
            return Task.CompletedTask;
        }

        public Task SendEmailChangedNotificationAsync(
            string toEmail,
            string firstName,
            string newEmail,
            CancellationToken cancellationToken = default)
        {
            ThrowIfConfigured();
            Record(new SentEmail(toEmail, EmailChangedNotificationType, NewEmail: newEmail));
            return Task.CompletedTask;
        }

        public Task SendRegistrationVerificationCodeAsync(
            string toEmail,
            string firstName,
            string code,
            int validForMinutes,
            CancellationToken cancellationToken = default)
        {
            ThrowIfConfigured();
            Record(new SentEmail(toEmail, RegistrationVerificationCodeType, Code: code));
            return Task.CompletedTask;
        }

        public Task SendAccountBannedNotificationAsync(
            string toEmail,
            string firstName,
            string reason,
            DateTime? bannedUntil,
            CancellationToken cancellationToken = default)
        {
            ThrowIfConfigured();
            Record(new SentEmail(toEmail, AccountBannedNotificationType, Reason: reason, BannedUntil: bannedUntil));
            return Task.CompletedTask;
        }

        public Task SendAdminWelcomeEmailAsync(
            string toEmail,
            string firstName,
            CancellationToken cancellationToken = default)
        {
            ThrowIfConfigured();
            Record(new SentEmail(
                toEmail,
                AdminWelcomeType,
                FirstName: firstName));
            return Task.CompletedTask;
        }

        public Task SendAdminProfileUpdatedEmailAsync(
            string toEmail,
            string firstName,
            string oldFirstName,
            string oldLastName,
            string oldEmail,
            string newFirstName,
            string newLastName,
            string newEmail,
            CancellationToken cancellationToken = default)
        {
            ThrowIfConfigured();
            Record(new SentEmail(
                toEmail,
                AdminProfileUpdatedType,
                FirstName: firstName,
                OldFirstName: oldFirstName,
                OldLastName: oldLastName,
                OldEmail: oldEmail,
                NewFirstName: newFirstName,
                NewLastName: newLastName,
                NewEmail: newEmail));
            return Task.CompletedTask;
        }

        public Task SendAdminPasswordResetEmailAsync(
            string toEmail,
            string firstName,
            string resetLink,
            int validForMinutes,
            CancellationToken cancellationToken = default)
        {
            ThrowIfConfigured();
            Record(new SentEmail(
                toEmail,
                AdminPasswordResetType,
                FirstName: firstName,
                ResetLink: resetLink,
                ValidForMinutes: validForMinutes));
            return Task.CompletedTask;
        }

        private void Record(SentEmail email)
        {
            lock (_lock)
            {
                SentEmails.Add(email);
            }
        }

        private void ThrowIfConfigured()
        {
            if (ThrowOnSend)
            {
                throw new InvalidOperationException("SMTP server is unavailable.");
            }
        }
    }
}