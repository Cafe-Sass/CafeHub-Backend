namespace CafeHub.Application.PushNotifications
{
    public sealed class WebPushOptions
    {
        public WebPushOptions(bool isEnabled, string? subject, string? publicKey, string? privateKey)
        {
            IsEnabled = isEnabled;
            Subject = subject;
            PublicKey = publicKey;
            PrivateKey = privateKey;
        }

        public bool IsEnabled { get; }

        public string? Subject { get; }

        public string? PublicKey { get; }

        public string? PrivateKey { get; }
    }
}
