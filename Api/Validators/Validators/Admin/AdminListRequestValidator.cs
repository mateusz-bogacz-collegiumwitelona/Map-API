using Api.Request.Admin;
using Api.Validators.Rule;
using FluentValidation;

namespace Api.Validators.Validators.Admin
{
    public sealed class AdminListRequestValidator : AbstractValidator<AdminListRequest>
    {
        public AdminListRequestValidator()
        {
            RuleFor(x => x.PageNumber).ApplyPageNumberRules();
            RuleFor(x => x.PageSize).ApplyPageSizeRules();
            RuleFor(x => x.SearchTerm).ApplySearchTermRules();
        }
    }
}