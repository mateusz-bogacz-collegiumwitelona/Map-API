using Email.Options;

namespace Tests.Email
{
    public class EmailOptionsValidationTest
    {
        [Test]
        public async Task IsValid_WhenSmtpOptionsAreValid_ReturnsTrue()
        {
            // Arrange
            var options = CreateValidSmtpOptions();

            // Act
            var isValid = EmailOptionsValidation.IsValid(options);

            // Assert
            await Assert.That(isValid).IsTrue();
        }

        [Test]
        public async Task IsValid_WhenSmtpCredentialsAreMissing_ReturnsTrue()
        {
            // Arrange
            var options = CreateValidSmtpOptions();
            options = options with
            {
                Smtp = options.Smtp with
                {
                    Username = null,
                    Password = null
                }
            };

            // Act
            var isValid = EmailOptionsValidation.IsValid(options);

            // Assert
            await Assert.That(isValid).IsTrue();
        }

        [Test]
        [Arguments("")]
        [Arguments("   ")]
        public async Task IsValid_WhenSmtpHostIsMissing_ReturnsFalse(string host)
        {
            // Arrange
            var options = CreateValidSmtpOptions();
            options = options with
            {
                Smtp = options.Smtp with
                {
                    Host = host
                }
            };

            // Act
            var isValid = EmailOptionsValidation.IsValid(options);

            // Assert
            await Assert.That(isValid).IsFalse();
        }

        [Test]
        [Arguments(0)]
        [Arguments(-1)]
        [Arguments(65536)]
        public async Task IsValid_WhenSmtpPortIsOutOfRange_ReturnsFalse(int port)
        {
            // Arrange
            var options = CreateValidSmtpOptions();
            options = options with
            {
                Smtp = options.Smtp with
                {
                    Port = port
                }
            };

            // Act
            var isValid = EmailOptionsValidation.IsValid(options);

            // Assert
            await Assert.That(isValid).IsFalse();
        }

        [Test]
        [Arguments("")]
        [Arguments("not-an-email")]
        public async Task IsValid_WhenFromAddressIsInvalid_ReturnsFalse(string fromAddress)
        {
            // Arrange
            var options = CreateValidSmtpOptions();
            options = options with { FromAddress = fromAddress };

            // Act
            var isValid = EmailOptionsValidation.IsValid(options);

            // Assert
            await Assert.That(isValid).IsFalse();
        }

        [Test]
        public async Task IsValid_WhenBrevoOptionsAreValid_ReturnsTrue()
        {
            // Arrange
            var options = CreateValidBrevoOptions();

            // Act
            var isValid = EmailOptionsValidation.IsValid(options);

            // Assert
            await Assert.That(isValid).IsTrue();
        }

        [Test]
        [Arguments("")]
        [Arguments("   ")]
        public async Task IsValid_WhenBrevoApiKeyIsMissing_ReturnsFalse(string apiKey)
        {
            // Arrange
            var options = CreateValidBrevoOptions();
            options = options with { Brevo = options.Brevo with { ApiKey = apiKey } };

            // Act
            var isValid = EmailOptionsValidation.IsValid(options);

            // Assert
            await Assert.That(isValid).IsFalse();
        }

        [Test]
        [Arguments("")]
        [Arguments("not-a-valid-url")]
        public async Task IsValid_WhenBrevoBaseUrlIsInvalid_ReturnsFalse(string baseUrl)
        {
            // Arrange
            var options = CreateValidBrevoOptions();
            options = options with { Brevo = options.Brevo with { BaseUrl = baseUrl } };

            // Act
            var isValid = EmailOptionsValidation.IsValid(options);

            // Assert
            await Assert.That(isValid).IsFalse();
        }

        [Test]
        [Arguments("UnknownProvider")]
        [Arguments("")]
        public async Task IsValid_WhenProviderIsUnsupported_ReturnsFalse(string provider)
        {
            // Arrange
            var options = CreateValidSmtpOptions();
            options = options with { Provider = provider };

            // Act
            var isValid = EmailOptionsValidation.IsValid(options);

            // Assert
            await Assert.That(isValid).IsFalse();
        }

        [Test]
        [Arguments("", 587, "no-reply@map.local", "Map", false)]
        [Arguments("smtp.example.com", 0, "no-reply@map.local", "Map", false)]
        [Arguments("smtp.example.com", 70000, "no-reply@map.local", "Map", false)]
        [Arguments("smtp.example.com", 587, "invalid-email", "Map", false)]
        [Arguments("smtp.example.com", 587, "no-reply@map.local", "", false)]
        [Arguments("smtp.example.com", 587, "no-reply@map.local", "Map", true)]
        public async Task EmailOptions_IsValid_ValidatesSmtpRequiredFieldsCorrectly(
            string host, int port, string fromAddress, string fromName, bool expected)
        {
            // Arrange
            var options = new EmailOptions
            {
                Provider = "Smtp",
                FromAddress = fromAddress,
                FromName = fromName,
                Smtp = new SmtpProviderOptions
                {
                    Host = host,
                    Port = port
                }
            };

            // Act
            var isValid = options.IsValid();

            // Assert
            await Assert.That(isValid).IsEqualTo(expected);
        }

        private static EmailOptions CreateValidSmtpOptions()
            => new()
            {
                Provider = "Smtp",
                FromAddress = "no-reply@map.local",
                FromName = "Map",
                TimeoutSeconds = 10,
                Smtp = new SmtpProviderOptions
                {
                    Host = "localhost",
                    Port = 1025,
                    Username = "user",
                    Password = "secret"
                }
            };

        private static EmailOptions CreateValidBrevoOptions()
            => new()
            {
                Provider = "Brevo",
                FromAddress = "no-reply@map.local",
                FromName = "Map",
                TimeoutSeconds = 10,
                Brevo = new BrevoProviderOptions
                {
                    ApiKey = "xkeysib-test-key",
                    BaseUrl = "https://api.brevo.com/v3/smtp/email"
                }
            };
    }
}