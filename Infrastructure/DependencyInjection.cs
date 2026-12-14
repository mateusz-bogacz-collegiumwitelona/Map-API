using Domain.Models;
using Infrastructure.Interceptors;
using Infrastructure.Seeders;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using System.Reflection;

namespace Infrastructure
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddInfrastructure(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            // database config
            var connectionString = configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connectionString) && Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider")
            {
                connectionString = "Host=localhost;Database=dummy;Username=dummy;Password=dummy";
            }

            var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
            dataSourceBuilder.UseNetTopologySuite();
            var dataSource = dataSourceBuilder.Build();

            services.AddDbContext<AppDbContext>(options =>
            {
                options.UseNpgsql(dataSource, npgsqlOptions =>
                {
                    npgsqlOptions.UseNetTopologySuite();
                });
                options.AddInterceptors(new SoftDeleteInterceptor());
            });

            // identity config
            services.AddIdentity<User, IdentityRole<Guid>>(options =>
            {
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = true;
                options.Password.RequiredLength = 8;
                options.Password.RequiredUniqueChars = 1;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

            services.Configure<DataProtectionTokenProviderOptions>(options =>
            {
                options.TokenLifespan = TimeSpan.FromMinutes(
                    Domain.Const.AdminPasswordResetConst.TokenLifetimeMinutes);
            });

            // httpclient
            services.AddHttpClient<CountrySeeder>();

            // seeders
            services.AddScoped<UserSeeder>();
            services.AddScoped<PlaceSeeder>();
            services.AddScoped<TripSeeder>();
            services.AddScoped<InitialSeeder>();

            return services;
        }
    }
}
