using System.Net;

namespace Email.Templates
{
    public sealed record EmailContent(string Subject, string HtmlBody, string TextBody);

    public static class EmailTemplates
    {
        public static EmailContent EmailChangeCode(string firstName, string code, int validForMinutes)
        {
            const string subject = "Confirm your new email address";

            var html = Layout(subject, $"""
                <p>Hi {Encode(firstName)},</p>
                <p>Use the code below in the Map app to confirm your new email address:</p>
                <p style="font-size:28px;font-weight:bold;letter-spacing:6px;">{Encode(code)}</p>
                <p>The code is valid for {validForMinutes} minutes. Until you confirm it, you can still sign in with your current email address.</p>
                <p>If you did not request this change, you can ignore this message.</p>
                """);

            var text = $"""
                Hi {firstName},

                Use this code in the Map app to confirm your new email address: {code}

                The code is valid for {validForMinutes} minutes. Until you confirm it, you can still sign in with your current email address.

                If you did not request this change, you can ignore this message.
                """;

            return new EmailContent(subject, html, text);
        }

        public static EmailContent EmailChangedNotification(string firstName, string newEmail)
        {
            const string subject = "Your email address has been changed";

            var html = Layout(subject, $"""
                <p>Hi {Encode(firstName)},</p>
                <p>The email address of your Map account has been changed to <strong>{Encode(newEmail)}</strong>.</p>
                <p>From now on, use the new address to sign in.</p>
                <p>If you did not make this change, contact support immediately.</p>
                """);

            var text = $"""
                Hi {firstName},

                The email address of your Map account has been changed to {newEmail}.

                From now on, use the new address to sign in.

                If you did not make this change, contact support immediately.
                """;

            return new EmailContent(subject, html, text);
        }

        public static EmailContent AdminWelcome(string firstName)
        {
            const string subject = "Your Map administrator account was created";

            var html = Layout(subject, $"""
                <p>Hi {Encode(firstName)},</p>
                <p>An administrator account has been created for you.</p>
                <p>You can sign in to the Map admin panel using this email address.</p>
                <p>If you were not expecting this account, contact the system administrator.</p>
                """);

            var text = $"""
                Hi {firstName},

                An administrator account has been created for you.
                You can sign in to the Map admin panel using this email address.

                If you were not expecting this account, contact the system administrator.
                """;

            return new EmailContent(subject, html, text);
        }

        public static EmailContent AdminProfileUpdated(
            string firstName,
            string oldFirstName,
            string oldLastName,
            string oldEmail,
            string newFirstName,
            string newLastName,
            string newEmail)
        {
            const string subject = "Your administrator account was updated";

            var html = Layout(subject, $"""
                <p>Hi {Encode(firstName)},</p>
                <p>An administrator updated your account details.</p>
                <p><strong>Previous name:</strong> {Encode(oldFirstName)} {Encode(oldLastName)}</p>
                <p><strong>New name:</strong> {Encode(newFirstName)} {Encode(newLastName)}</p>
                <p><strong>Previous email:</strong> {Encode(oldEmail)}</p>
                <p><strong>New email:</strong> {Encode(newEmail)}</p>
                <p>If you did not expect this change, contact the system administrator.</p>
                """);

            var text = $"""
                Hi {firstName},

                An administrator updated your account details.

                Previous name: {oldFirstName} {oldLastName}
                New name: {newFirstName} {newLastName}
                Previous email: {oldEmail}
                New email: {newEmail}

                If you did not expect this change, contact the system administrator.
                """;

            return new EmailContent(subject, html, text);
        }

        public static EmailContent AdminPasswordReset(
            string firstName,
            string resetLink,
            int validForMinutes)
        {
            const string subject = "Reset your Map administrator password";

            var html = Layout(subject, $"""
                <p>Hi {Encode(firstName)},</p>
                <p>An administrator requested a password reset for your account.</p>
                <p><a href="{Encode(resetLink)}">Set a new password</a></p>
                <p>This link expires in {validForMinutes} minutes and can only be used once.</p>
                <p>If you did not expect this request, you can ignore this message.</p>
                """);

            var text = $"""
                Hi {firstName},

                An administrator requested a password reset for your account.

                Set a new password here:
                {resetLink}

                This link expires in {validForMinutes} minutes and can only be used once.
                If you did not expect this request, you can ignore this message.
                """;

            return new EmailContent(subject, html, text);
        }

        private static string Layout(string title, string content)
            => $"""
                <!DOCTYPE html>
                <html>
                <head><meta charset="utf-8"><title>{Encode(title)}</title></head>
                <body style="font-family:Arial,sans-serif;color:#222;line-height:1.5;">
                {content}
                <p style="color:#888;font-size:12px;">Map - My adventures &amp; places</p>
                </body>
                </html>
                """;

        public static EmailContent RegistrationVerificationCode(string firstName, string code, int validForMinutes)
        {
            const string subject = "Verify your account";

            var html = Layout(subject, $"""
                <p>Hi {Encode(firstName)},</p>
                <p>Use the code below in the Map app to verify your account:</p>
                <p style="font-size:28px;font-weight:bold;letter-spacing:6px;">{Encode(code)}</p>
                <p>The code is valid for {validForMinutes} minutes.</p>
                <p>If you did not register, you can ignore this message.</p>
             """);

            var text = $"""
                Hi {firstName},

                Use this code in the Map app to verify your account: {code}

                The code is valid for {validForMinutes} minutes.

                If you did not register, you can ignore this message.
                """;

            return new EmailContent(subject, html, text);
        }

        public static EmailContent AccountBannedNotification(string firstName, string reason, DateTime? bannedUntil)
        {
            const string subject = "Your account has been suspended";

            var durationHtml = bannedUntil.HasValue
                ? $"until <strong>{bannedUntil.Value:yyyy-MM-dd HH:mm} UTC</strong>"
                : "<strong>permanently</strong>";

            var durationText = bannedUntil.HasValue
                ? $"until {bannedUntil.Value:yyyy-MM-dd HH:mm} UTC"
                : "permanently";

            var html = Layout(subject, $"""
                <p>Hi {Encode(firstName)},</p>
                <p>Your Map account has been suspended {durationHtml}.</p>
                <p><strong>Reason:</strong> {Encode(reason)}</p>
                <p>While the suspension is active, you will not be able to sign in or access your account.</p>
                <p>If you believe this is a mistake, contact support.</p>
                """);

            var text = $"""
                Hi {firstName},

                Your Map account has been suspended {durationText}.

                Reason: {reason}

                While the suspension is active, you will not be able to sign in or access your account.

                If you believe this is a mistake, contact support.
                """;

            return new EmailContent(subject, html, text);
        }

        private static string Encode(string value)
            => WebUtility.HtmlEncode(value);
    }
}
