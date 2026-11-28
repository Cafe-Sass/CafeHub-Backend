namespace CafeHub.Infrastructure.Menu
{
    public sealed class InvalidMenuImportConfigurationException : InvalidOperationException
    {
        public InvalidMenuImportConfigurationException(IReadOnlyList<string> problems)
            : base(BuildMessage(problems))
        {
            Problems = problems;
        }

        public IReadOnlyList<string> Problems { get; }

        private static string BuildMessage(IReadOnlyList<string> problems)
        {
            return $"The {MenuImportConfigurationKeys.SectionName} options configuration is invalid: {string.Join(" ", problems)}";
        }
    }
}
