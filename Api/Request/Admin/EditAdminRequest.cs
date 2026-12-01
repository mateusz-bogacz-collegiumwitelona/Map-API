namespace Api.Request.Admin
{
    public sealed record EditAdminRequest
    {
        public required string FirstName { get; init; }
        public required string LastName { get; init; }
        public required string Email { get; init; }
    }
}