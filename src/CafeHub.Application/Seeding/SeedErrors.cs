using CafeHub.Application.Abstractions.Results;

namespace CafeHub.Application.Seeding
{
    public static class SeedErrors
    {
        public const string DisabledCode = "Seed.Disabled";
        public const string ProductionNotAllowedCode = "Seed.ProductionNotAllowed";
        public const string DatabaseHostNotAllowedCode = "Seed.DatabaseHostNotAllowed";
        public const string StepFailedCode = "Seed.StepFailed";
        public const string SummaryNotAvailableCode = "Seed.SummaryNotAvailable";
        public const string RequestStateConflictCode = "Seed.RequestStateConflict";
        public const string InvalidStateCode = "Seed.InvalidState";

        public static Error Disabled()
        {
            return Error.NotFound(DisabledCode, "Development seeding is disabled.");
        }

        public static Error ProductionNotAllowed()
        {
            return Error.Conflict(
                ProductionNotAllowedCode,
                "The development seed is refused in the Production environment.");
        }

        public static Error DatabaseHostNotAllowed()
        {
            return Error.Conflict(
                DatabaseHostNotAllowedCode,
                $"The development seed is refused because the master database host is not in {SeedConfigurationKeys.AllowedDatabaseHostsPath}.");
        }

        public static Error StepFailed(string stepName, string reason)
        {
            return Error.Failure(StepFailedCode, $"The seed step '{stepName}' failed: {reason}");
        }

        public static Error SummaryNotAvailable()
        {
            return Error.NotFound(SummaryNotAvailableCode, "No development seed run has completed yet.");
        }

        public static Error RequestStateConflict(string email, object state)
        {
            return Error.Conflict(
                RequestStateConflictCode,
                $"The demo onboarding request for '{email}' is in state {state} and cannot reach the demo target state without deleting data.");
        }

        public static Error InvalidState(string message)
        {
            return Error.Failure(InvalidStateCode, message);
        }
    }
}
