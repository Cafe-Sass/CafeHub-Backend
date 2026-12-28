namespace CafeHub.IntegrationTests
{
    [CollectionDefinition(Name)]
    public sealed class IntegrationTestCollection : ICollectionFixture<CafeHubAppFixture>
    {
        public const string Name = "Integration";
    }
}
