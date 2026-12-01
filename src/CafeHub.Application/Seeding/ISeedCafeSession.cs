using CafeHub.Application.Abstractions.Results;
using MediatR;

namespace CafeHub.Application.Seeding
{
    public interface ISeedCafeSession : IAsyncDisposable
    {
        Guid TenantId { get; }

        string Slug { get; }

        Guid OwnerUserId { get; }

        ISender Sender { get; }

        Task BeginTransactionAsync(CancellationToken cancellationToken);

        Task CommitAsync(CancellationToken cancellationToken);

        Task RollbackAsync(CancellationToken cancellationToken);

        Task<Result<ISeedActingSession>> ActAsAsync(string email, CancellationToken cancellationToken);
    }

    public interface ISeedActingSession : IDisposable
    {
        ISender Sender { get; }
    }

    public interface ISeedCafeSessionFactory
    {
        Task<Result<ISeedCafeSession>> OpenAsync(
            string slug,
            string ownerEmail,
            CancellationToken cancellationToken);
    }
}
