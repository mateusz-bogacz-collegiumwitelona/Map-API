using Api.Request.Admin;
using Api.Validators.Rule;
using Domain.Const;
using FluentValidation;

namespace Api.Validators.Validators.Admin
{
    public sealed class SetNewAdminPasswordRequestValidator
        : AbstractValidator<SetNewAdminPasswordRequest>
    {
        public SetNewAdminPasswordRequestValidator()
        {
            RuleFor(x => x.Email).ApplyEmailRules();

            RuleFor(x => x.Token)
                .NotEmpty()
                .WithErrorCode(ErrorCodes.PasswordResetTokenInvalid)
                .MaximumLength(4096)
                .WithErrorCode(ErrorCodes.PasswordResetTokenInvalid);

            RuleFor(x => x.NewPassword).ApplyStrongPasswordRules();
        }
    }
}