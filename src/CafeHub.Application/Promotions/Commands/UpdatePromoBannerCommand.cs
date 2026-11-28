using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Promotions.DTOs;

namespace CafeHub.Application.Promotions.Commands
{
    public sealed record UpdatePromoBannerCommand(
        Guid Id,
        string Title,
        string Text,
        DateTimeOffset? StartsAt,
        DateTimeOffset? EndsAt,
        string ConcurrencyToken) : ICommand<PromoBannerResponse>, ITenantTransactionalCommand;
}
