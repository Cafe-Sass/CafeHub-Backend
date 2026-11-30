namespace CafeHub.Application.Seeding
{
    public sealed record SeedSummary(
        DateTimeOffset StartedAt,
        DateTimeOffset CompletedAt,
        IReadOnlyList<SeedStepReport> Steps,
        IReadOnlyList<SeedCafeSummary> Cafes);

    public sealed record SeedStepReport(string Name, SeedStepStatus Status, string? Reason);

    public sealed record SeedCafeSummary(
        string Slug,
        string Name,
        IReadOnlyList<SeedAccountSummary> Accounts,
        IReadOnlyList<SeedBranchSummary> Branches,
        string? WifiQrPath,
        string? WifiQrUrl,
        IReadOnlyList<string> WifiVoucherExamples,
        string? GuestOrderReference,
        string? GuestBillReference);

    public sealed record SeedAccountSummary(string Email, string Role);

    public sealed record SeedBranchSummary(string Name, IReadOnlyList<SeedTableSummary> Tables);

    public sealed record SeedTableSummary(int Number, string QrPath, string QrUrl);
}
