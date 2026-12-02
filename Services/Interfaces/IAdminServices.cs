using Domain.Common;
using Services.Command.Admin;
using Services.Command.List;
using Services.Response.Admin;

namespace Services.Interfaces
{
    public interface IAdminServices
    {
        Task<Result<PagedResult<AdminResponse>>> GetAdminListAsync(
            BasicListCommand command,
            CancellationToken cancellationToken = default);

        Task<Result> CreateAdminAsync(
            CreateAdminCommand command,
            Guid createdByAdminId,
            CancellationToken cancellationToken = default);

        Task<Result> EditAdminAsync(
            Guid adminId,
            Guid currentAdminId,
            EditAdminCommand command,
            CancellationToken cancellationToken = default);

        Task<Result> DeleteAdminAsync(
            Guid adminId,
            Guid currentAdminId,
            CancellationToken cancellationToken = default);

        Task<Result> TriggerPasswordResetAsync(
            Guid adminId,
            Guid currentAdminId,
            CancellationToken cancellationToken = default);

        Task<Result> SetNewPasswordAsync(
            SetNewAdminPasswordCommand command,
            CancellationToken cancellationToken = default);
    }
}