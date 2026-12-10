using Api.Request.Place;
using Domain.Const;
using FluentValidation;

namespace Api.Validators.Validators.Place
{
    public sealed class ResolvePlaceRequestValidator : AbstractValidator<ResolvePlaceRequest>
    {
        public ResolvePlaceRequestValidator()
        {
            RuleFor(x => x.OsmId)
                .Cascade(CascadeMode.Stop)
                .NotEmpty()
                .WithErrorCode(ErrorCodes.TripPointInvalid)
                .MaximumLength(32)
                .WithErrorCode(ErrorCodes.TripPointInvalid)
                .Matches(@"^[NWRnwr]:[1-9]\d*$")
                .WithErrorCode(ErrorCodes.TripPointInvalid);

            RuleFor(x => x.Name)
                .Cascade(CascadeMode.Stop)
                .NotEmpty()
                .WithErrorCode(ErrorCodes.TripPointInvalid)
                .MaximumLength(255)
                .WithErrorCode(ErrorCodes.TripPointInvalid);

            RuleFor(x => x.Latitude)
                .NotNull()
                .WithErrorCode(ErrorCodes.TripPointInvalid)
                .InclusiveBetween(-90, 90)
                .WithErrorCode(ErrorCodes.TripPointInvalid);

            RuleFor(x => x.Longitude)
                .NotNull()
                .WithErrorCode(ErrorCodes.TripPointInvalid)
                .InclusiveBetween(-180, 180)
                .WithErrorCode(ErrorCodes.TripPointInvalid);

            RuleFor(x => x)
                .Must(x => x.Latitude is null || x.Longitude is null || (x.Latitude != 0d || x.Longitude != 0d))
                .WithName("Coordinates")
                .WithMessage("Coordinates (0, 0) are not allowed.")
                .WithErrorCode(ErrorCodes.TripPointInvalid);

            RuleFor(x => x.CountryCode)
                .Cascade(CascadeMode.Stop)
                .NotEmpty()
                .WithErrorCode(ErrorCodes.TripPointInvalid)
                .Length(2, 3)
                .WithErrorCode(ErrorCodes.TripPointInvalid);
        }
    }
}