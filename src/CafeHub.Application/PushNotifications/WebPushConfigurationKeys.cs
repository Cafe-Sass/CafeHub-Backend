namespace CafeHub.Application.PushNotifications
{
    public static class WebPushConfigurationKeys
    {
        public const string SectionName = "WebPush";
        public const string VapidSectionName = "Vapid";
        public const string SubjectKey = "Subject";
        public const string PublicKeyKey = "PublicKey";
        public const string PrivateKeyKey = "PrivateKey";

        public const string SubjectPath = SectionName + ":" + VapidSectionName + ":" + SubjectKey;
        public const string PublicKeyPath = SectionName + ":" + VapidSectionName + ":" + PublicKeyKey;
        public const string PrivateKeyPath = SectionName + ":" + VapidSectionName + ":" + PrivateKeyKey;
    }
}
