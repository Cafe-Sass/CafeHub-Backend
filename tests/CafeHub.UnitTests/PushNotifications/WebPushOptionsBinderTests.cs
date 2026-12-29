using CafeHub.Application.PushNotifications;
using Microsoft.Extensions.Configuration;

namespace CafeHub.UnitTests.PushNotifications
{
    public sealed class WebPushOptionsBinderTests
    {
        private static readonly string PublicKey = Base64Url([0x04, .. Enumerable.Repeat((byte)0x11, 64)]);
        private static readonly string PrivateKey = Base64Url(Enumerable.Repeat((byte)0x22, 32).ToArray());

        [Fact]
        public void AllAbsentDisablesTheFeature()
        {
            var options = WebPushOptionsBinder.Bind(Configuration(null, null, null));

            Assert.False(options.IsEnabled);
            Assert.Null(options.PublicKey);
        }

        [Fact]
        public void AllBlankDisablesTheFeature()
        {
            var options = WebPushOptionsBinder.Bind(Configuration("", " ", ""));

            Assert.False(options.IsEnabled);
        }

        [Fact]
        public void ConfiguredValuesAreAccepted()
        {
            var options = WebPushOptionsBinder.Bind(Configuration(
                "mailto:alerts@cafehub.test",
                PublicKey,
                PrivateKey));

            Assert.True(options.IsEnabled);
            Assert.Equal("mailto:alerts@cafehub.test", options.Subject);
            Assert.Equal(PublicKey, options.PublicKey);
            Assert.Equal(PrivateKey, options.PrivateKey);
        }

        [Fact]
        public void AnHttpsSubjectIsAccepted()
        {
            var options = WebPushOptionsBinder.Bind(Configuration(
                "https://cafehub.example/alerts",
                PublicKey,
                PrivateKey));

            Assert.True(options.IsEnabled);
        }

        [Theory]
        [InlineData(null, "sentinel-public-123", "sentinel-private-456")]
        [InlineData("mailto:a@b.test", null, "sentinel-private-456")]
        [InlineData("mailto:a@b.test", "sentinel-public-123", null)]
        public void APartialConfigurationFailsWithoutEchoingValues(string? subject, string? publicKey, string? privateKey)
        {
            var exception = Assert.Throws<InvalidWebPushConfigurationException>(
                () => WebPushOptionsBinder.Bind(Configuration(subject, publicKey, privateKey)));

            Assert.NotEmpty(exception.Problems);
            Assert.DoesNotContain("sentinel-public-123", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("sentinel-private-456", exception.Message, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("not-a-subject", null, null)]
        [InlineData("http://cafehub.example", null, null)]
        [InlineData(null, "not-base64url", null)]
        [InlineData(null, "AAAA", null)]
        [InlineData(null, null, "not-base64url")]
        [InlineData(null, null, "AAAA")]
        public void AnInvalidValueFailsWithoutEchoingTheValue(string? subject, string? publicKey, string? privateKey)
        {
            var value = subject ?? publicKey ?? privateKey;
            var exception = Assert.Throws<InvalidWebPushConfigurationException>(
                () => WebPushOptionsBinder.Bind(Configuration(
                    subject ?? "mailto:alerts@cafehub.test",
                    publicKey ?? PublicKey,
                    privateKey ?? PrivateKey)));

            Assert.NotEmpty(exception.Problems);
            Assert.DoesNotContain(value!, exception.Message, StringComparison.Ordinal);
        }

        private static IConfiguration Configuration(string? subject, string? publicKey, string? privateKey)
        {
            var values = new Dictionary<string, string?>();
            if (subject is not null) values["WebPush:Vapid:Subject"] = subject;
            if (publicKey is not null) values["WebPush:Vapid:PublicKey"] = publicKey;
            if (privateKey is not null) values["WebPush:Vapid:PrivateKey"] = privateKey;
            return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        }

        private static string Base64Url(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
