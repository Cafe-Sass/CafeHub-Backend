using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Pagination;
using CafeHub.Application.Promotions.Commands;
using CafeHub.Application.Promotions.DTOs;
using CafeHub.Application.Promotions.Queries;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedBannersStep(
        ISeedCafeSessionFactory sessions,
        SeedClock clock) : ISeedStep
    {
        public string Name => "cafe-banners";

        public async Task<Result<SeedStepOutcome>> ExecuteAsync(CancellationToken cancellationToken)
        {
            var changed = false;
            var now = clock.GetUtcNow();

            foreach (var cafe in SeedDemoData.Cafes)
            {
                var opened = await sessions.OpenAsync(cafe.Slug, cafe.OwnerEmail, cancellationToken);
                if (opened.IsFailure)
                {
                    return Result.Failure<SeedStepOutcome>(opened.Error!);
                }

                await using var session = opened.Value;
                var ensured = await EnsureCafeAsync(session, now, cancellationToken);
                if (ensured.IsFailure)
                {
                    return Result.Failure<SeedStepOutcome>(ensured.Error!);
                }

                changed |= ensured.Value;
            }

            return Result.Success(changed ? SeedStepOutcome.Created() : SeedStepOutcome.Exists());
        }

        private static async Task<Result<bool>> EnsureCafeAsync(
            ISeedCafeSession session,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var banners = await session.Sender.Send(
                new ListPromoBannersQuery(new OffsetPageRequest { Page = 1, PageSize = 100 }),
                cancellationToken);
            if (banners.IsFailure)
            {
                return Result.Failure<bool>(banners.Error!);
            }

            var titles = banners.Value.Items
                .Select(item => item.Title)
                .ToHashSet(StringComparer.Ordinal);
            var changed = false;

            foreach (var definition in Definitions(now))
            {
                if (titles.Contains(definition.Title))
                {
                    continue;
                }

                var created = await session.Sender.Send(
                    new CreatePromoBannerCommand(
                        definition.Title,
                        definition.Text,
                        definition.StartsAt,
                        definition.EndsAt,
                        definition.SortOrder,
                        SeedMedia.CreatePngStream()),
                    cancellationToken);
                if (created.IsFailure)
                {
                    return Result.Failure<bool>(created.Error!);
                }

                changed = true;
            }

            return Result.Success(changed);
        }

        private static IReadOnlyList<BannerDefinition> Definitions(DateTimeOffset now) =>
        [
            new BannerDefinition(
                "Demo active banner",
                "Try the new seasonal drinks today.",
                now.AddDays(-1),
                now.AddDays(7),
                1),
            new BannerDefinition(
                "Demo scheduled banner",
                "Weekend brunch starts next week.",
                now.AddDays(2),
                now.AddDays(9),
                2),
            new BannerDefinition(
                "Demo expired banner",
                "The summer offer has ended.",
                now.AddDays(-10),
                now.AddDays(-3),
                3),
        ];

        private sealed record BannerDefinition(
            string Title,
            string Text,
            DateTimeOffset StartsAt,
            DateTimeOffset EndsAt,
            int SortOrder);
    }
}
