using Api.Mappers.Helper;
using Api.Request.Admin;
using Riok.Mapperly.Abstractions;
using Services.Command.Admin;

namespace Api.Mappers
{
    [Mapper]
    public partial class AdminAccountMapper : BaseMapper
    {
        public AdminListCommand ToList(AdminListRequest request)
            => new()
            {
                PageNumber = request.PageNumber,
                PageSize = request.PageSize,
                SortBy = ToLowerCase(request.SortBy),
                SortDescending = request.SortDescending,
                SearchTerm = Trim(request.SearchTerm)
            };

        [MapProperty(
            nameof(CreateAdminRequest.FirstName),
            nameof(CreateAdminCommand.FirstName),
            Use = nameof(NormalizeRequiredName))]
        [MapProperty(
            nameof(CreateAdminRequest.LastName),
            nameof(CreateAdminCommand.LastName),
            Use = nameof(NormalizeRequiredName))]
        [MapProperty(
            nameof(CreateAdminRequest.Email),
            nameof(CreateAdminCommand.Email),
            Use = nameof(Trim))]
        public partial CreateAdminCommand ToCreate(CreateAdminRequest request);

        [MapProperty(
            nameof(EditAdminRequest.FirstName),
            nameof(EditAdminCommand.FirstName),
            Use = nameof(NormalizeRequiredName))]
        [MapProperty(
            nameof(EditAdminRequest.LastName),
            nameof(EditAdminCommand.LastName),
            Use = nameof(NormalizeRequiredName))]
        [MapProperty(
            nameof(EditAdminRequest.Email),
            nameof(EditAdminCommand.Email),
            Use = nameof(Trim))]
        public partial EditAdminCommand ToEdit(EditAdminRequest request);

        [MapProperty(
            nameof(SetNewAdminPasswordRequest.Email),
            nameof(SetNewAdminPasswordCommand.Email),
            Use = nameof(Trim))]
        public partial SetNewAdminPasswordCommand ToSetNewPassword(
            SetNewAdminPasswordRequest request);
    }
}