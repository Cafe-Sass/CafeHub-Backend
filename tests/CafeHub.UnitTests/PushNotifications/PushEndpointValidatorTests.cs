using CafeHub.Application.PushNotifications;

namespace CafeHub.UnitTests.PushNotifications
{
    public sealed class PushEndpointValidatorTests
    {
        [Theory]
        [InlineData("https://fcm.googleapis.com/fcm/send/abc")]
        [InlineData("https://updates.push.services.mozilla.com/wpush/v2/abc")]
        [InlineData("https://web.push.apple.com/abc")]
        [InlineData("https://wns2-by3p.notify.windows.com/w/?token=abc")]
        public void AllowlistedHttpsOriginsAreAccepted(string endpoint)
        {
            Assert.True(PushEndpointValidator.IsAllowed(endpoint));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("http://fcm.googleapis.com/fcm/send/abc")]
        [InlineData("https://user:pass@fcm.googleapis.com/fcm/send/abc")]
        [InlineData("https://fcm.googleapis.com/fcm/send/abc#fragment")]
        [InlineData("https://evil.example/fcm/send/abc")]
        [InlineData("https://fcm.googleapis.com.evil.example/fcm/send/abc")]
        [InlineData("https://notify.windows.com/w/?token=abc")]
        [InlineData("https://wns2-.notify.windows.com/w/?token=abc")]
        [InlineData("https://fcm.googleapis.com:8443/fcm/send/abc")]
        [InlineData("http://127.0.0.1/fcm/send/abc")]
        public void InvalidOrDisallowedEndpointsAreRejected(string? endpoint)
        {
            Assert.False(PushEndpointValidator.IsAllowed(endpoint));
        }

        [Fact]
        public void AnEndpointLongerThanTheBoundIsRejected()
        {
            var endpoint = "https://fcm.googleapis.com/fcm/send/" + new string('a', 2048);

            Assert.False(PushEndpointValidator.IsAllowed(endpoint));
        }
    }
}
