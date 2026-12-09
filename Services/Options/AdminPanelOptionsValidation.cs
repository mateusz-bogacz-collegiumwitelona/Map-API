namespace Services.Options
{
    public static class AdminPanelOptionsValidation
    {
        public const string ErrorMessage =
            "AdminPanel:PasswordResetUrl must be an absolute HTTP or HTTPS URL.";

        public static bool IsValid(AdminPanelOptions options)
            => Uri.TryCreate(
                    options.PasswordResetUrl,
                    UriKind.Absolute,
                    out var uri)
                && (uri.Scheme == Uri.UriSchemeHttp
                    || uri.Scheme == Uri.UriSchemeHttps);
    }
}