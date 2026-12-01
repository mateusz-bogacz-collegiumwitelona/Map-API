using Api.Request.Admin;
using Api.Validators.Rule;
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
        }
    }
}