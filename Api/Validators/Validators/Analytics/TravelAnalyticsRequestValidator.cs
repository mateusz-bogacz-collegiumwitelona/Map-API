using Api.Request.Analytics;
using Api.Validators.Rule;
using FluentValidation;

namespace Api.Validators.Validators.Analytics
{
    public class TravelAnalyticsRequestValidator : AbstractValidator<TravelAnalyticsRequest>
    {
        public TravelAnalyticsRequestValidator()
        {
            RuleFor(x => x.UserId)
                .ApplyGuidRules();

            RuleFor(x => x.Year)
                .ApplyFilterYearRules();
        }
    }
}
