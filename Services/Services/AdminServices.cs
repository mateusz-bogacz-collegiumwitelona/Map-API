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
using Services.Helpers;
using Services.Interfaces;
using Services.Interfaces.Auth;
using Services.Options;
using Services.Response.Admin;
using System.Data.Common;

namespace Services.Services
{
    public sealed class AdminServices : IAdminServices
    {
        private const string DeletedEmailDomain = "deleted.invalid";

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

        public async Task<Result<PagedResult<AdminResponse>>> GetAdminListAsync(
            AdminListCommand command,
            CancellationToken cancellationToken = default)
        {
            var token = _ctAccessor.ResolveCancellationToken(cancellationToken);

            var query = _context.Users
                .AsNoTracking()
                .Where(user => _context.UserRoles
                    .Where(userRole => userRole.UserId == user.Id)
                    .Join(
                        _context.Roles,
                        userRole => userRole.RoleId,
                        role => role.Id,
                        (_, role) => role.Name)
                    .Any(roleName => roleName == RolesConst.Admin));

            if (!string.IsNullOrWhiteSpace(command.SearchTerm))
            {
                var searchPattern = $"%{command.SearchTerm.Trim()}%";

                query = query.Where(user =>
                    EF.Functions.ILike(
                        EF.Functions.Unaccent(user.FirstName),
                        EF.Functions.Unaccent(searchPattern))
                    || EF.Functions.ILike(
                        EF.Functions.Unaccent(user.LastName),
                        EF.Functions.Unaccent(searchPattern))
                    || (user.Email != null
                        && EF.Functions.ILike(
                            EF.Functions.Unaccent(user.Email),
                            EF.Functions.Unaccent(searchPattern))));
            }

            query = command.SortBy?.ToLowerInvariant() switch
            {
                "firstname" => command.SortDescending
                    ? query.OrderByDescending(user => user.FirstName).ThenBy(user => user.Id)
                    : query.OrderBy(user => user.FirstName).ThenBy(user => user.Id),

                "lastname" => command.SortDescending
                    ? query.OrderByDescending(user => user.LastName).ThenBy(user => user.Id)
                    : query.OrderBy(user => user.LastName).ThenBy(user => user.Id),

                "email" => command.SortDescending
                    ? query.OrderByDescending(user => user.Email).ThenBy(user => user.Id)
                    : query.OrderBy(user => user.Email).ThenBy(user => user.Id),

                _ => command.SortDescending
                    ? query.OrderByDescending(user => user.CreatedAt).ThenBy(user => user.Id)
                    : query.OrderBy(user => user.CreatedAt).ThenBy(user => user.Id)
            };

            var response = query.Select(user => new AdminResponse
            {
                Id = user.Id,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Email = user.Email ?? string.Empty,
                CreatedAt = user.CreatedAt,
                UpdatedAt = user.UpdatedAt
            });

            return await response.ToPagedResultAsync(
                command.PageNumber,
                command.PageSize,
                _logger,
                "Administrators",
                token);
        }

        public async Task<Result> CreateAdminAsync(
            CreateAdminCommand command,
            Guid createdByAdminId,
            CancellationToken cancellationToken = default)
        {
            var token = _ctAccessor.ResolveCancellationToken(cancellationToken);

            if (await _userManager.FindByEmailAsync(command.Email) is not null)
            {
                return EmailTaken();
            }

            if (!await _roleManager.RoleExistsAsync(RolesConst.Admin))
            {
                throw new InvalidOperationException("The Admin role has not been seeded.");
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync(token);

            var admin = new User
            {
                UserName = command.Email,
                Email = command.Email,
                FirstName = command.FirstName,
                LastName = command.LastName,
                EmailConfirmed = true,
                IsPublic = false
            };

            var createResult = await _userManager.CreateAsync(admin, command.Password);

            if (!createResult.Succeeded)
            {
                return IdentityFailure(createResult);
            }

            var roleResult = await _userManager.AddToRoleAsync(admin, RolesConst.Admin);

            if (!roleResult.Succeeded)
            {
                return IdentityFailure(roleResult);
            }

            await transaction.CommitAsync(token);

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
            EditAdminCommand command,
            CancellationToken cancellationToken = default)
        {
            var token = _ctAccessor.ResolveCancellationToken(cancellationToken);
            var admin = await FindAdminAsync(adminId, token);

            if (admin is null)
            {
                return AdminNotFound();
            }

            var userWithEmail = await _userManager.FindByEmailAsync(command.Email);

            if (userWithEmail is not null && userWithEmail.Id != admin.Id)
            {
                return EmailTaken();
            }

            var oldFirstName = admin.FirstName;
            var oldLastName = admin.LastName;
            var oldEmail = admin.Email ?? string.Empty;

            await using var transaction =
                await _context.Database.BeginTransactionAsync(token);

            try
            {
                admin.FirstName = command.FirstName;
                admin.LastName = command.LastName;

                var emailResult = await _userManager.SetEmailAsync(admin, command.Email);

                if (!emailResult.Succeeded)
                {
                    return IdentityFailure(emailResult);
                }

                var userNameResult =
                    await _userManager.SetUserNameAsync(admin, command.Email);

                if (!userNameResult.Succeeded)
                {
                    return IdentityFailure(userNameResult);
                }

                admin.EmailConfirmed = true;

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
                admin,
                oldFirstName,
                oldLastName,
                oldEmail);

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
            Guid currentAdminId,
            CancellationToken cancellationToken = default)
        {
            var token = _ctAccessor.ResolveCancellationToken(cancellationToken);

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
            Guid currentAdminId,
            CancellationToken cancellationToken = default)
        {
            var token = _ctAccessor.ResolveCancellationToken(cancellationToken);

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
            SetNewAdminPasswordCommand command,
            CancellationToken cancellationToken = default)
        {
            var token = _ctAccessor.ResolveCancellationToken(cancellationToken);
            var admin = await _userManager.FindByEmailAsync(command.Email);

            if (admin is null || !await _userManager.IsInRoleAsync(admin, RolesConst.Admin))
            {
                return AdminNotFound();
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

                return Result.Failure(
                    message: invalidToken
                        ? "The password reset token is invalid, expired or already used."
                        : "The new password does not meet the password requirements.",
                    errorCode: invalidToken
                        ? ErrorCodes.PasswordResetTokenInvalid
                        : ErrorCodes.ValidationError,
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
        {
            var separator = _adminPanelOptions.PasswordResetUrl.Contains('?')
                ? '&'
                : '?';

            return $"{_adminPanelOptions.PasswordResetUrl}{separator}" +
                $"email={Uri.EscapeDataString(email)}&" +
                $"token={Uri.EscapeDataString(resetToken)}";
        }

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
            User admin,
            string oldFirstName,
            string oldLastName,
            string oldEmail)
        {
            try
            {
                await _emailService.SendAdminProfileUpdatedEmailAsync(
                    admin.Email!,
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

        private static bool IsUniqueViolation(DbUpdateException exception)
            => exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation
            };
    }
}