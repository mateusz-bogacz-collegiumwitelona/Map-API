using Domain.Common;
using Domain.Const;
using Domain.Models;
using Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Services.Accessors.Interfaces;
using Services.Helpers;
using Services.Interfaces;
using Services.Interfaces.Auth;
using Services.Response.Health;
using System;
using System.Collections.Generic;
using System.Text;

namespace Services.Services
{
    public class HealthService : IHealthService
    {
        private readonly AppDbContext _context;
        private readonly ILogger<HealthService> _logger;
        private readonly ICancellationTokenAccessor _ctAccessor;
        private CancellationToken _ct => _ctAccessor.Token;

        public HealthService(
            AppDbContext context,
            ILogger<HealthService> logger,
            ICancellationTokenAccessor ctAccessor
            )
        {
            _context = context;
            _logger = logger;
            _ctAccessor = ctAccessor;
        }

        public async Task<Result<HealthResponse>> GetHealthStatusAsync()
        {
            var canConnect = await _context.Database.CanConnectAsync(_ct);

            if (!canConnect)
            {
                _logger.LogInformation("Database is down");
                return Result<HealthResponse>.Failure(
                    message: "Database is down",
                    statusCode: StatusCodes.Status503ServiceUnavailable,
                    errorCode: ErrorCodes.DatabaseIsDown
                    );
            }

            return Result<HealthResponse>.Success(
                message: "Ok",
                statusCode: StatusCodes.Status200OK,
                data: new HealthResponse
                {
                    Service = "Database",
                    Status = "Healthy"
                });
        }

    }
}
