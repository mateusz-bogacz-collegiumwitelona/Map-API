namespace Services.Command.Admin
{
    public sealed record EditAdminCommand
    {
        public string? FirstName { get; init; }
        public string? LastName { get; init; }
        public string? Email { get; init; }
    }
}