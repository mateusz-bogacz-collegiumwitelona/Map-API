using Domain.Common;
using Services.Command.Admin;
using Services.Command.List;
using Services.Response.Admin;

namespace Services.Interfaces
{
    public interface IAdminServices
    {
        Task<Result<PagedResult<AdminResponse>>> GetAdminListAsync(
            BasicListCommand command);

        Task<Result> CreateAdminAsync(
            CreateAdminCommand command,
            Guid createdByAdminId);

        Task<Result> EditAdminAsync(
            Guid adminId,
            Guid currentAdminId,
            EditAdminCommand command);

        Task<Result> DeleteAdminAsync(
            Guid adminId,
            Guid currentAdminId);

        Task<Result> TriggerPasswordResetAsync(
            Guid adminId,
            Guid currentAdminId);

        Task<Result> SetNewPasswordAsync(
            SetNewAdminPasswordCommand command);
    }
}