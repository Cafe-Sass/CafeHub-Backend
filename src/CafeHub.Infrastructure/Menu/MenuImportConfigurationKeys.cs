namespace CafeHub.Infrastructure.Menu
{
    public static class MenuImportConfigurationKeys
    {
        public const string SectionName = "Ai";
        public const string MenuImportSectionName = "MenuImport";
        public const string ProviderKey = "Provider";
        public const string ProviderPath = "Ai:MenuImport:Provider";

        public const string ApiSectionName = "Api";
        public const string BaseUrlKey = "BaseUrl";
        public const string TimeoutSecondsKey = "TimeoutSeconds";
        public const string BaseUrlPath = "Ai:MenuImport:Api:BaseUrl";
        public const string TimeoutSecondsPath = "Ai:MenuImport:Api:TimeoutSeconds";
    }
}
