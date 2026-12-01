using CafeHub.Application.Upgrades;
using CafeHub.Application.Upgrades.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CafeHub.Infrastructure.Upgrades
{
    internal sealed class TenantSchemaReconciliationWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly TenantSchemaReconciliationOptions _options;
        private readonly ILogger<TenantSchemaReconciliationWorker> _logger;

        public TenantSchemaReconciliationWorker(
            IServiceScopeFactory scopeFactory,
            TenantSchemaReconciliationOptions options,
            ILogger<TenantSchemaReconciliationWorker> logger)
        {
            _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task ExecuteOnceAsync(CancellationToken cancellationToken)
        {
            if (!_options.Enabled || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            await RunIterationAsync(cancellationToken);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_options.Enabled)
            {
                _logger.LogInformation(
                    "Tenant schema reconciliation is disabled by {ConfigurationPath}.",
                    TenantSchemaReconciliationConfigurationKeys.SectionName);
                return;
            }

            using var timer = new PeriodicTimer(_options.Interval);

            try
            {
                while (await timer.WaitForNextTickAsync(stoppingToken))
                {
                    await RunIterationAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        private async Task RunIterationAsync(CancellationToken cancellationToken)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var runner = scope.ServiceProvider.GetRequiredService<ITenantSchemaReconciliationRunner>();
                await runner.RunOnceAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    "Tenant schema reconciliation pass failed ({ExceptionType}).",
                    exception.GetType().Name);
            }
        }
    }
}
