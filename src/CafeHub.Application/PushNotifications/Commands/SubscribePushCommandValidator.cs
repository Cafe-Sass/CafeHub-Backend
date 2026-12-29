using FluentValidation;

namespace CafeHub.Application.PushNotifications.Commands
{
    public sealed class SubscribePushCommandValidator : AbstractValidator<SubscribePushCommand>
    {
        private const long MaximumExpirationMilliseconds = 253402300799999;

        public SubscribePushCommandValidator()
        {
            RuleFor(command => command.Endpoint)
                .Must(PushEndpointValidator.IsAllowed)
                .WithMessage("The push endpoint must be an allowed HTTPS push service origin without credentials or fragment.");
            RuleFor(command => command.P256dh)
                .Must(BeValidKey)
                .WithMessage("The p256dh key must be a bounded base64url value.");
            RuleFor(command => command.Auth)
                .Must(BeValidKey)
                .WithMessage("The auth key must be a bounded base64url value.");
            RuleFor(command => command.ExpirationTime)
                .InclusiveBetween(0, MaximumExpirationMilliseconds)
                .When(command => command.ExpirationTime is not null)
                .WithMessage("The expiration time must be a valid Unix epoch millisecond value.");
        }

        private static bool BeValidKey(string? key) =>
            key is not null
            && key.Length <= 512
            && WebPushBase64Url.TryDecode(key, out var bytes)
            && bytes.Length > 0;
    }
}
