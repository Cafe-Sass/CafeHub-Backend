namespace CafeHub.Application.Seeding
{
    public sealed record SeedRunResponse(
        SeedSummary Summary,
        string DemoPassword,
        IReadOnlyList<SeedSecret> Secrets);

    public sealed record SeedSecret(string Kind, string CafeSlug, string Name, string Value);
}
