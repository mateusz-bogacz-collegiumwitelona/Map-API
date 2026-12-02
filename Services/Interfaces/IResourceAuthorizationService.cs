using Domain.Common;

namespace Services.Interfaces
{
    /// <summary>
    /// Central place for profile visibility and resource ownership checks.
    /// Read access to another user's profile resources is granted only for public profiles;
    /// mutation access is granted only to the resource owner.
    /// </summary>
    public interface IResourceAuthorizationService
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
