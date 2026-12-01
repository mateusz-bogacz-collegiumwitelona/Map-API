namespace Api.Request.Admin
{
    public sealed record SetNewAdminPasswordRequest
    {
        public required string Email { get; init; }
        public required string Token { get; init; }
        public required string NewPassword { get; init; }
    }
}