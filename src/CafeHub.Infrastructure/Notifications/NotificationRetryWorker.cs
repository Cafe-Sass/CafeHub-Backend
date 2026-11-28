using CafeHub.Application.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CafeHub.Infrastructure.Notifications
{
    internal sealed class NotificationRetryWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly NotificationRetryWorkerOptions _options;
        private readonly ILogger<NotificationRetryWorker> _logger;
        private readonly string _workerId;

        public NotificationRetryWorker(
            IServiceScopeFactory scopeFactory,
            NotificationRetryWorkerOptions options,
            ILogger<NotificationRetryWorker> logger)
        {
            _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _workerId = string.IsNullOrWhiteSpace(options.WorkerId)
                ? $"{Environment.MachineName}-{Guid.CreateVersion7():N}"
                : options.WorkerId;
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
                    "Notification retry worker is disabled by {ConfigurationPath}.",
                    NotificationRetryWorkerConfigurationKeys.SectionName);
                return;
            }

            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.PollIntervalSeconds));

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
                var runner = scope.ServiceProvider.GetRequiredService<NotificationRetryRunner>();
                await runner.RunOnceAsync(
                    _workerId,
                    TimeSpan.FromSeconds(_options.LeaseSeconds),
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Notification retry worker iteration failed.");
            }
        }
    }
}
