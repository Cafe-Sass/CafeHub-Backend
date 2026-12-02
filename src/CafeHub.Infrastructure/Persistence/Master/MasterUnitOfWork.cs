using CafeHub.Application.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CafeHub.Infrastructure.Persistence.Master
{
    internal sealed class MasterUnitOfWork(MasterDbContext context) : IMasterUnitOfWork
    {
        private IDbContextTransaction? transaction;

        public async Task BeginTransactionAsync(CancellationToken cancellationToken)
        {
            if (transaction is not null)
            {
                throw new InvalidOperationException("A master transaction is already in progress.");
            }

            transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        }

        public async Task CommitTransactionAsync(CancellationToken cancellationToken)
        {
            var current = transaction ?? throw new InvalidOperationException("A transaction must be started before it is committed.");
            await context.SaveChangesAsync(cancellationToken);
            await current.CommitAsync(cancellationToken);
            transaction = null;
            await current.DisposeAsync();
        }

        public async Task RollbackTransactionAsync(CancellationToken cancellationToken)
        {
            var current = transaction ?? throw new InvalidOperationException("A transaction must be started before it is rolled back.");
            try
            {
                await current.RollbackAsync(cancellationToken);
            }
            finally
            {
                transaction = null;
                await current.DisposeAsync();
            }
        }
    }
}
