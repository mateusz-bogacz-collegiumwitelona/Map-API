using Domain.Const;
using Domain.Models;
using Infrastructure;
using Infrastructure.Interceptors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Services.Accessors.Interfaces;
using Services.Command.Admin;
using Services.Command.List;
using Services.Interfaces;
using Services.Interfaces.Auth;
using Services.Options;
using Services.Services;
using Services.Services.Auth;
using Testcontainers.PostgreSql;
using Tests.Fakes;

namespace Tests.Services
{
    public sealed class AdminServicesTest
    {
        private const string Password = "Haslo123!";

        private static PostgreSqlContainer _dbContainer = null!;
        private static string _connectionString = null!;

        private ServiceProvider _serviceProvider = null!;
        private IServiceScope _scope = null!;
        private string _schema = null!;
        private FakeEmailService _emailService = null!;

        private AppDbContext Context =>
            _scope.ServiceProvider.GetRequiredService<AppDbContext>();

        private UserManager<User> UserManager =>
            _scope.ServiceProvider.GetRequiredService<UserManager<User>>();

        private ITokenService TokenService =>
            _scope.ServiceProvider.GetRequiredService<ITokenService>();

        private IAdminServices Sut =>
            _scope.ServiceProvider.GetRequiredService<IAdminServices>();

        [Before(Class)]
        public static async Task SetupClassAsync()
        {
            _dbContainer = new PostgreSqlBuilder("postgis/postgis:18-3.6")
                .WithDatabase("testdb")
                .WithUsername("testuser")
                .WithPassword("testpassword")
                .WithCommand(
                    "-c", "max_connections=300",
                    "-c", "max_locks_per_transaction=1024",
                    "-c", "shared_buffers=256MB")
                .Build();

            await _dbContainer.StartAsync();
            _connectionString = _dbContainer.GetConnectionString();

            using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();

            using var command = connection.CreateCommand();
            command.CommandText = "CREATE EXTENSION IF NOT EXISTS unaccent;";
            await command.ExecuteNonQueryAsync();
        }

        [After(Class)]
        public static async Task CleanupClassAsync()
        {
            await _dbContainer.DisposeAsync();
        }

        [Before(Test)]
        public async Task SetupAsync()
        {
            _schema = $"test_admin_{Guid.NewGuid():N}";

            using (var connection = new NpgsqlConnection(_connectionString))
            {
                await connection.OpenAsync();

                using var command = connection.CreateCommand();
                command.CommandText = $"CREATE SCHEMA IF NOT EXISTS {_schema};";
                await command.ExecuteNonQueryAsync();
            }

            var schemaConnectionString =
                $"{_connectionString};SearchPath={_schema},public";

            var dbOptions = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(schemaConnectionString, options =>
                {
                    options.UseNetTopologySuite();
                })
                .AddInterceptors(new SoftDeleteInterceptor())
                .Options;

            _emailService = new FakeEmailService();

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDataProtection();
            services.AddScoped<ICancellationTokenAccessor, FakeCancellationTokenAccessor>();
            services.AddScoped<AppDbContext>(_ => new AppDbContext(dbOptions));

            services.AddIdentity<User, IdentityRole<Guid>>(options =>
            {
                options.Password.RequireDigit = true;
                options.Password.RequireUppercase = true;
                options.Password.RequiredLength = 8;
                options.Password.RequiredUniqueChars = 1;
            })
                .AddEntityFrameworkStores<AppDbContext>()
                .AddDefaultTokenProviders();

            services.Configure<DataProtectionTokenProviderOptions>(options =>
            {
                options.TokenLifespan = TimeSpan.FromMinutes(30);
            });

            services.Configure<JwtOptions>(options =>
            {
                options.SecretKey = "test-secret-key-with-at-least-32-characters";
                options.Issuer = "MAP-API-Tests";
                options.Audience = "MAP-API-Tests";
                options.AccessTokenExpirationMinutes = 15;
                options.RefreshTokenExpirationDays = 7;
            });

            services.Configure<AdminPanelOptions>(options =>
            {
                options.PasswordResetUrl =
                    "https://admin.example.com/reset-password";
            });

            services.AddSingleton<IEmailService>(_emailService);
            services.AddScoped<ITokenService, TokenService>();
            services.AddScoped<IAdminServices, AdminServices>();

            _serviceProvider = services.BuildServiceProvider();
            _scope = _serviceProvider.CreateScope();

            await Context.Database.ExecuteSqlRawAsync(
                Context.Database.GenerateCreateScript());

            var roleManager =
                _scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

            await roleManager.CreateAsync(new IdentityRole<Guid>(RolesConst.Admin));
            await roleManager.CreateAsync(new IdentityRole<Guid>(RolesConst.User));
        }

