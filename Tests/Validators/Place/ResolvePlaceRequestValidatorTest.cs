using Api.Request.Place;
using Api.Validators.Validators.Place;
using Domain.Const;
using FluentValidation.TestHelper;

namespace Tests.Validators.Place
{
    public class ResolvePlaceRequestValidatorTest
    {
        private readonly ResolvePlaceRequestValidator _validator = new();

        private static ResolvePlaceRequest CreateValidRequest()
            => new()
            {
                OsmId = 240109189L,
                Name = "Zakopane",
                Latitude = 49.2992,
                Longitude = 19.9496,
                CountryCode = "PL"
            };

        [Test]
        public async Task Validate_WhenRequestIsValid_ShouldHaveNoValidationErrors()
        {
            // Arrange
            var request = CreateValidRequest();

            // Act
            var result = await _validator.TestValidateAsync(request);

            // Assert
            result.ShouldNotHaveAnyValidationErrors();
        }

        [Test]
        [Arguments(0L)]
        [Arguments(-1L)]
        public async Task Validate_WhenOsmIdIsNotPositive_ShouldHaveValidationError(long osmId)
        {
            // Arrange
            var request = CreateValidRequest() with { OsmId = osmId };

            // Act
            var result = await _validator.TestValidateAsync(request);

            // Assert
            result.ShouldHaveValidationErrorFor(x => x.OsmId)
                .WithErrorCode(ErrorCodes.TripPointInvalid);
        }

        [Test]
        public async Task Validate_WhenNameIsEmpty_ShouldHaveValidationError()
        {
            // Arrange
            var request = CreateValidRequest() with { Name = "   " };

            // Act
            var result = await _validator.TestValidateAsync(request);

            // Assert
            result.ShouldHaveValidationErrorFor(x => x.Name)
                .WithErrorCode(ErrorCodes.TripPointInvalid);
        }

        [Test]
        public async Task Validate_WhenNameExceedsMaxLength_ShouldHaveValidationError()
        {
            // Arrange
            var request = CreateValidRequest() with { Name = new string('a', 256) };

            // Act
            var result = await _validator.TestValidateAsync(request);

            // Assert
            result.ShouldHaveValidationErrorFor(x => x.Name)
                .WithErrorCode(ErrorCodes.TripPointInvalid);
        }

        [Test]
        public async Task Validate_WhenCoordinatesAreNull_ShouldHaveValidationErrors()
        {
            // Arrange
            var request = CreateValidRequest() with
            {
                Latitude = null,
                Longitude = null
            };

            // Act
            var result = await _validator.TestValidateAsync(request);

            // Assert
            result.ShouldHaveValidationErrorFor(x => x.Latitude)
                .WithErrorCode(ErrorCodes.TripPointInvalid);
            result.ShouldHaveValidationErrorFor(x => x.Longitude)
                .WithErrorCode(ErrorCodes.TripPointInvalid);
        }

        [Test]
        [Arguments(-90.1)]
        [Arguments(90.1)]
        public async Task Validate_WhenLatitudeIsOutOfRange_ShouldHaveValidationError(double latitude)
        {
            // Arrange
            var request = CreateValidRequest() with { Latitude = latitude };

            // Act
            var result = await _validator.TestValidateAsync(request);

            // Assert
            result.ShouldHaveValidationErrorFor(x => x.Latitude)
                .WithErrorCode(ErrorCodes.TripPointInvalid);
        }

        [Test]
        [Arguments(-180.1)]
        [Arguments(180.1)]
        public async Task Validate_WhenLongitudeIsOutOfRange_ShouldHaveValidationError(double longitude)
        {
            // Arrange
            var request = CreateValidRequest() with { Longitude = longitude };

            // Act
            var result = await _validator.TestValidateAsync(request);

            // Assert
            result.ShouldHaveValidationErrorFor(x => x.Longitude)
                .WithErrorCode(ErrorCodes.TripPointInvalid);
        }

        [Test]
        public async Task Validate_WhenCoordinatesAreZeroZero_ShouldHaveValidationError()
        {
            // Arrange
            var request = CreateValidRequest() with
            {
                Latitude = 0d,
                Longitude = 0d
            };

            // Act
            var result = await _validator.TestValidateAsync(request);

            // Assert
            result.ShouldHaveValidationErrorFor("Coordinates")
                .WithErrorCode(ErrorCodes.TripPointInvalid);
        }

        [Test]
        public async Task Validate_WhenOnlyOneCoordinateIsZero_ShouldBeValid()
        {
            // Arrange — np. równik (0, 20) lub południk zerowy (51.5, 0)
            var equatorRequest = CreateValidRequest() with { Latitude = 0d, Longitude = 20d };
            var primeMeridianRequest = CreateValidRequest() with { Latitude = 51.5d, Longitude = 0d };

            // Act
            var equatorResult = await _validator.TestValidateAsync(equatorRequest);
            var meridianResult = await _validator.TestValidateAsync(primeMeridianRequest);

            // Assert
            equatorResult.ShouldNotHaveAnyValidationErrors();
            meridianResult.ShouldNotHaveAnyValidationErrors();
        }

        [Test]
        [Arguments("")]
        [Arguments(" ")]
        [Arguments("P")]
        [Arguments("POLA")]
        public async Task Validate_WhenCountryCodeIsInvalid_ShouldHaveValidationError(string countryCode)
        {
            // Arrange
            var request = CreateValidRequest() with { CountryCode = countryCode };

            // Act
            var result = await _validator.TestValidateAsync(request);

            // Assert
            result.ShouldHaveValidationErrorFor(x => x.CountryCode)
                .WithErrorCode(ErrorCodes.TripPointInvalid);
        }
    }
}