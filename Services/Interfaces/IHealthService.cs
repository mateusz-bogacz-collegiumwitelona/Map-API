using Domain.Common;
using Services.Response.Health;
using System;
using System.Collections.Generic;
using System.Text;

namespace Services.Interfaces
{
    public interface IHealthService
    {
        Task<Result<HealthResponse>> GetHealthStatusAsync();
    }
}
