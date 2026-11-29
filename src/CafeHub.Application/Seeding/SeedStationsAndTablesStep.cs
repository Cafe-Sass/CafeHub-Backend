using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Branches.Queries;
using CafeHub.Application.Stations.Commands;
using CafeHub.Application.Stations.Queries;
using CafeHub.Application.Tables.Commands;
using CafeHub.Application.Tables.Queries;
using Microsoft.Extensions.Configuration;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedStationsAndTablesStep(
        ISeedCafeSessionFactory sessions,
        SeedRunState state,
        IConfiguration configuration) : ISeedStep
    {
        private const int TablesPerBranch = 12;

        public string Name => "cafe-stations-and-tables";

        public async Task<Result<SeedStepOutcome>> ExecuteAsync(CancellationToken cancellationToken)
        {
            var changed = false;

            foreach (var cafe in SeedDemoData.Cafes)
            {
                var opened = await sessions.OpenAsync(cafe.Slug, cafe.OwnerEmail, cancellationToken);
                if (opened.IsFailure)
                {
                    return Result.Failure<SeedStepOutcome>(opened.Error!);
                }

                await using var session = opened.Value;
                var ensured = await EnsureCafeAsync(session, cafe, cancellationToken);
                if (ensured.IsFailure)
                {
                    return Result.Failure<SeedStepOutcome>(ensured.Error!);
                }

                changed |= ensured.Value;
            }

            return Result.Success(changed ? SeedStepOutcome.Created() : SeedStepOutcome.Exists());
        }

        private async Task<Result<bool>> EnsureCafeAsync(
            ISeedCafeSession session,
            SeedCafeDefinition cafe,
            CancellationToken cancellationToken)
        {
            var cafeState = state.GetOrAddCafe(cafe.Slug, cafe.Name);
            var changed = false;

            var branches = await session.Sender.Send(
                new ListBranchesQuery { Page = 1, PageSize = 100 },
                cancellationToken);
            if (branches.IsFailure)
            {
                return Result.Failure<bool>(branches.Error!);
            }

            foreach (var definition in cafe.Branches)
            {
                var branch = branches.Value.Items.FirstOrDefault(
                    item => string.Equals(item.Name, definition.Name, StringComparison.Ordinal));
                if (branch is null)
                {
                    return Result.Failure<bool>(
                        SeedErrors.InvalidState($"The demo branch '{definition.Name}' was not found in '{cafe.Slug}'."));
                }

                var branchState = cafeState.GetOrAddBranch(definition.Name, branch.Id);
                branchState.Tables.Clear();

                var stationsChanged = await EnsureStationsAsync(session, branch.Id, cancellationToken);
                if (stationsChanged.IsFailure)
                {
                    return Result.Failure<bool>(stationsChanged.Error!);
                }

                if (stationsChanged.Value)
                {
                    changed = true;
                }

                var tables = await session.Sender.Send(
                    new ListTablesQuery { BranchId = branch.Id, Page = 1, PageSize = 100 },
                    cancellationToken);
                if (tables.IsFailure)
                {
                    return Result.Failure<bool>(tables.Error!);
                }

                var missing = TablesPerBranch - tables.Value.Items.Count;
                if (missing > 0)
                {
                    var created = await session.Sender.Send(
                        new AddTablesBulkCommand(branch.Id, missing),
                        cancellationToken);
                    if (created.IsFailure)
                    {
                        return Result.Failure<bool>(created.Error!);
                    }

                    changed = true;
                }

                var qrCodes = await session.Sender.Send(
                    new GetTableQrSheetQuery(branch.Id),
                    cancellationToken);
                if (qrCodes.IsFailure)
                {
                    return Result.Failure<bool>(qrCodes.Error!);
                }

                foreach (var table in qrCodes.Value.OrderBy(item => item.Number))
                {
                    var path = $"/t/{cafe.Slug}/q/{table.Code}";
                    branchState.Tables.Add(new SeedTableSummary(table.Number, path, BuildUrl(path)));
                }
            }

            return Result.Success(changed);
        }

        private static async Task<Result<bool>> EnsureStationsAsync(
            ISeedCafeSession session,
            Guid branchId,
            CancellationToken cancellationToken)
        {
            var stations = await session.Sender.Send(
                new ListStationsQuery { BranchId = branchId, Page = 1, PageSize = 100 },
                cancellationToken);
            if (stations.IsFailure)
            {
                return Result.Failure<bool>(stations.Error!);
            }

            var changed = false;
            var definitions = new[] { (Name: "Bar", SortOrder: 1), (Name: "Kitchen", SortOrder: 2) };

            foreach (var definition in definitions)
            {
                if (stations.Value.Items.Any(
                    item => string.Equals(item.Name, definition.Name, StringComparison.Ordinal)))
                {
                    continue;
                }

                var created = await session.Sender.Send(
                    new CreateStationCommand(branchId, definition.Name, definition.SortOrder),
                    cancellationToken);
                if (created.IsFailure)
                {
                    return Result.Failure<bool>(created.Error!);
                }

                changed = true;
            }

            return Result.Success(changed);
        }

        private string BuildUrl(string path)
        {
            var baseUrl = configuration[SeedConfigurationKeys.PublicAppBaseUrlKey];

            return Uri.TryCreate(baseUrl, UriKind.Absolute, out var origin)
                ? new Uri(origin, path).AbsoluteUri
                : path;
        }
    }
}
