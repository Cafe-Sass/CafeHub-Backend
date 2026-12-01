using CafeHub.Application.Database;
using CafeHub.Infrastructure.Persistence.Master;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CafeHub.WebApi.Database
{
    internal sealed class MasterMigrationStartupHostedService(
        IServiceScopeFactory scopeFactory,
        MasterMigrationOptions options,
        ILogger<MasterMigrationStartupHostedService> logger) : IHostedService
    {
        public async Task StartAsync(CancellationToken cancellationToken)
        {
            if (!options.ApplyOnStartup)
            {
                return;
            }

            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var applier = scope.ServiceProvider.GetRequiredService<IMasterMigrationApplier>();
                await applier.ApplyAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (MasterMigrationHistoryException exception)
            {
                logger.LogError(
                    "Master migration startup failed with code {ErrorCode}; review the recorded Master migration history.",
                    exception.ErrorCode);
                throw new InvalidOperationException(
                    $"Master migration startup failed with code {exception.ErrorCode}; review the recorded Master migration history.");
            }
            catch (MasterMigrationApplyException exception)
            {
                logger.LogError(
                    "Master migration startup failed with code {ErrorCode} for migration {MigrationId}; verify Master migration permissions and SQL.",
                    exception.ErrorCode,
                    exception.MigrationId);
                throw new InvalidOperationException(
                    $"Master migration startup failed with code {exception.ErrorCode} for migration {exception.MigrationId}; verify Master migration permissions and SQL.");
            }
            catch (MasterDatabaseNotConfiguredException)
            {
                logger.LogError(
                    "Master migration startup failed with code {ErrorCode}; configure ConnectionStrings:Master.",
                    MasterMigrationErrorCodes.ConnectionMissing);
                throw new InvalidOperationException(
                    $"Master migration startup failed with code {MasterMigrationErrorCodes.ConnectionMissing}; configure ConnectionStrings:Master.");
            }
            catch (Exception)
            {
                logger.LogError(
                    "Master migration startup failed with code {ErrorCode}; check Master connectivity and migration permissions.",
                    MasterMigrationErrorCodes.ApplyFailed);
                throw new InvalidOperationException(
                    $"Master migration startup failed with code {MasterMigrationErrorCodes.ApplyFailed}; check Master connectivity and migration permissions.");
            }
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
