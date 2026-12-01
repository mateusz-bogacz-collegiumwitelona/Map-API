namespace Services.Interfaces
{
    public interface IEmailService
    {
        Task SendEmailChangeCodeAsync(
            string toEmail,
            string firstName,
            string code,
            int validForMinutes,
            CancellationToken cancellationToken = default);

        Task SendEmailChangedNotificationAsync(
            string toEmail,
            string firstName,
            string newEmail,
            CancellationToken cancellationToken = default);

        Task SendRegistrationVerificationCodeAsync(
            string toEmail,
            string firstName,
            string code,
            int validForMinutes,
            CancellationToken cancellationToken = default);

        Task SendAccountBannedNotificationAsync(
            string toEmail,
            string firstName,
            string reason,
            DateTime? bannedUntil,
            CancellationToken cancellationToken = default);

        Task SendAdminWelcomeEmailAsync(
            string toEmail,
            string firstName,
            CancellationToken cancellationToken = default);

        Task SendAdminProfileUpdatedEmailAsync(
            string toEmail,
            string firstName,
            string oldFirstName,
            string oldLastName,
            string oldEmail,
            string newFirstName,
            string newLastName,
            string newEmail,
            CancellationToken cancellationToken = default);

        Task SendAdminPasswordResetEmailAsync(
            string toEmail,
            string firstName,
            string resetLink,
            int validForMinutes,
            CancellationToken cancellationToken = default);
    }
}