using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Branches.Queries;
using CafeHub.Application.Inventory.Commands;
using CafeHub.Application.Inventory.DTOs;
using CafeHub.Application.Inventory.Queries;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedInventoryStep(
        ISeedCafeSessionFactory sessions,
        SeedRunState state) : ISeedStep
    {
        public string Name => "cafe-inventory";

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
            state.GetOrAddCafe(cafe.Slug, cafe.Name);
            var changed = false;
            var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);

            var branches = await session.Sender.Send(
                new ListBranchesQuery { Page = 1, PageSize = 100 },
                cancellationToken);
            if (branches.IsFailure)
            {
                return Result.Failure<bool>(branches.Error!);
            }

            var mainBranch = branches.Value.Items.FirstOrDefault(
                item => string.Equals(item.Name, cafe.Branches[0].Name, StringComparison.Ordinal));
            if (mainBranch is null)
            {
                return Result.Failure<bool>(
                    SeedErrors.InvalidState($"The demo branch '{cafe.Branches[0].Name}' was not found in '{cafe.Slug}'."));
            }

            var items = await session.Sender.Send(
                new ListInventoryItemsQuery { Page = 1, PageSize = 100 },
                cancellationToken);
            if (items.IsFailure)
            {
                return Result.Failure<bool>(items.Error!);
            }

            var itemIds = items.Value.Items
                .GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First().Id, StringComparer.OrdinalIgnoreCase);

            foreach (var definition in SeedInventoryData.Items)
            {
                if (itemIds.ContainsKey(definition.Name))
                {
                    continue;
                }

                var created = await session.Sender.Send(
                    new CreateInventoryItemCommand(
                        definition.Name,
                        definition.Unit,
                        definition.LowStockThreshold,
                        definition.TracksExpiry,
                        definition.TracksExpiry ? definition.NearExpiryDays : null),
                    cancellationToken);
                if (created.IsFailure)
                {
                    return Result.Failure<bool>(created.Error!);
                }

                itemIds[definition.Name] = created.Value.Id;
                changed = true;
            }

            foreach (var definition in SeedInventoryData.Items)
            {
                var itemId = itemIds[definition.Name];
                var batches = await session.Sender.Send(
                    new ListInventoryBatchesQuery
                    {
                        BranchId = mainBranch.Id,
                        ItemId = itemId,
                        Page = 1,
                        PageSize = 100,
                    },
                    cancellationToken);
                if (batches.IsFailure)
                {
                    return Result.Failure<bool>(batches.Error!);
                }

                var missing = 2 - batches.Value.Items.Count;
                for (var index = 0; index < missing; index++)
                {
                    var batchIndex = batches.Value.Items.Count + index + 1;
                    var quantity = definition.LowStock && batchIndex == 1
                        ? 1m
                        : batchIndex == 1
                            ? definition.InitialQuantity
                            : decimal.Round(definition.InitialQuantity / 2m, 3);
                    var expiryDate = definition.TracksExpiry
                        ? today.AddDays(definition.NearExpiry && batchIndex == 1 ? definition.NearExpiryDays : 30)
                        : (DateOnly?)null;

                    var received = await session.Sender.Send(
                        new ReceiveStockCommand
                        {
                            BranchId = mainBranch.Id,
                            ItemId = itemId,
                            ReceivedQuantity = quantity,
                            ReceivedDate = today,
                            ExpiryDate = expiryDate,
                            IdempotencyKey = $"seed-batch-{cafe.Slug}-{definition.Key}-{batchIndex}",
                        },
                        cancellationToken);
                    if (received.IsFailure)
                    {
                        return Result.Failure<bool>(received.Error!);
                    }

                    changed = true;
                }

                if (definition != SeedInventoryData.Items[0] && definition != SeedInventoryData.Items[1])
                {
                    continue;
                }

                var movements = await session.Sender.Send(
                    new ListStockMovementsQuery
                    {
                        BranchId = mainBranch.Id,
                        ItemId = itemId,
                        Page = 1,
                        PageSize = 100,
                    },
                    cancellationToken);
                if (movements.IsFailure)
                {
                    return Result.Failure<bool>(movements.Error!);
                }

                if (!movements.Value.Items.Any(
                    movement => movement.Type == StockMovementType.Consume.ToString()))
                {
                    var consumed = await session.Sender.Send(
                        new RecordStockMovementCommand
                        {
                            BranchId = mainBranch.Id,
                            ItemId = itemId,
                            Type = StockMovementType.Consume,
                            Quantity = 1m,
                            Reason = "Demo consumption",
                            IdempotencyKey = $"seed-move-consume-{cafe.Slug}-{definition.Key}",
                        },
                        cancellationToken);
                    if (consumed.IsFailure)
                    {
                        return Result.Failure<bool>(consumed.Error!);
                    }

                    changed = true;
                }

                if (!movements.Value.Items.Any(
                    movement => movement.Type == StockMovementType.Waste.ToString()))
                {
                    var wasted = await session.Sender.Send(
                        new RecordStockMovementCommand
                        {
                            BranchId = mainBranch.Id,
                            ItemId = itemId,
                            Type = StockMovementType.Waste,
                            Quantity = 0.5m,
                            Reason = "Demo waste",
                            IdempotencyKey = $"seed-move-waste-{cafe.Slug}-{definition.Key}",
                        },
                        cancellationToken);
                    if (wasted.IsFailure)
                    {
                        return Result.Failure<bool>(wasted.Error!);
                    }

                    changed = true;
                }
            }

            var alerts = await session.Sender.Send(
                new ListInventoryAlertsQuery
                {
                    BranchId = mainBranch.Id,
                    Page = 1,
                    PageSize = 100,
                },
                cancellationToken);

            return alerts.IsFailure
                ? Result.Failure<bool>(alerts.Error!)
                : Result.Success(changed);
        }
    }
}
