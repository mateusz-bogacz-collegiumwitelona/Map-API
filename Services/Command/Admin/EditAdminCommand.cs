namespace Services.Command.Admin
{
    public sealed record EditAdminCommand
    {
        public required string FirstName { get; init; }
        public required string LastName { get; init; }
        public required string Email { get; init; }
    }
}