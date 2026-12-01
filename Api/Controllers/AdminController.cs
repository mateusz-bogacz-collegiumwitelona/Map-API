using Api.Configuration;
using Api.Controllers.Base;
using Api.Mappers;
using Api.Request.Admin;
using Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Services.Interfaces;
using Services.Response.Admin;

namespace Api.Controllers
{
    [ApiController]
    [Route("api/admin")]
    [Authorize(Policy = AuthorizationConfiguration.AdminPolicy)]
    public sealed class AdminController : BaseController
    {
        [EndpointSummary("Get administrators")]
        [EndpointDescription("Returns a paginated list of active administrator accounts.")]
        [ProducesResponseType(
            typeof(Result<PagedResult<AdminResponse>>),
            StatusCodes.Status200OK)]
        [HttpGet("list")]
        public async Task<IActionResult> GetAdminListAsync(
            [FromQuery] AdminListRequest request,
            [FromServices] IAdminServices adminAccounts,
            [FromServices] AdminAccountMapper mapper)
        {
            var result = await adminAccounts.GetAdminListAsync(mapper.ToList(request));
            return HandleResult(result);
        }

        [EndpointSummary("Create an administrator")]
        [EndpointDescription(
            "Creates an administrator account, confirms its email address, assigns the Admin role and sends a welcome email.")]
        [ProducesResponseType(typeof(Result), StatusCodes.Status201Created)]
        [HttpPost("add")]
        public async Task<IActionResult> AddAdminAsync(
            [FromBody] CreateAdminRequest request,
            [FromServices] IAdminServices adminAccounts,
            [FromServices] AdminAccountMapper mapper)
        {
            var result = await adminAccounts.CreateAdminAsync(
                mapper.ToCreate(request),
                CurrentUserId);

            return HandleResult(result);
        }

        [EndpointSummary("Edit an administrator")]
        [EndpointDescription(
            "Updates an administrator's first name, last name and email, then sends a notification email.")]
        [ProducesResponseType(typeof(Result), StatusCodes.Status200OK)]
        [HttpPut("edit/{adminId:guid}")]
        public async Task<IActionResult> EditAdminAsync(
            [FromRoute] Guid adminId,
            [FromBody] EditAdminRequest request,
            [FromServices] IAdminServices adminAccounts,
            [FromServices] AdminAccountMapper mapper)
        {
            var result = await adminAccounts.EditAdminAsync(
                adminId,
                CurrentUserId,
                mapper.ToEdit(request));

            return HandleResult(result);
        }

        [EndpointSummary("Delete another administrator")]
        [EndpointDescription(
            "Soft-deletes another administrator and revokes their active refresh tokens. Administrators cannot delete themselves.")]
        [ProducesResponseType(typeof(Result), StatusCodes.Status200OK)]
        [HttpDelete("delete/{adminId:guid}")]
        public async Task<IActionResult> DeleteAdminAsync(
            [FromRoute] Guid adminId,
            [FromServices] IAdminServices adminAccounts)
        {
            var result = await adminAccounts.DeleteAdminAsync(adminId, CurrentUserId);
            return HandleResult(result);
        }

        [EndpointSummary("Send an administrator password reset link")]
        [EndpointDescription(
            "Generates a time-limited password reset token for another administrator and emails the reset link.")]
        [ProducesResponseType(typeof(Result), StatusCodes.Status200OK)]
        [HttpPost("password-reset/{adminId:guid}")]
        [EnableRateLimiting(RateLimitingConfiguration.AuthPolicy)]
        public async Task<IActionResult> TriggerPasswordResetAsync(
            [FromRoute] Guid adminId,
            [FromServices] IAdminServices adminAccounts)
        {
            var result = await adminAccounts.TriggerPasswordResetAsync(
                adminId,
                CurrentUserId);

            return HandleResult(result);
        }

        [AllowAnonymous]
        [EndpointSummary("Set a new administrator password")]
        [EndpointDescription(
            "Validates a time-limited password reset token and sets a new password for the administrator identified by the request.")]
        [ProducesResponseType(typeof(Result), StatusCodes.Status200OK)]
        [HttpPost("set-new-password")]
        [EnableRateLimiting(RateLimitingConfiguration.AuthPolicy)]
        public async Task<IActionResult> SetNewPasswordAsync(
            [FromBody] SetNewAdminPasswordRequest request,
            [FromServices] IAdminServices adminAccounts,
            [FromServices] AdminAccountMapper mapper)
        {
            var result = await adminAccounts.SetNewPasswordAsync(
                mapper.ToSetNewPassword(request));

            return HandleResult(result);
        }
    }
}