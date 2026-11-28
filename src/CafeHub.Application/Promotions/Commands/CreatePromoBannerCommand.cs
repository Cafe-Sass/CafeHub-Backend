using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Promotions.DTOs;

namespace CafeHub.Application.Promotions.Commands
{
    public sealed record CreatePromoBannerCommand(
        string Title,
        string Text,
        DateTimeOffset? StartsAt,
        DateTimeOffset? EndsAt,
        int SortOrder,
        Stream? Image) : ICommand<PromoBannerResponse>, ITenantTransactionalCommand;
}
