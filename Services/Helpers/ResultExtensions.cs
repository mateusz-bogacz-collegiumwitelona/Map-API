using Domain.Common;
using Domain.Const;

namespace Services.Helpers
{
    public static class ResultExtensions
    {
        public static Result<T> ToFailure<T>(this Result result)
            => Result<T>.Failure(
                message: result.Message ?? "Request failed.",
                errorCode: result.ErrorCode ?? ErrorCodes.InternalError,
                statusCode: result.StatusCode,
                errors: result.Errors);
    }
}
