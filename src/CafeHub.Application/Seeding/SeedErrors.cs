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
        public const string TenantNotReadyCode = "Seed.TenantNotReady";
        public const string OwnerSignInFailedCode = "Seed.OwnerSignInFailed";
        public const string ProvisioningTimedOutCode = "Seed.ProvisioningTimedOut";
        public const string TenantSchemaBehindCode = "Seed.TenantSchemaBehind";

        public static Error Disabled()
        {
            return Error.NotFound(DisabledCode, "Development seeding is disabled.");
        }

        public static Error ProductionNotAllowed()
        {
            return Error.Conflict(
                ProductionNotAllowedCode,
                $"The development seed is refused in the Production environment unless {SeedConfigurationKeys.AllowInProductionPath} is true.");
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

        public static Error TenantNotReady(string slug)
        {
            return Error.Failure(
                TenantNotReadyCode,
                $"The demo cafe '{slug}' is not provisioned and active, so its tenant data cannot be seeded.");
        }

        public static Error OwnerSignInFailed(string email)
        {
            return Error.Failure(
                OwnerSignInFailedCode,
                $"The demo owner '{email}' could not sign in with Seed:DemoPassword, so the tenant session was not opened.");
        }

        public static Error TenantSchemaBehind(string slug)
        {
            return Error.Conflict(
                TenantSchemaBehindCode,
                $"The demo cafe '{slug}' tenant schema is behind the latest migration, so none of its tenant data was seeded. Upgrade the tenant schema and run the seed again.");
        }

        public static Error ProvisioningTimedOut(string slug, TimeSpan timeout)
        {
            return Error.Failure(
                ProvisioningTimedOutCode,
                $"Provisioning for the demo cafe '{slug}' did not finish within {timeout.TotalSeconds:0} seconds. Ensure {SeedConfigurationKeys.ProvisioningWorkerEnabledPath} is true and the provisioning worker is running, then run the seed again.");
        }
    }
}
