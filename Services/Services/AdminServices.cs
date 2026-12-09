using Domain.Common;
using Domain.Const;
using Domain.Models;
using Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Services.Accessors.Interfaces;
using Services.Command.Admin;
using Services.Command.List;
using Services.Helpers;
using Services.Interfaces;
using Services.Interfaces.Auth;
using Services.Options;
using Services.Response.Admin;
using Services.QueryExtension;
using Microsoft.AspNetCore.WebUtilities;

namespace Services.Services
{
    public sealed class AdminServices : IAdminServices
    {
        private const string DeletedEmailDomain = "deleted.invalid";

        private CancellationToken CancellationToken => _ctAccessor.Token;

        private readonly AppDbContext _context;
        private readonly UserManager<User> _userManager;
        private readonly RoleManager<IdentityRole<Guid>> _roleManager;
        private readonly ITokenService _tokenService;
        private readonly IEmailService _emailService;
        private readonly AdminPanelOptions _adminPanelOptions;
        private readonly ILogger<AdminServices> _logger;
        private readonly ICancellationTokenAccessor _ctAccessor;

        public AdminServices(
            AppDbContext context,
            UserManager<User> userManager,
            RoleManager<IdentityRole<Guid>> roleManager,
            ITokenService tokenService,
            IEmailService emailService,
            IOptions<AdminPanelOptions> adminPanelOptions,
            ILogger<AdminServices> logger,
            ICancellationTokenAccessor ctAccessor)
        {
            _context = context;
            _userManager = userManager;
            _roleManager = roleManager;
            _tokenService = tokenService;
            _emailService = emailService;
            _adminPanelOptions = adminPanelOptions.Value;
            _logger = logger;
            _ctAccessor = ctAccessor;
        }

        public Task<Result<PagedResult<AdminResponse>>> GetAdminListAsync(
            BasicListCommand command)
            => _context.Users
                .AsNoTracking()
                .ApplyAdminRoleFilter(_context)
                .ApplySearch(command.SearchTerm)
                .ApplySorting(command.SortBy, command.SortDescending)
                .Select(user => new AdminResponse
                {
                    Id = user.Id,
                    FirstName = user.FirstName,
                    LastName = user.LastName,
                    Email = user.Email ?? string.Empty,
                    CreatedAt = user.CreatedAt,
                    UpdatedAt = user.UpdatedAt
                })
                .ToPagedResultAsync(
                    command.PageNumber,
                    command.PageSize,
                    _logger,
                    "Administrators",
                    CancellationToken);

        public async Task<Result> CreateAdminAsync(
            CreateAdminCommand command,
            Guid createdByAdminId)
        {
            var token = CancellationToken;

            if (await _userManager.FindByEmailAsync(command.Email) is not null)
            {
                return EmailTaken();
            }

            if (!await _roleManager.RoleExistsAsync(RolesConst.Admin))
            {
                throw new InvalidOperationException("The Admin role has not been seeded.");
            }

            var admin = new User
            {
                UserName = command.Email,
                Email = command.Email,
                FirstName = command.FirstName,
                LastName = command.LastName,
                EmailConfirmed = true,
                IsPublic = false
            };

            await using var transaction =
                await _context.Database.BeginTransactionAsync(token);

            try
            {
                var createResult = await _userManager.CreateAsync(
                    admin,
                    command.Password);

                if (!createResult.Succeeded)
                {
                    await transaction.RollbackAsync(token);
                    return IdentityFailure(createResult);
                }

                var roleResult = await _userManager.AddToRoleAsync(
                    admin,
                    RolesConst.Admin);

                if (!roleResult.Succeeded)
                {
                    await transaction.RollbackAsync(token);
                    return IdentityFailure(roleResult);
                }

                await transaction.CommitAsync(token);
            }
            catch (DbUpdateException exception) when (IsUniqueViolation(exception))
            {
                await transaction.RollbackAsync(token);
                return EmailTaken();
            }

            await SendWelcomeEmailSafeAsync(admin);

            _logger.LogInformation(
                "Admin {CreatedByAdminId} created administrator account {AdminId}",
                createdByAdminId,
                admin.Id);

            return Result.Success(
                message: "Administrator account created successfully.",
                statusCode: StatusCodes.Status201Created);
        }

