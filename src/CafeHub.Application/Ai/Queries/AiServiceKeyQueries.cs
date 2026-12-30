using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Ai.Contracts;
using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.Onboarding.Contracts;
using FluentValidation;

namespace CafeHub.Application.Ai.Queries
{
    public sealed record ListAiServiceKeysQuery(Guid TenantKey) : IQuery<IReadOnlyList<AiServiceKeyResponse>>;

    public sealed class ListAiServiceKeysQueryValidator : AbstractValidator<ListAiServiceKeysQuery>
    {
        public ListAiServiceKeysQueryValidator()
        {
            RuleFor(query => query.TenantKey).NotEmpty()
                .WithMessage("The tenant id is required.");
        }
    }

    public sealed class ListAiServiceKeysQueryHandler(
        IAiServiceKeyStore store,
        ITenantStore tenants)
        : IQueryHandler<ListAiServiceKeysQuery, IReadOnlyList<AiServiceKeyResponse>>
    {
        public async Task<Result<IReadOnlyList<AiServiceKeyResponse>>> Handle(
            ListAiServiceKeysQuery query,
            CancellationToken cancellationToken)
        {
            var tenant = await tenants.FindByIdAsync(query.TenantKey, cancellationToken);
            if (tenant is null)
            {
                return Result.Failure<IReadOnlyList<AiServiceKeyResponse>>(AiErrors.TenantNotFound());
            }

            var keys = await store.ListByTenantAsync(query.TenantKey, cancellationToken);
            return Result.Success<IReadOnlyList<AiServiceKeyResponse>>(
                keys.Select(AiServiceKeyResponse.From).ToArray());
        }
    }
}
