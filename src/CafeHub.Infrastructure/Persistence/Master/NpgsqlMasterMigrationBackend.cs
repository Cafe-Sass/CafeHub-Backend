using CafeHub.Application.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace CafeHub.Infrastructure.Persistence.Master
{
    internal sealed class NpgsqlMasterMigrationBackend(
        MasterConnectionStringResolver connectionStringResolver) : IMasterMigrationBackend
    {
        private const long MasterMigrationLockKey = 0x434146454D415354;
        private string? connectionString;

        public async Task<IAsyncDisposable> AcquireLockAsync(CancellationToken cancellationToken)
        {
            var resolvedConnectionString = connectionStringResolver.Resolve();
            var lockConnectionString = new NpgsqlConnectionStringBuilder(resolvedConnectionString)
            {
                Pooling = false,
            }.ConnectionString;
            var lockConnection = new NpgsqlConnection(lockConnectionString);
            try
            {
                await lockConnection.OpenAsync(cancellationToken);
                await using var command = lockConnection.CreateCommand();
                command.CommandText = "SELECT pg_advisory_lock(@lock_key)";
                command.Parameters.AddWithValue("lock_key", MasterMigrationLockKey);
                await command.ExecuteNonQueryAsync(cancellationToken);
                connectionString = resolvedConnectionString;

                return new MasterMigrationAdvisoryLock(lockConnection, MasterMigrationLockKey);
            }
            catch
            {
                await lockConnection.DisposeAsync();
                throw;
            }
        }

        public IReadOnlyList<string> GetKnownMigrationIds()
        {
            using var context = CreateContext();
            return context.Database.GetMigrations().ToArray();
        }

        public async Task<IReadOnlyList<string>> GetAppliedMigrationIdsAsync(CancellationToken cancellationToken)
        {
            using var context = CreateContext();
            return (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToArray();
        }

        public async Task ApplyMigrationAsync(string migrationId, CancellationToken cancellationToken)
        {
            using var context = CreateContext();
            await context.GetService<IMigrator>().MigrateAsync(migrationId, cancellationToken);
        }

        private MasterDbContext CreateContext()
        {
            var options = new DbContextOptionsBuilder<MasterDbContext>()
                .UseNpgsql(connectionString ?? connectionStringResolver.Resolve())
                .Options;

            return new MasterDbContext(options);
        }

        private sealed class MasterMigrationAdvisoryLock(NpgsqlConnection connection, long lockKey) : IAsyncDisposable
        {
            public async ValueTask DisposeAsync()
            {
                try
                {
                    await using var command = connection.CreateCommand();
                    command.CommandText = "SELECT pg_advisory_unlock(@lock_key)";
                    command.Parameters.AddWithValue("lock_key", lockKey);
                    await command.ExecuteScalarAsync(CancellationToken.None);
                }
                finally
                {
                    await connection.DisposeAsync();
                }
            }
        }
    }
}
