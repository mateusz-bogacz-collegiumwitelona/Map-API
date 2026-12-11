using Microsoft.AspNetCore.Mvc;

namespace Api.Request.Analytics
{
    public sealed record TravelAnalyticsRequest
    {
        [FromQuery(Name = "userId")]
        public Guid? UserId { get; init; }

        [FromQuery(Name = "year")]
        public int? Year { get; init; }
    }
}
