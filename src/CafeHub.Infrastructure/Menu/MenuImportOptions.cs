namespace CafeHub.Infrastructure.Menu
{
    public sealed class MenuImportOptions
    {
        public const int DefaultTimeoutSeconds = 60;
        public const int MinTimeoutSeconds = 1;
        public const int MaxTimeoutSeconds = 300;

        public string Provider { get; set; } = MenuImportProviders.None;

        public string BaseUrl { get; set; } = string.Empty;

        public int TimeoutSeconds { get; set; } = DefaultTimeoutSeconds;
    }
}
