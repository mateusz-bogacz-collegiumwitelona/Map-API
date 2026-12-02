using Api.Request.Admin;
using Api.Validators.Rule;
using Domain.Const;
using FluentValidation;

namespace Api.Validators.Validators.Admin
{
    public sealed class EditAdminRequestValidator : AbstractValidator<EditAdminRequest>
    {
        public EditAdminRequestValidator()
        {
            RuleFor(request => request)
                .Must(request =>
                    !string.IsNullOrWhiteSpace(request.FirstName)
                    || !string.IsNullOrWhiteSpace(request.LastName)
                    || !string.IsNullOrWhiteSpace(request.Email))
                .WithErrorCode(ErrorCodes.ValidationError);

            RuleFor(request => request.FirstName)
                .ApplyFirstNameRules()
                .When(request => !string.IsNullOrWhiteSpace(request.FirstName));

            RuleFor(request => request.LastName)
                .ApplyLastNameRules()
                .When(request => !string.IsNullOrWhiteSpace(request.LastName));

            RuleFor(request => request.Email)
                .Cascade(CascadeMode.Stop)
                .MaximumLength(256)
                .WithErrorCode(ErrorCodes.EmailInvalid)
                .EmailAddress()
                .WithErrorCode(ErrorCodes.EmailInvalid)
                .When(request => !string.IsNullOrWhiteSpace(request.Email));
        }
    }
}