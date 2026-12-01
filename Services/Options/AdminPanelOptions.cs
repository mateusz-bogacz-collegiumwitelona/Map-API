namespace Services.Options
{
    public sealed class AdminPanelOptions
    {
        public const string SectionName = "AdminPanel";

        public string PasswordResetUrl { get; set; } = string.Empty;
    }
}