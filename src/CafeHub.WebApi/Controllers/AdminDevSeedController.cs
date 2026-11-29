using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Seeding;
using CafeHub.Infrastructure;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace CafeHub.WebApi.Controllers
{
    [ApiController]
    [Route("api/v1/admin/dev/seed")]
    public sealed class AdminDevSeedController : ControllerBase
    {
        private readonly SeedRunner runner;
        private readonly SeedSummaryStore summaries;
        private readonly SeedOptions options;
        private readonly IHostEnvironment environment;
        private readonly IConfiguration configuration;
        private readonly ICorrelationIdAccessor? correlationIdAccessor;

        public AdminDevSeedController(
            SeedRunner runner,
            SeedSummaryStore summaries,
            SeedOptions options,
            IHostEnvironment environment,
            IConfiguration configuration,
            ICorrelationIdAccessor? correlationIdAccessor = null)
        {
            this.runner = runner ?? throw new ArgumentNullException(nameof(runner));
            this.summaries = summaries ?? throw new ArgumentNullException(nameof(summaries));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            this.environment = environment ?? throw new ArgumentNullException(nameof(environment));
            this.configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            this.correlationIdAccessor = correlationIdAccessor;
        }

        [HttpPost]
        [Authorize(Policy = PlatformAuthorizationPolicies.SuperAdmin)]
        public async Task<ActionResult<SeedRunResponse>> Run(CancellationToken cancellationToken)
        {
            if (!options.Enabled)
            {
                return NotFound();
            }

            var result = await runner.RunAsync(
                environment.EnvironmentName,
                configuration[ConfigurationKeys.MasterConnectionString],
                cancellationToken);

            if (result.IsSuccess)
            {
                return Ok(result.Value);
            }

            if (result.Error!.Code == SeedErrors.DisabledCode)
            {
                return NotFound();
            }

            return result.ToProblemResult(HttpContext, correlationIdAccessor);
        }

        [HttpGet("summary")]
        [Authorize(Policy = PlatformAuthorizationPolicies.SuperAdmin)]
        public ActionResult<SeedSummary> GetSummary()
        {
            if (!options.Enabled)
            {
                return NotFound();
            }

            var summary = summaries.Last;

            return summary is null ? NotFound() : Ok(summary);
        }
    }
}
