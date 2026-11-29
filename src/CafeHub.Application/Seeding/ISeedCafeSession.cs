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
    }

    public interface ISeedCafeSessionFactory
    {
        Task<Result<ISeedCafeSession>> OpenAsync(
            string slug,
            string ownerEmail,
            CancellationToken cancellationToken);
    }
}
