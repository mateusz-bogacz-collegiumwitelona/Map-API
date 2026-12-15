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
                OsmId = "N:240109189",
                Name = "Zakopane",
                Latitude = 49.2992,
                Longitude = 19.9496,
                CountryCode = "PL"
            };

        [Test]
        [Arguments("N:240109189")]
        [Arguments("W:12345")]
        [Arguments("R:987654")]
        [Arguments("n:42")]
        public async Task Validate_WhenRequestIsValid_ShouldHaveNoValidationErrors(string osmId)
        {
            // Arrange
            var request = CreateValidRequest() with { OsmId = osmId };

            // Act
            var result = await _validator.TestValidateAsync(request);

            // Assert
            result.ShouldNotHaveAnyValidationErrors();
        }

        [Test]
        [Arguments("")]
        [Arguments("   ")]
        [Arguments("240109189")]
        [Arguments("X:123")]
        [Arguments("N:0")]
        [Arguments("N:0123")]
        [Arguments("N:-5")]
        [Arguments("N:abc")]
        [Arguments("N:")]
        public async Task Validate_WhenOsmIdIsInvalid_ShouldHaveValidationError(string osmId)
        {
            // Arrange
            var request = CreateValidRequest() with { OsmId = osmId };

            // Act
            var result = await _validator.TestValidateAsync(request);

            // Assert
            result.ShouldHaveValidationErrorFor(x => x.OsmId)
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);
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
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);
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
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);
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
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);
            result.ShouldHaveValidationErrorFor(x => x.Longitude)
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);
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
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);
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
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);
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
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);
        }

        [Test]
        public async Task Validate_WhenOnlyOneCoordinateIsZero_ShouldBeValid()
        {
            // Arrange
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
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);
        }

        [Test]
        public async Task Validate_WhenOsmIdExceedsMaxLength_ShouldHaveValidationError()
        {
            // Arrange 
            var request = CreateValidRequest() with { OsmId = "N:" + new string('1', 31) };

            // Act
            var result = await _validator.TestValidateAsync(request);

            // Assert
            result.ShouldHaveValidationErrorFor(x => x.OsmId)
                .WithErrorCode(ErrorCodes.PlaceResolveInvalid);
        }
    }
}