using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Promotions.DTOs;

namespace CafeHub.Application.Promotions.Commands
{
    public sealed record DeactivatePromoBannerCommand(Guid Id, string ConcurrencyToken)
        : ICommand<PromoBannerResponse>, ITenantTransactionalCommand;

    public sealed record ReactivatePromoBannerCommand(Guid Id, string ConcurrencyToken)
        : ICommand<PromoBannerResponse>, ITenantTransactionalCommand;
}
