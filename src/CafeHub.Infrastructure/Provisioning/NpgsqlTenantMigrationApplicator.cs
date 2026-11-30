using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Provisioning;
using CafeHub.Application.Provisioning.Contracts;
using CafeHub.Application.Upgrades;
using CafeHub.Infrastructure.Persistence.Tenant;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace CafeHub.Infrastructure.Provisioning
{
    /// <summary>
    /// Applies and reads the Tenant migration state of a named tenant database using the administrative
    /// connection. Only the database name is swapped into the admin connection string; nothing is logged.
    /// </summary>
    internal sealed class NpgsqlTenantMigrationApplicator : ITenantMigrationApplicator
    {
        private readonly TenantSchemaInitializerOptions _options;

        public NpgsqlTenantMigrationApplicator(TenantSchemaInitializerOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
        }

        public Task<Result> ApplyAsync(
            string databaseName,
            TenantMigrationStage stage,
            CancellationToken cancellationToken)
        {
            return ApplyCoreAsync(databaseName, stage, null, cancellationToken);
        }

        public Task<Result> ApplyTargetAsync(
            string databaseName,
            string targetMigrationId,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(targetMigrationId))
            {
                return Task.FromResult(Result.Failure(TenantSchemaUpgradeErrors.TargetNotApproved()));
            }

            return ApplyCoreAsync(databaseName, null, targetMigrationId, cancellationToken);
        }

        public async Task<Result<TenantMigrationPlan>> PlanAsync(
            string databaseName,
            TenantMigrationStage stage,
            CancellationToken cancellationToken)
        {
            if (!Enum.IsDefined(stage))
            {
                return Result.Failure<TenantMigrationPlan>(TenantSchemaUpgradeErrors.InvalidMigrationStage());
            }

            if (string.IsNullOrWhiteSpace(databaseName))
            {
                throw new ArgumentException("The database name is required.", nameof(databaseName));
            }

            try
            {
                using var context = CreateContext(databaseName);
                var known = context.Database.GetMigrations().ToArray();
                var targetMigrationId = TenantMigrationTargets.ResolveTarget(stage, known);
                var applied = await context.Database.GetAppliedMigrationsAsync(cancellationToken);

                return TenantMigrationPlanner.Plan(stage, targetMigrationId, known, applied.ToArray());
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (NpgsqlException)
            {
                return Result.Failure<TenantMigrationPlan>(TenantSchemaUpgradeErrors.ConnectionFailed());
            }
            catch (TimeoutException)
            {
                return Result.Failure<TenantMigrationPlan>(TenantSchemaUpgradeErrors.ConnectionFailed());
            }
            catch (Exception)
            {
                return Result.Failure<TenantMigrationPlan>(TenantSchemaUpgradeErrors.Unexpected());
            }
        }

        public async Task<string?> GetLatestAppliedMigrationIdAsync(
            string databaseName,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(databaseName))
            {
                throw new ArgumentException("The database name is required.", nameof(databaseName));
            }

            using var context = CreateContext(databaseName);
            var knownMigrations = context.Database.GetMigrations().ToList();
            var appliedMigrations = (await context.Database.GetAppliedMigrationsAsync(cancellationToken))
                .ToHashSet(StringComparer.Ordinal);

            return knownMigrations.LastOrDefault(appliedMigrations.Contains);
        }

        private async Task<Result> ApplyCoreAsync(
            string databaseName,
            TenantMigrationStage? requestedStage,
            string? explicitTargetMigrationId,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(databaseName))
            {
                throw new ArgumentException("The database name is required.", nameof(databaseName));
            }

            using var context = CreateContext(databaseName);
            await context.Database.OpenConnectionAsync(cancellationToken);
            var connection = (NpgsqlConnection)context.Database.GetDbConnection();
            var history = context.GetService<IHistoryRepository>();
            await history.CreateIfNotExistsAsync(cancellationToken);
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            await using var migrationLock = await history.AcquireDatabaseLockAsync(cancellationToken);
            var applied = (await context.Database.GetAppliedMigrationsAsync(cancellationToken))
                .ToHashSet(StringComparer.Ordinal);
            if (applied.Contains(TenantEmailBackfill.InitialTenantMigrationId) &&
                !applied.Contains(TenantEmailBackfill.MigrationId))
            {
                await TenantEmailBackfill.PrepareAsync(connection, cancellationToken);
            }

            var known = context.Database.GetMigrations().ToArray();
            var stage = requestedStage ??
                TenantMigrationTargets.ResolveStage(explicitTargetMigrationId!, known);
            if (stage is null)
            {
                return Result.Failure(TenantSchemaUpgradeErrors.TargetNotApproved());
            }

            var targetMigrationId = explicitTargetMigrationId ??
                TenantMigrationTargets.ResolveTarget(stage.Value, known);
            var planResult = TenantMigrationPlanner.Plan(stage.Value, targetMigrationId, known, applied.ToArray());
            if (planResult.IsFailure)
            {
                return Result.Failure(planResult.Error!);
            }

            if (planResult.Value!.PendingMigrationIds.Count > 0)
            {
                await context.GetService<IMigrator>().MigrateAsync(targetMigrationId, cancellationToken);
            }

            var applicationRoleName = TenantDatabaseNaming.ApplicationRoleName(databaseName);
            var quotedRoleName = new NpgsqlCommandBuilder().QuoteIdentifier(applicationRoleName);
            await using var command = connection.CreateCommand();
            command.CommandText =
                $"GRANT USAGE ON SCHEMA public TO {quotedRoleName}; " +
                $"GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {quotedRoleName}; " +
                $"GRANT USAGE ON ALL SEQUENCES IN SCHEMA public TO {quotedRoleName}; " +
                $"ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO {quotedRoleName}; " +
                $"ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE ON SEQUENCES TO {quotedRoleName}; " +
                TenantReadinessPrivileges.ReadOnlySql;
            await command.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Result.Success();
        }

        private TenantDbContext CreateContext(string databaseName)
        {
            var connectionString = new NpgsqlConnectionStringBuilder(_options.AdminConnectionString)
            {
                Database = databaseName,
            }.ConnectionString;

            var options = new DbContextOptionsBuilder<TenantDbContext>()
                .UseNpgsql(connectionString)
                .Options;

            return new TenantDbContext(options);
        }
    }
}
