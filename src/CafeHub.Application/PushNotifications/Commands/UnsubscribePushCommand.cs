using CafeHub.Application.Abstractions.Messaging;

namespace CafeHub.Application.PushNotifications.Commands
{
    public sealed record UnsubscribePushCommand(Guid Id) : ICommand;
}
