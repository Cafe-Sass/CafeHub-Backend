using CafeHub.Application.Media.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CafeHub.Infrastructure.Media
{
    public sealed class MediaUploadCleanupWorker : BackgroundService
    {
        private readonly IServiceScopeFactory scopeFactory;
        private readonly MediaOptions options;
        private readonly ILogger<MediaUploadCleanupWorker> logger;

        public MediaUploadCleanupWorker(
            IServiceScopeFactory scopeFactory,
            MediaOptions options,
            ILogger<MediaUploadCleanupWorker> logger)
        {
            this.scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.CleanupIntervalSeconds));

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
                using var scope = scopeFactory.CreateScope();
                var runner = scope.ServiceProvider.GetRequiredService<IMediaUploadCleanupRunner>();
                await runner.RunOnceAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    "Media upload cleanup pass failed ({ExceptionType}).",
                    exception.GetType().Name);
            }
        }
    }
}