        [After(Test)]
        public async Task CleanupAsync()
        {
            _scope?.Dispose();

            if (_serviceProvider is not null)
            {
                await _serviceProvider.DisposeAsync();
            }

            using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();

            using var command = connection.CreateCommand();
            command.CommandText = $"DROP SCHEMA IF EXISTS {_schema} CASCADE;";
            await command.ExecuteNonQueryAsync();
        }

        [Test]
        public async Task GetAdminListAsync_ReturnsOnlyActiveAdministrators()
        {
            var firstAdmin = await CreateUserAsync("first@example.pl", RolesConst.Admin);
            var deletedAdmin = await CreateUserAsync("deleted@example.pl", RolesConst.Admin);
            await CreateUserAsync("user@example.pl", RolesConst.User);

            Context.Users.Remove(deletedAdmin);
            await Context.SaveChangesAsync();

            var result = await Sut.GetAdminListAsync(
                new BasicListCommand
                {
                    PageNumber = 1,
                    PageSize = 10
                });

            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(result.Data!.TotalCount).IsEqualTo(1);
            await Assert.That(result.Data.Items.Single().Id).IsEqualTo(firstAdmin.Id);
        }

        [Test]
        public async Task GetAdminListAsync_AppliesSearchSortingAndPagination()
        {
            await CreateUserAsync("match-a@example.pl", RolesConst.Admin);
            var secondMatch = await CreateUserAsync("match-b@example.pl", RolesConst.Admin);
            await CreateUserAsync("other@example.pl", RolesConst.Admin);
            await CreateUserAsync("match-user@example.pl", RolesConst.User);

            var result = await Sut.GetAdminListAsync(
                new BasicListCommand
                {
                    SearchTerm = "match",
                    SortBy = "email",
                    SortDescending = false,
                    PageNumber = 2,
                    PageSize = 1
                });

            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(result.Data!.TotalCount).IsEqualTo(2);
            await Assert.That(result.Data.Items.Single().Id).IsEqualTo(secondMatch.Id);
        }

        [Test]
        public async Task CreateAdminAsync_AssignsAdminRoleConfirmsEmailAndSendsWelcome()
        {
            var creator = await CreateUserAsync("creator@example.pl", RolesConst.Admin);

            var result = await Sut.CreateAdminAsync(
                new CreateAdminCommand
                {
                    FirstName = "Anna",
                    LastName = "Nowak",
                    Email = "anna@example.pl",
                    Password = Password
                },
                creator.Id);

            var created = await UserManager.FindByEmailAsync("anna@example.pl");

            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status201Created);
            await Assert.That(created).IsNotNull();
            await Assert.That(created!.EmailConfirmed).IsTrue();
            await Assert.That(await UserManager.IsInRoleAsync(created, RolesConst.Admin)).IsTrue();
            await Assert.That(_emailService.SentEmails.Single().Type)
                .IsEqualTo(FakeEmailService.AdminWelcomeType);
        }

