namespace CafeHub.Application.PushNotifications
{
    public sealed class InvalidWebPushConfigurationException : Exception
    {
        public InvalidWebPushConfigurationException(IReadOnlyList<string> problems)
            : base($"The {WebPushConfigurationKeys.SectionName} options configuration is invalid: {string.Join(" ", problems)}")
        {
            Problems = problems ?? [];
        }

        public IReadOnlyList<string> Problems { get; }
    }
}
