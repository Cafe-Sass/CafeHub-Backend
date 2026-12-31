using CafeHub.Application.Abstractions.Results;

namespace CafeHub.Application.Insights
{
    public static class InsightsErrors
    {
        public const string NotFoundCode = "Insights.NotFound";

        public static Error NotFound() =>
            Error.NotFound(NotFoundCode, "The insight card was not found.");
    }
}
