using Api.Mappers.Helper;
using Api.Request.Admin;
using Riok.Mapperly.Abstractions;
using Services.Command.Admin;

namespace Api.Mappers
{
    [Mapper]
    public partial class AdminAccountMapper : BaseMapper
    {
        public CreateAdminCommand ToCreate(CreateAdminRequest request)
        => new()
        {
            FirstName = NormalizeRequiredName(request.FirstName),
            LastName = NormalizeRequiredName(request.LastName),
            Email = Trim(request.Email) ?? string.Empty,
            Password = request.Password
        };

        [MapProperty(
            nameof(EditAdminRequest.FirstName),
            nameof(EditAdminCommand.FirstName),
            Use = nameof(NormalizeNullableName))]
        [MapProperty(
            nameof(EditAdminRequest.LastName),
            nameof(EditAdminCommand.LastName),
            Use = nameof(NormalizeNullableName))]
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