        [Test]
        public async Task CreateAdminAsync_WhenEmailIsTaken_ReturnsConflict()
        {
            var creator = await CreateUserAsync("creator@example.pl", RolesConst.Admin);
            await CreateUserAsync("taken@example.pl", RolesConst.User);

            var result = await Sut.CreateAdminAsync(
                new CreateAdminCommand
                {
                    FirstName = "Anna",
                    LastName = "Nowak",
                    Email = "taken@example.pl",
                    Password = Password
                },
                creator.Id);

            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status409Conflict);
        }

        [Test]
        public async Task EditAdminAsync_UpdatesAnotherAdminAndSendsBeforeAfterNotification()
        {
            var editor = await CreateUserAsync("editor@example.pl", RolesConst.Admin);
            var target = await CreateUserAsync("target@example.pl", RolesConst.Admin);

            var result = await Sut.EditAdminAsync(
                target.Id,
                editor.Id,
                new EditAdminCommand
                {
                    FirstName = "Adam",
                    LastName = "Nowak",
                    Email = "updated@example.pl"
                });

            var updated = await UserManager.FindByEmailAsync("updated@example.pl");
            var emails = _emailService.SentEmails;
            var newAddressEmail = emails.Single(email => email.To == "updated@example.pl");
            var oldAddressEmail = emails.Single(email => email.To == "target@example.pl");

            await Assert.That(emails.Count).IsEqualTo(2);
            await Assert.That(newAddressEmail.Type)
                .IsEqualTo(FakeEmailService.AdminProfileUpdatedType);
            await Assert.That(newAddressEmail.OldEmail).IsEqualTo("target@example.pl");
            await Assert.That(newAddressEmail.NewEmail).IsEqualTo("updated@example.pl");
            await Assert.That(oldAddressEmail.Type)
                .IsEqualTo(FakeEmailService.AdminProfileUpdatedType);
            await Assert.That(oldAddressEmail.OldEmail).IsEqualTo("target@example.pl");
            await Assert.That(oldAddressEmail.NewEmail).IsEqualTo("updated@example.pl");
        }

        [Test]
        public async Task EditAdminAsync_WhenOnlyFirstNameIsProvided_KeepsOtherFieldsUnchanged()
        {
            var editor = await CreateUserAsync("editor@example.pl", RolesConst.Admin);
            var target = await CreateUserAsync("target@example.pl", RolesConst.Admin);

            var result = await Sut.EditAdminAsync(
                target.Id,
                editor.Id,
                new EditAdminCommand
                {
                    FirstName = "Adam"
                });

            var updated = await UserManager.FindByEmailAsync("target@example.pl");
            var email = _emailService.SentEmails.Single();

            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(updated).IsNotNull();
            await Assert.That(updated!.FirstName).IsEqualTo("Adam");
            await Assert.That(updated.LastName).IsEqualTo("Admin");
            await Assert.That(updated.Email).IsEqualTo("target@example.pl");
            await Assert.That(email.NewEmail).IsEqualTo("target@example.pl");
        }

        [Test]
        public async Task EditAdminAsync_AllowsAdministratorToEditTheirOwnProfile()
        {
            var admin = await CreateUserAsync("admin@example.pl", RolesConst.Admin);

            var result = await Sut.EditAdminAsync(
                admin.Id,
                admin.Id,
                new EditAdminCommand
                {
                    LastName = "Nowak"
                });

            var updated = await UserManager.FindByIdAsync(admin.Id.ToString());

            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(updated).IsNotNull();
            await Assert.That(updated!.FirstName).IsEqualTo("Test");
            await Assert.That(updated.LastName).IsEqualTo("Nowak");
            await Assert.That(updated.Email).IsEqualTo("admin@example.pl");
        }

        [Test]
        public async Task DeleteAdminAsync_WhenTargetIsCaller_ReturnsForbidden()
        {
            var admin = await CreateUserAsync("admin@example.pl", RolesConst.Admin);

            var result = await Sut.DeleteAdminAsync(admin.Id, admin.Id);

            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);

            var stillExists = await Context.Users.AnyAsync(user => user.Id == admin.Id);
            await Assert.That(stillExists).IsTrue();
        }

        [Test]
        public async Task DeleteAdminAsync_SoftDeletesOtherAdminAndRevokesRefreshTokens()
        {
            var caller = await CreateUserAsync("caller@example.pl", RolesConst.Admin);
            var target = await CreateUserAsync("target@example.pl", RolesConst.Admin);

            var refreshToken = await TokenService.CreateRefreshTokenAsync(target.Id);

            Context.ChangeTracker.Clear();

            var result = await Sut.DeleteAdminAsync(target.Id, caller.Id);

            var deleted = await Context.Users
                .IgnoreQueryFilters()
                .SingleAsync(user => user.Id == target.Id);

            var revokedToken = await Context.RefreshTokens
                .SingleAsync(item => item.Id == refreshToken.Id);

            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(deleted.IsDeleted).IsTrue();
            await Assert.That(deleted.DeletedAt).IsNotNull();
            await Assert.That(revokedToken.IsRevoked).IsTrue();
            await Assert.That(revokedToken.RevokedAt).IsNotNull();
        }

        [Test]
        public async Task PasswordResetAsync_WhenTokenIsExpired_ReturnsBadRequest()
        {
            var target = await CreateUserAsync("target@example.pl", RolesConst.Admin);

            var tokenOptions = _scope.ServiceProvider
                .GetRequiredService<IOptions<DataProtectionTokenProviderOptions>>();

            tokenOptions.Value.TokenLifespan = TimeSpan.FromMinutes(-1);

            var expiredToken = await UserManager.GeneratePasswordResetTokenAsync(target);

            var result = await Sut.SetNewPasswordAsync(
                new SetNewAdminPasswordCommand
                {
                    Email = target.Email!,
                    Token = expiredToken,
                    NewPassword = "InneHaslo123!"
                });

            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
            await Assert.That(result.ErrorCode)
                .IsEqualTo(ErrorCodes.PasswordResetTokenInvalid);
        }

        [Test]
        public async Task TriggerPasswordResetAsync_WhenTargetIsCaller_ReturnsForbidden()
        {
            var admin = await CreateUserAsync("admin@example.pl", RolesConst.Admin);

            var result = await Sut.TriggerPasswordResetAsync(admin.Id, admin.Id);

            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);
            await Assert.That(_emailService.SentEmails).IsEmpty();
        }

        [Test]
        public async Task PasswordResetAsync_ValidTokenChangesPasswordAndCannotBeReused()
        {
            var requester = await CreateUserAsync("requester@example.pl", RolesConst.Admin);
            var target = await CreateUserAsync("target@example.pl", RolesConst.Admin);

            var triggerResult = await Sut.TriggerPasswordResetAsync(
                target.Id,
                requester.Id);

            var resetEmail = _emailService.SentEmails.Single();
            var token = ExtractToken(resetEmail.ResetLink!);

            var resetResult = await Sut.SetNewPasswordAsync(
                new SetNewAdminPasswordCommand
                {
                    Email = target.Email!,
                    Token = token,
                    NewPassword = "InneHaslo123!"
                });

            var replayResult = await Sut.SetNewPasswordAsync(
                new SetNewAdminPasswordCommand
                {
                    Email = target.Email!,
                    Token = token,
                    NewPassword = "TrzecieHaslo123!"
                });

            var updated = await UserManager.FindByEmailAsync(target.Email!);

            await Assert.That(triggerResult.IsSuccess).IsTrue();
            await Assert.That(resetResult.IsSuccess).IsTrue();
            await Assert.That(replayResult.IsSuccess).IsFalse();
            await Assert.That(replayResult.ErrorCode)
                .IsEqualTo(ErrorCodes.PasswordResetTokenInvalid);
            await Assert.That(await UserManager.CheckPasswordAsync(
                updated!,
                "InneHaslo123!")).IsTrue();
        }

        [Test]
        public async Task PasswordResetAsync_WhenTokenIsInvalid_ReturnsBadRequest()
        {
            var target = await CreateUserAsync("target@example.pl", RolesConst.Admin);

            var result = await Sut.SetNewPasswordAsync(
                new SetNewAdminPasswordCommand
                {
                    Email = target.Email!,
                    Token = "invalid-token",
                    NewPassword = "InneHaslo123!"
                });

            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
            await Assert.That(result.ErrorCode)
                .IsEqualTo(ErrorCodes.PasswordResetTokenInvalid);
        }

        [Test]
        public async Task PasswordResetAsync_WhenEmailDoesNotExist_ReturnsGenericInvalidTokenError()
        {
            var result = await Sut.SetNewPasswordAsync(
                new SetNewAdminPasswordCommand
                {
                    Email = "missing@example.pl",
                    Token = "invalid-token",
                    NewPassword = "InneHaslo123!"
                });

            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
            await Assert.That(result.ErrorCode)
                .IsEqualTo(ErrorCodes.PasswordResetTokenInvalid);
            await Assert.That(result.Message)
                .IsEqualTo("The password reset token is invalid, expired or already used.");
        }

        [Test]
        public async Task PasswordResetAsync_WhenEmailBelongsToNonAdmin_ReturnsGenericInvalidTokenError()
        {
            var user = await CreateUserAsync("user@example.pl", RolesConst.User);

            var result = await Sut.SetNewPasswordAsync(
                new SetNewAdminPasswordCommand
                {
                    Email = user.Email!,
                    Token = "invalid-token",
                    NewPassword = "InneHaslo123!"
                });

            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
            await Assert.That(result.ErrorCode)
                .IsEqualTo(ErrorCodes.PasswordResetTokenInvalid);
            await Assert.That(result.Message)
                .IsEqualTo("The password reset token is invalid, expired or already used.");
        }

        private async Task<User> CreateUserAsync(string email, string role)
        {
            var user = new User
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FirstName = "Test",
                LastName = "Admin",
                IsPublic = false
            };

            var createResult = await UserManager.CreateAsync(user, Password);

            if (!createResult.Succeeded)
            {
                throw new InvalidOperationException(
                    string.Join(", ", createResult.Errors.Select(error => error.Description)));
            }

            var roleResult = await UserManager.AddToRoleAsync(user, role);

            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException(
                    string.Join(", ", roleResult.Errors.Select(error => error.Description)));
            }

            return user;
        }

        private static string ExtractToken(string resetLink)
        {
            var tokenStart = resetLink.IndexOf("token=", StringComparison.Ordinal);

            if (tokenStart < 0)
            {
                throw new InvalidOperationException("The reset token is missing from the link.");
            }

            return Uri.UnescapeDataString(resetLink[(tokenStart + "token=".Length)..]);
        }
    }
}