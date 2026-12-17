using Api.Request.Trip;
using Api.Validators.Rule;
using FluentValidation;

namespace Api.Validators.Validators.Trip
{
    public class TripFilterRequestValidator : AbstractValidator<TripFilterRequest>
    {
        public TripFilterRequestValidator()
        {
            RuleFor(x => x.UserId)
                .ApplyGuidRules();

            RuleFor(x => x.Year)
                .ApplyFilterYearRules();
        }
    }
}
