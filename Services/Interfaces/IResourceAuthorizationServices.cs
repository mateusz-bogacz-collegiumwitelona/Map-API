using Domain.Common;

namespace Services.Interfaces
{
    public interface IResourceAuthorizationServices
    {
        Task<Result<Guid>> EnsureCanReadProfileAsync(
            Guid currentUserId,
            Guid? targetUserId = null,
            CancellationToken ct = default);

        Task<Result> EnsureCanModifyTripAsync(
            Guid currentUserId,
            Guid tripId,
            CancellationToken ct = default);

        Task<Result> EnsureCanModifyTripSegmentAsync(
            Guid currentUserId,
            Guid segmentId,
            CancellationToken ct = default);
    }
}
