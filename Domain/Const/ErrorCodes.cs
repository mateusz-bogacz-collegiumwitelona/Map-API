namespace Domain.Const
{
    /// <summary>
    /// Central catalogue of API error codes, grouped by domain.
    /// </summary>
    public static class ErrorCodes
    {
        #region Auth
        public const string InvalidCredentials = "AUTH_001";
        public const string EmailNotConfirmed = "AUTH_002";
        public const string InvalidRefreshToken = "AUTH_003";
        public const string AccountLocked = "AUTH_004";
        public const string AccountBanned = "AUTH_005";
        #endregion

        #region Validation
        public const string ValidationError = "VAL_001";
        public const string PageNumberInvalid = "VAL_002";
        public const string PageSizeInvalid = "VAL_003";
        #endregion

        #region Common
        public const string InvalidOperation = "COMMON_001";
        public const string NotFound = "COMMON_002";
        public const string BadRequest = "COMMON_003";
        public const string InternalError = "COMMON_004";
        public const string TooManyRequests = "COMMON_005";
        public const string GuidInvalid = "COMMON_006";
        public const string AccessDenied = "ACCESS_DENIED";
        #endregion

        #region User
        public const string FirstNameInvalid = "USR_001";
        public const string LastNameInvalid = "USR_002";
        public const string BioInvalid = "USR_003";
        public const string EmailInvalid = "USR_004";
        public const string EmailTaken = "USR_005";
        public const string EmailUnchanged = "USR_006";
        public const string EmailAlreadyExist = "USR_007";
        public const string UserNotFound = "USR_008";
        #endregion

        #region Trip
        public const string YearInvalid = "TRIP_001";
        public const string TripTitleInvalid = "TRIP_002";
        public const string TripDescriptionInvalid = "TRIP_003";
        public const string TripDateRangeInvalid = "TRIP_004";
        public const string TripSegmentsInvalid = "TRIP_005";
        public const string TripPointInvalid = "TRIP_006";
        public const string TripTransportTypeInvalid = "TRIP_007";
        public const string RouteInvalid = "TRIP_008";
        public const string DistanceInvalid = "TRIP_009";
        public const string RouteEndpointsMismatch = "TRIP_010";
        public const string WaypointsInvalid = "TRIP_011";
        #endregion

        #region Verification
        public const string CodeInvalid = "VER_001";
        public const string CodeExpired = "VER_002";
        public const string AttemptsExceeded = "VER_003";
        public const string PasswordResetTokenInvalid = "VER_004";
        #endregion

        #region Place
        public const string PlaceSearchQueryInvalid = "PLACE_001";
        public const string PlaceResolveInvalid = "PLACE_002";
        public const string PlaceCountryNotFound = "PLACE_003";
        #endregion

        #region Ban / Report
        public const string ReportEmpty = "BAN_001";
        public const string ReportTooLong = "BAN_002";
        public const string ReportTooShort = "BAN_003";
        public const string ReportNotFound = "BAN_004";
        public const string ReportAlreadyResolved = "BAN_005";
        public const string UserAlreadyBanned = "BAN_006";
        public const string BanDurationInvalid = "BAN_007";
        public const string BanDurationNotAllowed = "BAN_008";
        public const string UserNotBanned = "BAN_009";
        #endregion

        #region Health
        public const string DatabaseIsDown = "HEALTH_001";
        #endregion
    }
}
