namespace Email.Options
{
    public static class EmailOptionsValidation
    {
        public const string ErrorMessage =
            "Email configuration is incomplete. Set Email:Provider ('Smtp' or 'Brevo'), Email:FromAddress, Email:FromName, " +
            "and either Smtp (Host, Port 1-65535) or Brevo (ApiKey, BaseUrl) settings.";

        public static bool IsValid(EmailOptions options)
            => options.IsValid();
    }
}
