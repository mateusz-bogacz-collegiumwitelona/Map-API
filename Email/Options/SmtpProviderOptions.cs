using System;
using System.Collections.Generic;
using System.Text;

namespace Email.Options
{
    public sealed class SmtpProviderOptions
    {
        public string Host { get; set; } = null!;
        public int Port { get; set; }
        public string? Username { get; set; }
        public string? Password { get; set; }
    }
}
