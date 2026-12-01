namespace Services.Command.Admin
{
    public sealed record SetNewAdminPasswordCommand
    {
        public required string Email { get; init; }
        public required string Token { get; init; }
        public required string NewPassword { get; init; }
    }
}