        public async Task<Result> EditAdminAsync(
            Guid adminId,
            Guid currentAdminId,
            EditAdminCommand command)
        {
            var token = CancellationToken;
            var admin = await FindAdminAsync(adminId, token);

            if (admin is null)
            {
                return AdminNotFound();
            }

            var oldFirstName = admin.FirstName;
            var oldLastName = admin.LastName;
            var oldEmail = admin.Email ?? string.Empty;

            var newEmail = string.IsNullOrWhiteSpace(command.Email)
                ? oldEmail
                : command.Email.Trim();

            var emailChanged = !string.Equals(
                newEmail,
                oldEmail,
                StringComparison.OrdinalIgnoreCase);

            if (emailChanged)
            {
                var userWithEmail = await _userManager.FindByEmailAsync(newEmail);

                if (userWithEmail is not null && userWithEmail.Id != admin.Id)
                {
                    return EmailTaken();
                }
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync(token);

            try
            {
                if (!string.IsNullOrWhiteSpace(command.FirstName))
                {
                    admin.FirstName = command.FirstName;
                }

                if (!string.IsNullOrWhiteSpace(command.LastName))
                {
                    admin.LastName = command.LastName;
                }

                if (emailChanged)
                {
                    var emailResult = await _userManager.SetEmailAsync(admin, newEmail);

                    if (!emailResult.Succeeded)
                    {
                        return IdentityFailure(emailResult);
                    }

                    var userNameResult =
                        await _userManager.SetUserNameAsync(admin, newEmail);

                    if (!userNameResult.Succeeded)
                    {
                        return IdentityFailure(userNameResult);
                    }

                    admin.EmailConfirmed = true;
                }

                var updateResult = await _userManager.UpdateAsync(admin);

                if (!updateResult.Succeeded)
                {
                    return IdentityFailure(updateResult);
                }

                await transaction.CommitAsync(token);
            }
            catch (DbUpdateException exception) when (IsUniqueViolation(exception))
            {
                return EmailTaken();
            }

            await SendProfileUpdatedEmailSafeAsync(
                    admin.Email!,
                    admin,
                    oldFirstName,
                    oldLastName,
                    oldEmail);

            if (emailChanged && !string.IsNullOrWhiteSpace(oldEmail))
            {
                await SendProfileUpdatedEmailSafeAsync(
                    oldEmail,
                    admin,
                    oldFirstName,
                    oldLastName,
                    oldEmail);
            }

            _logger.LogInformation(
                "Admin {CurrentAdminId} updated administrator account {AdminId}",
                currentAdminId,
                adminId);

            return Result.Success(
                message: "Administrator account updated successfully.",
                statusCode: StatusCodes.Status200OK);
        }

        public async Task<Result> DeleteAdminAsync(
            Guid adminId,
            Guid currentAdminId)
        {
            var token = CancellationToken;

            if (adminId == currentAdminId)
            {
                return Result.Failure(
                    message: "You cannot delete your own administrator account.",
                    errorCode: ErrorCodes.InvalidOperation,
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var admin = await FindAdminAsync(adminId, token);

            if (admin is null)
            {
                return AdminNotFound();
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync(token);

            await _tokenService.RevokeAllUserRefreshTokensAsync(admin.Id, token);

            await _context.EmailVerificationCodes
                .Where(code => code.UserId == admin.Id)
                .ExecuteDeleteAsync(token);

            Anonymize(admin);
            _context.Users.Remove(admin);

            await _context.SaveChangesAsync(token);
            await transaction.CommitAsync(token);

            _logger.LogInformation(
                "Admin {CurrentAdminId} soft-deleted administrator account {AdminId}",
                currentAdminId,
                adminId);

            return Result.Success(
                message: "Administrator account deleted successfully.",
                statusCode: StatusCodes.Status200OK);
        }

        public async Task<Result> TriggerPasswordResetAsync(
            Guid adminId,
            Guid currentAdminId)
        {
            var token = CancellationToken;

            if (adminId == currentAdminId)
            {
                return Result.Failure(
                    message: "An administrator cannot trigger their own password reset.",
                    errorCode: ErrorCodes.InvalidOperation,
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var admin = await FindAdminAsync(adminId, token);

            if (admin is null || string.IsNullOrWhiteSpace(admin.Email))
            {
                return AdminNotFound();
            }

            var resetToken = await _userManager.GeneratePasswordResetTokenAsync(admin);
            var resetLink = BuildPasswordResetLink(admin.Email, resetToken);

            await SendPasswordResetEmailSafeAsync(admin, resetLink);

            _logger.LogInformation(
                "Admin {CurrentAdminId} triggered a password reset for administrator {AdminId}",
                currentAdminId,
                adminId);

            return Result.Success(
                message: "Password reset email sent successfully.",
                statusCode: StatusCodes.Status200OK);
        }

        public async Task<Result> SetNewPasswordAsync(
            SetNewAdminPasswordCommand command)
        {
            var token = CancellationToken;
            var admin = await _userManager.FindByEmailAsync(command.Email);

            if (admin is null || !await _userManager.IsInRoleAsync(admin, RolesConst.Admin))
            {
                return InvalidPasswordResetToken();
            }


            await using var transaction =
                await _context.Database.BeginTransactionAsync(token);

            var resetResult = await _userManager.ResetPasswordAsync(
                admin,
                command.Token,
                command.NewPassword);

            if (!resetResult.Succeeded)
            {
                var invalidToken = resetResult.Errors
                    .Any(error => error.Code == "InvalidToken");

                if (invalidToken)
                {
                    return InvalidPasswordResetToken();
                }

                return Result.Failure(
                    message: "The new password does not meet the password requirements.",
                    errorCode: ErrorCodes.ValidationError,
                    statusCode: StatusCodes.Status400BadRequest,
                    errors: resetResult.Errors
                        .Select(error => error.Description)
                        .ToList());
            }

            await _tokenService.RevokeAllUserRefreshTokensAsync(admin.Id, token);
            await transaction.CommitAsync(token);

            _logger.LogInformation(
                "Administrator {AdminId} completed a password reset",
                admin.Id);

            return Result.Success(
                message: "Administrator password updated successfully.",
                statusCode: StatusCodes.Status200OK);
        }

        private async Task<User?> FindAdminAsync(Guid adminId, CancellationToken token)
        {
            var user = await _context.Users
                .FirstOrDefaultAsync(candidate => candidate.Id == adminId, token);

            if (user is null || !await _userManager.IsInRoleAsync(user, RolesConst.Admin))
            {
                return null;
            }

            return user;
        }

        private string BuildPasswordResetLink(string email, string resetToken)
            => QueryHelpers.AddQueryString(
                _adminPanelOptions.PasswordResetUrl,
        new Dictionary<string, string?>
        {
            ["email"] = email,
            ["token"] = resetToken
        });

        private async Task SendWelcomeEmailSafeAsync(User admin)
        {
            try
            {
                await _emailService.SendAdminWelcomeEmailAsync(
                    admin.Email!,
                    admin.FirstName,
                    _ctAccessor.Token);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(
                    exception,
                    "Failed to send administrator welcome email to {AdminId}",
                    admin.Id);
            }
        }

        private async Task SendProfileUpdatedEmailSafeAsync(
            string recipientEmail,
            User admin,
            string oldFirstName,
            string oldLastName,
            string oldEmail)
        {
            try
            {
                await _emailService.SendAdminProfileUpdatedEmailAsync(
                    recipientEmail,
                    admin.FirstName,
                    oldFirstName,
                    oldLastName,
                    oldEmail,
                    admin.FirstName,
                    admin.LastName,
                    admin.Email!,
                    _ctAccessor.Token);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(
                    exception,
                    "Failed to send administrator profile update email to {AdminId}",
                    admin.Id);
            }
        }

        private async Task SendPasswordResetEmailSafeAsync(User admin, string resetLink)
        {
            try
            {
                await _emailService.SendAdminPasswordResetEmailAsync(
                    admin.Email!,
                    admin.FirstName,
                    resetLink,
                    AdminPasswordResetConst.TokenLifetimeMinutes,
                    _ctAccessor.Token);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(
                    exception,
                    "Failed to send administrator password reset email to {AdminId}",
                    admin.Id);
            }
        }

        private static void Anonymize(User admin)
        {
            var deletedEmail = $"deleted-{admin.Id:N}@{DeletedEmailDomain}";

            admin.Email = deletedEmail;
            admin.NormalizedEmail = deletedEmail.ToUpperInvariant();
            admin.UserName = deletedEmail;
            admin.NormalizedUserName = deletedEmail.ToUpperInvariant();
            admin.EmailConfirmed = false;
            admin.PasswordHash = null;
            admin.PhoneNumber = null;
            admin.PhoneNumberConfirmed = false;
            admin.FirstName = "Deleted";
            admin.LastName = "Administrator";
            admin.Bio = null;
            admin.IsPublic = false;
            admin.SecurityStamp = Guid.NewGuid().ToString("N");
            admin.ConcurrencyStamp = Guid.NewGuid().ToString();
        }

        private static Result IdentityFailure(IdentityResult identityResult)
        {
            var errors = identityResult.Errors
                .Select(error => error.Description)
                .ToList();

            var duplicate = identityResult.Errors
                .Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName");

            return Result.Failure(
                message: duplicate
                    ? "This email address is already in use."
                    : "Administrator account data is invalid.",
                errorCode: duplicate
                    ? ErrorCodes.EmailTaken
                    : ErrorCodes.ValidationError,
                statusCode: duplicate
                    ? StatusCodes.Status409Conflict
                    : StatusCodes.Status400BadRequest,
                errors: errors);
        }

        private static Result EmailTaken()
            => Result.Failure(
                message: "This email address is already in use.",
                errorCode: ErrorCodes.EmailTaken,
                statusCode: StatusCodes.Status409Conflict);

        private static Result AdminNotFound()
            => Result.Failure(
                message: "Administrator account was not found.",
                errorCode: ErrorCodes.NotFound,
                statusCode: StatusCodes.Status404NotFound);

        private static Result InvalidPasswordResetToken()
            => Result.Failure(
                message: "The password reset token is invalid, expired or already used.",
                errorCode: ErrorCodes.PasswordResetTokenInvalid,
                statusCode: StatusCodes.Status400BadRequest);

        private static bool IsUniqueViolation(DbUpdateException exception)
            => exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation
            };
    }
}