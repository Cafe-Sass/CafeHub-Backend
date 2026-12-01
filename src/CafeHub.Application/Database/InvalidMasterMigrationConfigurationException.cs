namespace CafeHub.Application.Database
{
    public sealed class InvalidMasterMigrationConfigurationException : InvalidOperationException
    {
        public InvalidMasterMigrationConfigurationException(IReadOnlyList<string> problems)
            : base($"The Database options configuration is invalid: {string.Join(" ", problems)}")
        {
            Problems = problems;
        }

        public IReadOnlyList<string> Problems { get; }
    }
}
