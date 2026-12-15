using Api.Request.Trip;
using Api.Validators.Rule;
using Domain.Const;
using Domain.Enum;
using FluentValidation;

namespace Api.Validators.Validators.Trip
{
    public sealed class UpsertTripRequestValidator : AbstractValidator<UpsertTripRequest>
    {
        public UpsertTripRequestValidator()
        {
            RuleFor(x => x.Title)
                .Cascade(CascadeMode.Stop)
                .Must(title => !string.IsNullOrWhiteSpace(title))
                .WithErrorCode(ErrorCodes.TripTitleInvalid)
                .MaximumLength(200)
                .WithErrorCode(ErrorCodes.TripTitleInvalid);

            RuleFor(x => x.Description)
                .MaximumLength(2000)
                .WithErrorCode(ErrorCodes.TripDescriptionInvalid);

            RuleFor(x => x.EndDate)
                .Must((request, endDate) =>
                    !endDate.HasValue || endDate.Value >= request.StartDate)
                .WithErrorCode(ErrorCodes.TripDateRangeInvalid);

            RuleFor(x => x.Segments)
                .Cascade(CascadeMode.Stop)
                .NotNull()
                .WithErrorCode(ErrorCodes.TripSegmentsInvalid)
                .NotEmpty()
                .WithErrorCode(ErrorCodes.TripSegmentsInvalid);

            When(x => x.Segments != null, () =>
            {
                RuleFor(x => x.Segments!.Count)
                    .LessThanOrEqualTo(TripConst.MaxSegments)
                    .WithErrorCode(ErrorCodes.TripSegmentsInvalid);
            });


            RuleFor(x => x.Segments)
                .Must(HaveContinuousSegments)
                .WithErrorCode(ErrorCodes.TripSegmentsInvalid);

            RuleForEach(x => x.Segments)
                .SetValidator(new TripSegmentRequestValidator());
        }

        private static bool IsValidTransportType(string? transportType)
        {
            if (string.IsNullOrWhiteSpace(transportType))
            {
                return false;
            }

            foreach (var validTransportType in System.Enum.GetNames<TransportTypeEnum>())
            {
                if (string.Equals(
                        validTransportType,
                        transportType,
                        System.StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsCar(string? transportType)
            => string.Equals(
                transportType,
                nameof(TransportTypeEnum.Car),
                System.StringComparison.OrdinalIgnoreCase);

        private static bool HaveContinuousSegments(
        IReadOnlyList<TripSegmentRequest>? segments)
        {
            if (segments is null || segments.Count < 2)
            {
                return true;
            }

            for (var index = 1; index < segments.Count; index++)
            {
                var previousDestination = segments[index - 1]?.Destination;
                var currentOrigin = segments[index]?.Origin;

                if (previousDestination is null || currentOrigin is null)
                {
                    return false;
                }

                if (previousDestination.PlaceId != currentOrigin.PlaceId)
                {
                    return false;
                }
            }

            return true;
        }

        private sealed class TripSegmentRequestValidator
            : AbstractValidator<TripSegmentRequest>
        {
            public TripSegmentRequestValidator()
            {
                RuleFor(x => x.Origin)
                    .NotNull()
                    .WithErrorCode(ErrorCodes.TripPointInvalid)
                    .SetValidator(new TripPointRequestValidator());

                RuleFor(x => x.Destination)
                    .NotNull()
                    .WithErrorCode(ErrorCodes.TripPointInvalid)
                    .SetValidator(new TripPointRequestValidator());

                RuleFor(x => x.TransportType)
                    .Must(IsValidTransportType)
                    .WithErrorCode(ErrorCodes.TripTransportTypeInvalid);

                RuleFor(x => x.Waypoints)
                    .Empty()
                    .WithErrorCode(ErrorCodes.WaypointsInvalid)
                    .When(x => !IsCar(x.TransportType));

                When(x => x.Waypoints != null, () =>
                {
                    RuleFor(x => x.Waypoints!.Count)
                        .LessThanOrEqualTo(RoadRoutingConst.MaxWaypoints)
                        .WithErrorCode(ErrorCodes.WaypointsInvalid)
                        .DependentRules(() =>
                        {
                            RuleForEach(x => x.Waypoints)
                                .ApplyRoutePointRules(ErrorCodes.WaypointsInvalid);
                        });
                });
            }
        }

        private sealed class TripPointRequestValidator
    : AbstractValidator<TripPointRequest>
        {
            public TripPointRequestValidator()
            {
                RuleFor(x => x.PlaceId)
                    .NotEmpty()
                    .WithErrorCode(ErrorCodes.TripPointInvalid);
            }
        }
    }
}