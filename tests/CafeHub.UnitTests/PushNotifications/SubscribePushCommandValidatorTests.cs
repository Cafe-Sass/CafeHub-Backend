using CafeHub.Application.PushNotifications.Commands;

namespace CafeHub.UnitTests.PushNotifications
{
    public sealed class SubscribePushCommandValidatorTests
    {
        private static readonly string P256dh = Base64Url([0x04, .. Enumerable.Repeat((byte)0x33, 64)]);
        private static readonly string Auth = Base64Url(Enumerable.Repeat((byte)0x44, 16).ToArray());

        [Fact]
        public void AValidSubscriptionPasses()
        {
            var result = new SubscribePushCommandValidator().Validate(Valid());

            Assert.True(result.IsValid);
        }

        [Fact]
        public void AnEndpointOutsideTheAllowlistFails()
        {
            var result = new SubscribePushCommandValidator().Validate(Valid() with
            {
                Endpoint = "https://evil.example/push",
            });

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, error => error.PropertyName == nameof(SubscribePushCommand.Endpoint));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("not base64url")]
        public void AnInvalidP256dhKeyFails(string? value)
        {
            var result = new SubscribePushCommandValidator().Validate(Valid() with { P256dh = value });

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, error => error.PropertyName == nameof(SubscribePushCommand.P256dh));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("not base64url")]
        public void AnInvalidAuthKeyFails(string? value)
        {
            var result = new SubscribePushCommandValidator().Validate(Valid() with { Auth = value });

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, error => error.PropertyName == nameof(SubscribePushCommand.Auth));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(253402300800000)]
        public void AnOutOfRangeExpirationTimeFails(long value)
        {
            var result = new SubscribePushCommandValidator().Validate(Valid() with { ExpirationTime = value });

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, error => error.PropertyName == nameof(SubscribePushCommand.ExpirationTime));
        }

        [Fact]
        public void ANullExpirationTimeIsAccepted()
        {
            var result = new SubscribePushCommandValidator().Validate(Valid() with { ExpirationTime = null });

            Assert.True(result.IsValid);
        }

        private static SubscribePushCommand Valid() => new()
        {
            Endpoint = "https://fcm.googleapis.com/fcm/send/abc",
            ExpirationTime = DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeMilliseconds(),
            P256dh = P256dh,
            Auth = Auth,
        };

        private static string Base64Url(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
