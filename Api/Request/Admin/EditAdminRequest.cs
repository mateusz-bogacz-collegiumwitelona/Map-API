namespace Api.Request.Admin
{
    public sealed record EditAdminRequest
    {
        public string? FirstName { get; init; }
        public string? LastName { get; init; }
        public string? Email { get; init; }
    }
}