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

        /// <summary>
        /// Activates the owner identity for this async flow. Call it in the method that awaits the seed
        /// steps: an identity activated inside an awaited async method does not flow back to the caller.
        /// </summary>
        IDisposable BeginOwnerScope();

        Task BeginTransactionAsync(CancellationToken cancellationToken);

        Task CommitAsync(CancellationToken cancellationToken);

        Task RollbackAsync(CancellationToken cancellationToken);

        Task<Result<ISeedActingSession>> ActAsAsync(string email, CancellationToken cancellationToken);
    }

    public interface ISeedActingSession
    {
        ISender Sender { get; }

        /// <summary>
        /// Activates the acting identity for this async flow. Call it in the method that awaits the
        /// requests, not inside <see cref="ISeedCafeSession.ActAsAsync"/>.
        /// </summary>
        IDisposable BeginActingScope();
    }

    public interface ISeedCafeSessionFactory
    {
        Task<Result<ISeedCafeSession>> OpenAsync(
            string slug,
            string ownerEmail,
            CancellationToken cancellationToken);
    }
}
