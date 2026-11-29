namespace CafeHub.Application.Seeding
{
    public sealed record SeedSummary(
        DateTimeOffset StartedAt,
        DateTimeOffset CompletedAt,
        IReadOnlyList<SeedStepReport> Steps);

    public sealed record SeedStepReport(string Name, SeedStepStatus Status, string? Reason);
}
