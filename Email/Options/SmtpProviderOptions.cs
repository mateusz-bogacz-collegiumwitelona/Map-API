using System;
using System.Collections.Generic;
using System.Text;

namespace Email.Options
{
    public sealed record SmtpProviderOptions
    {
        public string Host { get; init; } = string.Empty;
        public int Port { get; init; }
        public string? Username { get; init; }
        public string? Password { get; init; }
    }
}
