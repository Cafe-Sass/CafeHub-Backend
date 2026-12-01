using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Branches.Queries;
using CafeHub.Application.Menu;
using CafeHub.Application.Menu.Commands;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Menu.Queries;
using CafeHub.Application.Pagination;
using CafeHub.Application.Stations.Queries;
using CafeHub.Domain.Tenants;
using MediatR;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedMenuStep(
        ISeedCafeSessionFactory sessions,
        SeedRunState state) : ISeedStep
    {
        private static readonly string[] UnavailableInSecondBranch = ["Croissant", "Muffin"];

        public string Name => "cafe-menu";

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
            cafeState.Products.Clear();
            var changed = false;

            var branches = await session.Sender.Send(
                new ListBranchesQuery { Page = 1, PageSize = 100 },
                cancellationToken);
            if (branches.IsFailure)
            {
                return Result.Failure<bool>(branches.Error!);
            }

            var mainBranch = branches.Value.Items.FirstOrDefault(
                item => string.Equals(item.Name, cafe.Branches[0].Name, StringComparison.Ordinal));
            var secondBranch = branches.Value.Items.FirstOrDefault(
                item => string.Equals(item.Name, cafe.Branches[1].Name, StringComparison.Ordinal));
            if (mainBranch is null || secondBranch is null)
            {
                return Result.Failure<bool>(
                    SeedErrors.InvalidState($"The demo branches were not found in '{cafe.Slug}'."));
            }

            var stations = await session.Sender.Send(
                new ListStationsQuery { BranchId = mainBranch.Id, Page = 1, PageSize = 100 },
                cancellationToken);
            if (stations.IsFailure)
            {
                return Result.Failure<bool>(stations.Error!);
            }

            var bar = stations.Value.Items.FirstOrDefault(item => item.Name == "Bar");
            var kitchen = stations.Value.Items.FirstOrDefault(item => item.Name == "Kitchen");
            if (bar is null || kitchen is null)
            {
                return Result.Failure<bool>(
                    SeedErrors.InvalidState($"The demo stations were not found in '{cafe.Slug}'."));
            }

            var categories = await EnsureCategoriesAsync(session, cancellationToken);
            if (categories.IsFailure)
            {
                return Result.Failure<bool>(categories.Error!);
            }

            changed |= categories.Value.Changed;

            var products = await session.Sender.Send(
                new ListProductsQuery { Page = 1, PageSize = 100 },
                cancellationToken);
            if (products.IsFailure)
            {
                return Result.Failure<bool>(products.Error!);
            }

            var existingProducts = products.Value.Items
                .GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            var stationIds = new Dictionary<string, Guid>(StringComparer.Ordinal)
            {
                ["Bar"] = bar.Id,
                ["Kitchen"] = kitchen.Id,
            };

            foreach (var definition in SeedMenuData.Products)
            {
                ProductResponse product;
                if (existingProducts.TryGetValue(definition.Name, out var existing))
                {
                    var loaded = await session.Sender.Send(
                        new GetProductQuery(existing.Id),
                        cancellationToken);
                    if (loaded.IsFailure)
                    {
                        return Result.Failure<bool>(loaded.Error!);
                    }

                    product = loaded.Value;
                }
                else
                {
                    var created = await session.Sender.Send(
                        BuildCreateProductCommand(
                            categories.Value.ByName[definition.CategoryName],
                            definition),
                        cancellationToken);
                    if (created.IsFailure)
                    {
                        return Result.Failure<bool>(created.Error!);
                    }

                    product = created.Value;
                    changed = true;
                }

                var defaultSize = product.Sizes.FirstOrDefault(size => size.IsDefault);
                if (defaultSize is null)
                {
                    return Result.Failure<bool>(
                        SeedErrors.InvalidState($"The demo product '{definition.Name}' has no default size."));
                }

                cafeState.Products.Add(new SeedProductState(
                    product.Id,
                    product.Name,
                    defaultSize.Id,
                    defaultSize.Price,
                    definition.StationName));

                var routed = await EnsureStationRoutingAsync(
                    session.Sender,
                    product.Id,
                    mainBranch.Id,
                    stationIds[definition.StationName],
                    cancellationToken);
                if (routed.IsFailure)
                {
                    return Result.Failure<bool>(routed.Error!);
                }

                changed |= routed.Value;
            }

            var availability = await session.Sender.Send(
                new ListBranchProductAvailabilityQuery
                {
                    BranchId = secondBranch.Id,
                    Page = 1,
                    PageSize = 100,
                },
                cancellationToken);
            if (availability.IsFailure)
            {
                return Result.Failure<bool>(availability.Error!);
            }

            foreach (var productName in UnavailableInSecondBranch)
            {
                var product = cafeState.Products.FirstOrDefault(
                    item => string.Equals(item.Name, productName, StringComparison.Ordinal));
                if (product is null)
                {
                    continue;
                }

                var current = availability.Value.Items.FirstOrDefault(
                    item => item.ProductId == product.Id);
                if (current is { Available: false })
                {
                    continue;
                }

                var unavailable = await session.Sender.Send(
                    new SetBranchProductAvailabilityCommand(
                        secondBranch.Id,
                        product.Id,
                        false,
                        BranchProductAvailabilityReasons.Manual),
                    cancellationToken);
                if (unavailable.IsFailure)
                {
                    return Result.Failure<bool>(unavailable.Error!);
                }

                changed = true;
            }

            var importChanged = await EnsureImportSessionAsync(session, cancellationToken);
            if (importChanged.IsFailure)
            {
                return Result.Failure<bool>(importChanged.Error!);
            }

            changed |= importChanged.Value;

            return Result.Success(changed);
        }

        internal static CreateProductCommand BuildCreateProductCommand(
            Guid categoryId,
            SeedProductDefinition definition)
        {
            return new CreateProductCommand(
                categoryId,
                null,
                definition.Name,
                definition.Description,
                null,
                definition.Kind,
                definition.Caffeine,
                definition.PreparationMinutes,
                definition.SortOrder,
                definition.Sizes
                    .Select(size => new ProductSizeInput(null, size.Name, size.Price, size.IsDefault))
                    .ToArray(),
                definition.Addons
                    .Select(addon => new ProductAddonInput(null, addon.Name, addon.Price))
                    .ToArray(),
                definition.Tags
                    .Select(tag => new ProductTagInput(null, tag))
                    .ToArray());
        }

        internal static async Task<Result<bool>> EnsureStationRoutingAsync(
            ISender sender,
            Guid productId,
            Guid branchId,
            Guid stationId,
            CancellationToken cancellationToken)
        {
            var current = await sender.Send(
                new GetProductStationAssignmentQuery(productId, branchId),
                cancellationToken);
            if (current.IsFailure)
            {
                return IsRoutingNotReady(current.Error!)
                    ? Result.Success(false)
                    : Result.Failure<bool>(current.Error!);
            }

            if (current.Value.Assignment?.StationId == stationId)
            {
                return Result.Success(false);
            }

            var assigned = await sender.Send(
                new SetProductStationAssignmentCommand(
                    productId,
                    branchId,
                    stationId,
                    current.Value.ConcurrencyToken),
                cancellationToken);
            if (assigned.IsFailure)
            {
                return IsRoutingNotReady(assigned.Error!)
                    ? Result.Success(false)
                    : Result.Failure<bool>(assigned.Error!);
            }

            return Result.Success(true);
        }

        private static bool IsRoutingNotReady(Error error)
        {
            return string.Equals(
                error.Code,
                ProductErrors.RoutingNotReadyCode,
                StringComparison.Ordinal);
        }

        private static async Task<Result<CategoryResult>> EnsureCategoriesAsync(
            ISeedCafeSession session,
            CancellationToken cancellationToken)
        {
            var tree = await session.Sender.Send(
                new GetMenuCategoryTreeQuery(
                    false,
                    new OffsetPageRequest { Page = 1, PageSize = 100 }),
                cancellationToken);
            if (tree.IsFailure)
            {
                return Result.Failure<CategoryResult>(tree.Error!);
            }

            var byName = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in tree.Value.Items)
            {
                byName[root.Name] = root.Id;
                foreach (var child in root.Children)
                {
                    byName[child.Name] = child.Id;
                }
            }

            var changed = false;
            foreach (var definition in SeedMenuData.Categories)
            {
                if (byName.ContainsKey(definition.Name))
                {
                    continue;
                }

                Guid? parentId = definition.ParentName is null
                    ? null
                    : byName[definition.ParentName];

                var created = await session.Sender.Send(
                    new CreateMenuCategoryCommand(parentId, definition.Name, definition.SortOrder),
                    cancellationToken);
                if (created.IsFailure)
                {
                    return Result.Failure<CategoryResult>(created.Error!);
                }

                byName[definition.Name] = created.Value.Id;
                changed = true;
            }

            return Result.Success(new CategoryResult(changed, byName));
        }

        private static async Task<Result<bool>> EnsureImportSessionAsync(
            ISeedCafeSession session,
            CancellationToken cancellationToken)
        {
            var sessions = await session.Sender.Send(
                new ListMenuImportSessionsQuery(
                    new OffsetPageRequest { Page = 1, PageSize = 100 }),
                cancellationToken);
            if (sessions.IsFailure)
            {
                return Result.Failure<bool>(sessions.Error!);
            }

            if (sessions.Value.Items.Any(item => item.CreatedBy == session.OwnerUserId))
            {
                return Result.Success(false);
            }

            var created = await session.Sender.Send(
                new CreateMenuImportSessionCommand(SeedMedia.CreatePngStream()),
                cancellationToken);
            if (created.IsFailure)
            {
                return Result.Failure<bool>(created.Error!);
            }

            var extracted = await session.Sender.Send(
                new ExtractMenuImportCommand(created.Value.Id),
                cancellationToken);

            return extracted.IsFailure
                ? Result.Failure<bool>(extracted.Error!)
                : Result.Success(true);
        }

        private sealed record CategoryResult(bool Changed, IReadOnlyDictionary<string, Guid> ByName);
    }
}
