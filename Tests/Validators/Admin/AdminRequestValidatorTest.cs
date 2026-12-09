using Api.Request.Admin;
using Api.Validators.Validators.Admin;
using Domain.Const;
using FluentValidation.TestHelper;

namespace Tests.Validators.Admin
{
    public sealed class AdminServicesRequestValidatorTest
    {
        [Test]
        public async Task CreateAdmin_WhenRequestIsValid_ShouldPass()
        {
            var result = await new CreateAdminRequestValidator().TestValidateAsync(
                new CreateAdminRequest
                {
                    FirstName = "Jan",
                    LastName = "Kowalski",
                    Email = "jan@example.pl",
                    Password = "Haslo123!",
                    ConfirmPassword = "Haslo123!"
                });

            await Assert.That(result.IsValid).IsTrue();
        }

        [Test]
        public async Task CreateAdmin_WhenPasswordIsWeak_ShouldFail()
        {
            var result = await new CreateAdminRequestValidator().TestValidateAsync(
                new CreateAdminRequest
                {
                    FirstName = "Jan",
                    LastName = "Kowalski",
                    Email = "jan@example.pl",
                    Password = "weak",
                    ConfirmPassword = "weak"
                });

            result.ShouldHaveValidationErrorFor(request => request.Password)
                .WithErrorCode(ErrorCodes.ValidationError);
        }

        [Test]
        public async Task CreateAdmin_WhenPasswordsDoNotMatch_ShouldFail()
        {
            var result = await new CreateAdminRequestValidator().TestValidateAsync(
                new CreateAdminRequest
                {
                    FirstName = "Jan",
                    LastName = "Kowalski",
                    Email = "jan@example.pl",
                    Password = "Haslo123!",
                    ConfirmPassword = "InneHaslo123!"
                });

            result.ShouldHaveValidationErrorFor(request => request.ConfirmPassword)
                .WithErrorCode(ErrorCodes.ValidationError);
        }

        [Test]
        public async Task EditAdmin_WhenOnlyEmailIsProvided_ShouldPass()
        {
            var result = await new EditAdminRequestValidator().TestValidateAsync(
                new EditAdminRequest
                {
                    Email = "new@example.pl"
                });

            await Assert.That(result.IsValid).IsTrue();
        }

        [Test]
        public async Task EditAdmin_WhenAllFieldsAreEmpty_ShouldFail()
        {
            var result = await new EditAdminRequestValidator().TestValidateAsync(
                new EditAdminRequest());

            await Assert.That(result.IsValid).IsFalse();
        }

        [Test]
        public async Task EditAdmin_WhenEmailIsInvalid_ShouldFail()
        {
            var result = await new EditAdminRequestValidator().TestValidateAsync(
                new EditAdminRequest
                {
                    FirstName = "Jan",
                    LastName = "Kowalski",
                    Email = "to-nie-email"
                });

            result.ShouldHaveValidationErrorFor(request => request.Email)
                .WithErrorCode(ErrorCodes.EmailInvalid);
        }

        [Test]
        public async Task SetNewPassword_WhenTokenIsEmpty_ShouldFail()
        {
            var result = await new SetNewAdminPasswordRequestValidator().TestValidateAsync(
                new SetNewAdminPasswordRequest
                {
                    Email = "jan@example.pl",
                    Token = "",
                    NewPassword = "Haslo123!"
                });

            result.ShouldHaveValidationErrorFor(request => request.Token)
                .WithErrorCode(ErrorCodes.PasswordResetTokenInvalid);
        }
    }
}