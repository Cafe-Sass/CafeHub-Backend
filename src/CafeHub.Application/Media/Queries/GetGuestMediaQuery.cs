using CafeHub.Application.Abstractions.Messaging;

namespace CafeHub.Application.Media.Queries
{
    public sealed record GetGuestMediaQuery(string? Key) : IQuery<GuestMediaFile>;
}
