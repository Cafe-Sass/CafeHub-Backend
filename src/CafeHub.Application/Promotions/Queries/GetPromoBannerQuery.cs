using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Promotions.DTOs;

namespace CafeHub.Application.Promotions.Queries
{
    public sealed record GetPromoBannerQuery(Guid Id) : IQuery<PromoBannerResponse>;
}
