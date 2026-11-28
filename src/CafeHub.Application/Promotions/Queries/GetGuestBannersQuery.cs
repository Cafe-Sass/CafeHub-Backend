using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Promotions.DTOs;

namespace CafeHub.Application.Promotions.Queries
{
    public sealed record GetGuestBannersQuery(string? Code) : IQuery<IReadOnlyList<GuestBannerItem>>;
}
