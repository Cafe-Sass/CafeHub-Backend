namespace CafeHub.Application.Seeding
{
    public enum SeedStepStatus
    {
        Created = 0,
        Exists = 1,
        Skipped = 2,
    }

    public sealed record SeedStepOutcome(SeedStepStatus Status, string? Reason = null)
    {
        public static SeedStepOutcome Created()
        {
            return new SeedStepOutcome(SeedStepStatus.Created);
        }

        public static SeedStepOutcome Exists()
        {
            return new SeedStepOutcome(SeedStepStatus.Exists);
        }

        public static SeedStepOutcome Skipped(string reason)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(reason);

            return new SeedStepOutcome(SeedStepStatus.Skipped, reason);
        }
    }
}
