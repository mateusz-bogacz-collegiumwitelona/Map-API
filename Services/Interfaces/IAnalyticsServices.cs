using Domain.Common;
using Services.Response.Analytics;

namespace Services.Interfaces
{
    public interface IAnalyticsServices
    {
        Task<Result<TravelAnalyticsResponse>> GetTravelAnalyticsAsync(
            Guid currentUserId,
            Guid? targetUserId = null,
            int? year = null);
    }
}
