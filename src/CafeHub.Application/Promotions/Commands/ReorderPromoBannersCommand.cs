using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Promotions.DTOs;

namespace CafeHub.Application.Promotions.Commands
{
    public sealed record ReorderPromoBannersCommand(IReadOnlyList<Guid> OrderedIds)
        : ICommand<IReadOnlyList<PromoBannerResponse>>, ITenantTransactionalCommand;
}
