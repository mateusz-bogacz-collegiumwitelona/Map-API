using Api.Request.Admin;
using Api.Validators.Rule;
using Domain.Const;
using FluentValidation;

namespace Api.Validators.Validators.Admin
{
    public sealed class CreateAdminRequestValidator : AbstractValidator<CreateAdminRequest>
    {
        public CreateAdminRequestValidator()
        {
            RuleFor(x => x.FirstName).ApplyFirstNameRules();
            RuleFor(x => x.LastName).ApplyLastNameRules();
            RuleFor(x => x.Email).ApplyEmailRules();
            RuleFor(x => x.Password).ApplyStrongPasswordRules();
            RuleFor(x => x.ConfirmPassword)
                .Cascade(CascadeMode.Stop)
                .NotEmpty()
                .WithErrorCode(ErrorCodes.ValidationError)
                .Equal(x => x.Password)
                .WithErrorCode(ErrorCodes.ValidationError);
        }
    }
}