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
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid)
                .MaximumLength(32)
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid)
                .Matches(@"^[NWRnwr]:[1-9]\d*$")
                .WithMessage("OsmId must be in format 'N:123', 'W:123' or 'R:123'.")
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);

            RuleFor(x => x.Name)
                .Cascade(CascadeMode.Stop)
                .NotEmpty()
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid)
                .MaximumLength(255)
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);

            RuleFor(x => x.Latitude)
                .NotNull()
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid)
                .InclusiveBetween(-90, 90)
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);

            RuleFor(x => x.Longitude)
                .NotNull()
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid)
                .InclusiveBetween(-180, 180)
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);

            RuleFor(x => x)
                .Must(x => x.Latitude is null || x.Longitude is null || (x.Latitude != 0d || x.Longitude != 0d))
                .WithName("Coordinates")
                .WithMessage("Coordinates (0, 0) are not allowed.")
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);

            RuleFor(x => x.CountryCode)
                .Cascade(CascadeMode.Stop)
                .NotEmpty()
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid)
                .Length(2, 3)
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);
        }
    }
}