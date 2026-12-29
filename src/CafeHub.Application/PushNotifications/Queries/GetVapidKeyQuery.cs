using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.PushNotifications.DTOs;

namespace CafeHub.Application.PushNotifications.Queries
{
    public sealed record GetVapidKeyQuery : IQuery<VapidKeyResponse>;

    public sealed class GetVapidKeyQueryHandler(WebPushOptions options)
        : IQueryHandler<GetVapidKeyQuery, VapidKeyResponse>
    {
        public Task<Result<VapidKeyResponse>> Handle(
            GetVapidKeyQuery query,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(query);

            return Task.FromResult(options.IsEnabled && options.PublicKey is not null
                ? Result.Success(new VapidKeyResponse(options.PublicKey))
                : Result.Failure<VapidKeyResponse>(PushNotificationsErrors.Disabled()));
        }
    }
}
