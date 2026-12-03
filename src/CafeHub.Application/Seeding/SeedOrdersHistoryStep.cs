using System.Globalization;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Billing.Commands;
using CafeHub.Application.Billing.DTOs;
using CafeHub.Application.Billing.Queries;
using CafeHub.Application.Branches.Queries;
using CafeHub.Application.Orders;
using CafeHub.Application.Orders.Commands;
using CafeHub.Application.Orders.DTOs;
using CafeHub.Application.Orders.Queries;
using CafeHub.Application.Tables.DTOs;
using CafeHub.Application.Tables.Queries;
using CafeHub.Application.Wifi.DTOs;
using CafeHub.Application.Wifi.Queries;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedOrdersHistoryStep(
        SeedRunState state,
        SeedClock clock) : ISeedCafeStep
    {
        private const int OrdersPerDay = 15;
        private const int HistoryDays = 14;

        private static readonly string[] MenuNames =
            ["Latte", "Iced Latte", "Club Sandwich", "Cheesecake"];

        private static readonly string[] GuestDayNames =
            ["Amber", "Birch", "Cedar", "Dune", "Ember", "Fern", "Grove",
             "Harbor", "Iris", "Jade", "Kelp", "Lark", "Maple", "Nectar"];

        private static readonly string[] GuestOrderNames =
            ["Acorn", "Bloom", "Coral", "Daisy", "Echo", "Frost", "Glade",
             "Hazel", "Ivory", "Juniper", "Kite", "Lotus", "Meadow", "Nova", "Orchid"];

        public string Name => "cafe-orders-history";

        public async Task<Result<SeedStepOutcome>> ExecuteAsync(
            ISeedCafeSession session,
            SeedCafeDefinition cafe,
            CancellationToken cancellationToken)
        {
            var ensured = await EnsureCafeAsync(session, cafe, cancellationToken);
            if (ensured.IsFailure)
            {
                return Result.Failure<SeedStepOutcome>(ensured.Error!);
            }

            return Result.Success(ensured.Value ? SeedStepOutcome.Created() : SeedStepOutcome.Exists());
        }

        private async Task<Result<bool>> EnsureCafeAsync(
            ISeedCafeSession session,
            SeedCafeDefinition cafe,
            CancellationToken cancellationToken)
        {
            var cafeState = state.GetOrAddCafe(cafe.Slug, cafe.Name);
            var history = cafeState.History;
            history.ConfirmedPayments.Clear();
            history.RejectedOrders.Clear();
            history.OpenBillIds.Clear();
            history.GuestOrderReference = null;
            history.GuestBillReference = null;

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

            var tables = await session.Sender.Send(
                new GetTableQrSheetQuery(mainBranch.Id),
                cancellationToken);
            if (tables.IsFailure || tables.Value.Count < 4)
            {
                return Result.Failure<bool>(
                    tables.IsFailure
                        ? tables.Error!
                        : SeedErrors.InvalidState($"The demo cafe '{cafe.Slug}' has fewer than four tables."));
            }

            var products = MenuNames
                .Select(name => cafeState.Products.FirstOrDefault(
                    item => string.Equals(item.Name, name, StringComparison.Ordinal)))
                .Where(item => item is not null)
                .Select(item => item!)
                .ToArray();
            if (products.Length == 0)
            {
                return Result.Failure<bool>(
                    SeedErrors.InvalidState($"The demo menu for '{cafe.Slug}' has no orderable products."));
            }

            Guid? wifiPackageId = null;
            string? wifiCode = null;
            if (cafe.Slug == SeedDemoData.QamarSlug)
            {
                var packages = await session.Sender.Send(
                    new GetWifiPackagesQuery { Page = 1, PageSize = 100 },
                    cancellationToken);
                if (packages.IsFailure || packages.Value.Items.Count == 0)
                {
                    return Result.Failure<bool>(
                        packages.IsFailure
                            ? packages.Error!
                            : SeedErrors.InvalidState($"The demo cafe '{cafe.Slug}' has no WiFi package."));
                }

                wifiPackageId = packages.Value.Items[0].Id;

                var qr = await session.Sender.Send(new GetWifiQrQuery(mainBranch.Id), cancellationToken);
                if (qr.IsFailure)
                {
                    return Result.Failure<bool>(qr.Error!);
                }

                wifiCode = qr.Value.Code;
            }

            var today = new DateTimeOffset(clock.GetUtcNow().UtcDateTime.Date, TimeSpan.Zero);
            var changed = false;

            for (var day = 0; day < HistoryDays; day++)
            {
                var date = today.AddDays(-HistoryDays + day);
                var dayStart = date.AddHours(10);
                using var dayScope = clock.BeginScope(dayStart);

                var planned = new List<PlannedOrder>(OrdersPerDay);
                for (var index = 0; index < OrdersPerDay; index++)
                {
                    var kind = KindFor(cafe, index);
                    var tableIndex = TableIndexFor(kind, index);
                    var table = tables.Value[tableIndex];
                    var product = products[index % products.Length];
                    var displayName = GuestNameFor(day, index);
                    var keyDate = date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                    var idempotencyKey = $"seed-order-{cafe.Slug}-{keyDate}-o{index}";

                    var submitted = await SubmitAsync(
                        session,
                        kind,
                        table,
                        product,
                        displayName,
                        idempotencyKey,
                        wifiPackageId,
                        wifiCode,
                        cancellationToken);
                    if (submitted.IsFailure)
                    {
                        return Result.Failure<bool>(submitted.Error!);
                    }

                    planned.Add(new PlannedOrder(index, kind, submitted.Value, tableIndex));
                }

                var feed = await LoadFeedAsync(session, mainBranch.Id, cancellationToken);
                if (feed.IsFailure)
                {
                    return Result.Failure<bool>(feed.Error!);
                }

                var expired = new List<Guid>();
                foreach (var order in planned)
                {
                    if (!feed.Value.TryGetValue(order.Result.OrderNumber, out var item))
                    {
                        return Result.Failure<bool>(
                            SeedErrors.InvalidState(
                                $"The submitted order {order.Result.OrderNumber} was not found in the feed."));
                    }

                    var transitioned = await TransitionAsync(
                        session,
                        cafe,
                        order,
                        item,
                        history,
                        expired,
                        clock.GetUtcNow(),
                        cancellationToken);
                    if (transitioned.IsFailure)
                    {
                        return Result.Failure<bool>(transitioned.Error!);
                    }

                    changed |= transitioned.Value;
                }

                if (expired.Count > 0)
                {
                    using var expiryScope = clock.BeginScope(dayStart.AddMinutes(10));
                    foreach (var orderId in expired)
                    {
                        var result = await session.Sender.Send(
                            new ExpireStaleOrdersCommand(null, orderId),
                            cancellationToken);
                        if (result.IsFailure)
                        {
                            return Result.Failure<bool>(result.Error!);
                        }

                        changed |= result.Value.Count > 0;
                    }
                }

                for (var tableIndex = 0; tableIndex < 4; tableIndex++)
                {
                    var bill = await FindBillAsync(
                        session,
                        mainBranch.Id,
                        tables.Value[tableIndex].TableId,
                        date,
                        cancellationToken);
                    if (bill.IsFailure)
                    {
                        return Result.Failure<bool>(bill.Error!);
                    }

                    if (bill.Value is null)
                    {
                        continue;
                    }

                    if (history.GuestBillReference is null)
                    {
                        history.GuestBillReference = bill.Value.PublicReference;
                    }

                    var settled = await SettleAsync(
                        session,
                        bill.Value,
                        TargetFor(day, tableIndex),
                        day,
                        history,
                        clock.GetUtcNow(),
                        cancellationToken);
                    if (settled.IsFailure)
                    {
                        return Result.Failure<bool>(settled.Error!);
                    }

                    changed |= settled.Value;
                }

                var branchBills = await FindOpenBranchBillsAsync(
                    session,
                    mainBranch.Id,
                    cancellationToken);
                if (branchBills.IsFailure)
                {
                    return Result.Failure<bool>(branchBills.Error!);
                }

                foreach (var branchBill in branchBills.Value)
                {
                    if (history.GuestBillReference is null)
                    {
                        history.GuestBillReference = branchBill.PublicReference;
                    }

                    var settled = await SettleAsync(
                        session,
                        branchBill,
                        SettlementTarget.Cash,
                        day,
                        history,
                        clock.GetUtcNow(),
                        cancellationToken);
                    if (settled.IsFailure)
                    {
                        return Result.Failure<bool>(settled.Error!);
                    }

                    changed |= settled.Value;
                }
            }

            return Result.Success(changed);
        }

        private static string GuestNameFor(int day, int index) =>
            $"Guest {GuestDayNames[day]} {GuestOrderNames[index]}";

        private static string KindFor(SeedCafeDefinition cafe, int index)
        {
            if (index < 9)
            {
                return "accepted";
            }

            if (index == 9)
            {
                return "assisted";
            }

            if (index is 10 or 11)
            {
                return "rejected";
            }

            if (index is 12 or 13)
            {
                return "expired";
            }

            return cafe.Slug == SeedDemoData.QamarSlug ? "wifi" : "accepted-extra";
        }

        private static int TableIndexFor(string kind, int index) =>
            kind switch
            {
                "accepted" => index / 3,
                "assisted" or "accepted-extra" or "wifi" => 3,
                _ => 4,
            };

        private static SettlementTarget TargetFor(int day, int tableIndex) =>
            ((day + tableIndex) % 6) switch
            {
                0 => SettlementTarget.Cash,
                1 => SettlementTarget.Proof,
                2 => SettlementTarget.Hybrid,
                3 => SettlementTarget.Open,
                4 => SettlementTarget.PendingProof,
                _ => SettlementTarget.RejectedProof,
            };

        private static async Task<Result<SubmitOrderResult>> SubmitAsync(
            ISeedCafeSession session,
            string kind,
            TableQrData table,
            SeedProductState product,
            string displayName,
            string idempotencyKey,
            Guid? wifiPackageId,
            string? wifiCode,
            CancellationToken cancellationToken)
        {
            var lines = new[]
            {
                new SubmitOrderLine(
                    product.Id,
                    product.DefaultSizeId,
                    Array.Empty<Guid>(),
                    1,
                    product.DefaultPrice,
                    Array.Empty<decimal>()),
            };

            return kind switch
            {
                "assisted" => await session.Sender.Send(
                    new SubmitAssistedOrderCommand
                    {
                        IdempotencyKey = idempotencyKey,
                        TableId = table.TableId,
                        ServiceType = OrderServiceType.DineIn,
                        GuestDisplayName = displayName,
                        Lines = lines,
                    },
                    cancellationToken),
                "wifi" => await session.Sender.Send(
                    new SubmitWifiOrderCommand
                    {
                        IdempotencyKey = idempotencyKey,
                        Code = wifiCode,
                        PackageId = wifiPackageId!.Value,
                        GuestDisplayName = displayName,
                    },
                    cancellationToken),
                _ => await session.Sender.Send(
                    new SubmitOrderCommand
                    {
                        IdempotencyKey = idempotencyKey,
                        Code = table.Code,
                        ServiceType = OrderServiceType.DineIn,
                        Source = OrderSource.Guest,
                        GuestDisplayName = displayName,
                        GuestDeviceId = $"seed-{displayName.Replace(' ', '-').ToLowerInvariant()}",
                        Lines = lines,
                    },
                    cancellationToken),
            };
        }

        private static async Task<Result<Dictionary<int, OrderFeedItem>>> LoadFeedAsync(
            ISeedCafeSession session,
            Guid branchId,
            CancellationToken cancellationToken)
        {
            var items = new Dictionary<int, OrderFeedItem>();
            for (var page = 1; page <= 5; page++)
            {
                var feed = await session.Sender.Send(
                    new GetOrderFeedQuery
                    {
                        BranchId = branchId,
                        Page = page,
                        PageSize = 100,
                        IncludeMuted = true,
                    },
                    cancellationToken);
                if (feed.IsFailure)
                {
                    return Result.Failure<Dictionary<int, OrderFeedItem>>(feed.Error!);
                }

                foreach (var item in feed.Value.Items)
                {
                    items[item.OrderNumber] = item;
                }

                if (!feed.Value.HasNextPage)
                {
                    break;
                }
            }

            return Result.Success(items);
        }

        private static async Task<Result<bool>> TransitionAsync(
            ISeedCafeSession session,
            SeedCafeDefinition cafe,
            PlannedOrder order,
            OrderFeedItem item,
            SeedHistoryState history,
            List<Guid> expired,
            DateTimeOffset at,
            CancellationToken cancellationToken)
        {
            switch (order.Kind)
            {
                case "accepted":
                case "accepted-extra":
                case "assisted":
                    if (item.Status == nameof(OrderStatus.Pending))
                    {
                        var accepted = await session.Sender.Send(
                            new AcceptOrderCommand(item.Id),
                            cancellationToken);
                        if (accepted.IsFailure)
                        {
                            return Result.Failure<bool>(accepted.Error!);
                        }

                        if (order.Kind == "accepted"
                            && order.Index == 0
                            && history.GuestOrderReference is null)
                        {
                            history.GuestOrderReference = order.Result.PublicReference;
                        }

                        return Result.Success(true);
                    }

                    if (item.Status == nameof(OrderStatus.Accepted))
                    {
                        if (order.Kind == "accepted"
                            && order.Index == 0
                            && history.GuestOrderReference is null)
                        {
                            history.GuestOrderReference = order.Result.PublicReference;
                        }

                        return Result.Success(false);
                    }

                    return Result.Failure<bool>(
                        SeedErrors.InvalidState(
                            $"The demo order in '{cafe.Slug}' is {item.Status} instead of Accepted."));

                case "rejected":
                    if (item.Status == nameof(OrderStatus.Pending))
                    {
                        var rejected = await session.Sender.Send(
                            new RejectOrderCommand(item.Id, "Demo rejection reason."),
                            cancellationToken);
                        if (rejected.IsFailure)
                        {
                            return Result.Failure<bool>(rejected.Error!);
                        }

                        history.RejectedOrders.Add(new SeedHistoryOrderRef(item.Id, at));
                        return Result.Success(true);
                    }

                    if (item.Status == nameof(OrderStatus.Rejected))
                    {
                        history.RejectedOrders.Add(new SeedHistoryOrderRef(item.Id, at));
                        return Result.Success(false);
                    }

                    return Result.Failure<bool>(
                        SeedErrors.InvalidState(
                            $"The demo order in '{cafe.Slug}' is {item.Status} instead of Rejected."));

                case "expired":
                    if (item.Status == nameof(OrderStatus.Pending))
                    {
                        expired.Add(item.Id);
                    }

                    return Result.Success(false);

                default:
                    return Result.Success(false);
            }
        }

        private static async Task<Result<BillListItem?>> FindBillAsync(
            ISeedCafeSession session,
            Guid branchId,
            Guid tableId,
            DateTimeOffset date,
            CancellationToken cancellationToken)
        {
            var bills = await session.Sender.Send(
                new GetBillsQuery
                {
                    BranchId = branchId,
                    TableId = tableId,
                    Page = 1,
                    PageSize = 50,
                },
                cancellationToken);
            if (bills.IsFailure)
            {
                return Result.Failure<BillListItem?>(bills.Error!);
            }

            // Reuse an open bill only once its own day has been reached; the last day may stay open.
            // This settles a carried-over bill instead of skipping the later day's target, and stays
            // idempotent on a re-run because a future-dated open bill is never pulled backwards.
            return Result.Success<BillListItem?>(
                bills.Value.Items.FirstOrDefault(
                    item => item.Status == nameof(BillStatus.Open)
                        && item.OpenedAt.UtcDateTime.Date <= date.UtcDateTime.Date)
                ?? bills.Value.Items.FirstOrDefault(
                    item => item.OpenedAt.UtcDateTime.Date == date.UtcDateTime.Date));
        }

        private static async Task<Result<IReadOnlyList<BillListItem>>> FindOpenBranchBillsAsync(
            ISeedCafeSession session,
            Guid branchId,
            CancellationToken cancellationToken)
        {
            var bills = await session.Sender.Send(
                new GetBillsQuery
                {
                    BranchId = branchId,
                    Status = BillStatus.Open,
                    Page = 1,
                    PageSize = 50,
                },
                cancellationToken);
            if (bills.IsFailure)
            {
                return Result.Failure<IReadOnlyList<BillListItem>>(bills.Error!);
            }

            // A missing table id marks a branch or WiFi bill, which the table loop never reaches.
            return Result.Success<IReadOnlyList<BillListItem>>(
                bills.Value.Items.Where(item => item.TableNumber is null).ToArray());
        }

        private static async Task<Result<bool>> SettleAsync(
            ISeedCafeSession session,
            BillListItem bill,
            SettlementTarget target,
            int day,
            SeedHistoryState history,
            DateTimeOffset at,
            CancellationToken cancellationToken)
        {
            var payments = await GetPaymentsAsync(session, bill, cancellationToken);
            if (payments.IsFailure)
            {
                return Result.Failure<bool>(payments.Error!);
            }

            if (bill.Status == nameof(BillStatus.Closed))
            {
                RecordConfirmed(history, bill, payments.Value.Items, at);
                return Result.Success(false);
            }

            RecordConfirmed(history, bill, payments.Value.Items, at);

            var changed = target switch
            {
                SettlementTarget.Cash => await PayCashAsync(session, bill, day, history, at, cancellationToken),
                SettlementTarget.Proof => await PayProofAsync(session, bill, day, history, at, cancellationToken),
                SettlementTarget.Hybrid => await PayHybridAsync(session, bill, day, history, at, cancellationToken),
                SettlementTarget.PendingProof => await SubmitPendingProofAsync(
                    session,
                    bill,
                    day,
                    payments.Value.Items,
                    cancellationToken),
                SettlementTarget.RejectedProof => await SubmitRejectedProofAsync(
                    session,
                    bill,
                    day,
                    payments.Value.Items,
                    cancellationToken),
                _ => Result.Success(false),
            };

            return changed;
        }

        private static async Task<Result<bool>> PayCashAsync(
            ISeedCafeSession session,
            BillListItem bill,
            int day,
            SeedHistoryState history,
            DateTimeOffset at,
            CancellationToken cancellationToken)
        {
            if (bill.PaidAmount > 0)
            {
                return Result.Success(false);
            }

            var cash = await session.Sender.Send(
                new ConfirmCashPaymentCommand
                {
                    BillId = bill.Id,
                    Amount = bill.RemainingAmount,
                    IdempotencyKey = $"seed-cash-{bill.Id:N}-{bill.OpenedAt.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}",
                },
                cancellationToken);
            if (cash.IsFailure)
            {
                return Result.Failure<bool>(cash.Error!);
            }

            RecordPayment(
                history,
                new SeedHistoryPayment(
                    cash.Value.PaymentId,
                    bill.Id,
                    bill.PublicReference,
                    cash.Value.Amount,
                    at));

            return await CloseAsync(session, bill.Id, cancellationToken);
        }

        private static async Task<Result<bool>> PayProofAsync(
            ISeedCafeSession session,
            BillListItem bill,
            int day,
            SeedHistoryState history,
            DateTimeOffset at,
            CancellationToken cancellationToken)
        {
            if (bill.PaidAmount >= bill.TotalAmount)
            {
                return await CloseAsync(session, bill.Id, cancellationToken);
            }

            var payments = await GetPaymentsAsync(session, bill, cancellationToken);
            if (payments.IsFailure)
            {
                return Result.Failure<bool>(payments.Error!);
            }

            var pending = payments.Value.Items.FirstOrDefault(
                payment => payment.Status == nameof(PaymentStatus.PendingReview));
            if (pending is not null)
            {
                var confirmed = await ConfirmAsync(
                    session,
                    bill,
                    pending.Id,
                    bill.RemainingAmount,
                    history,
                    at,
                    cancellationToken);
                return confirmed.IsFailure
                    ? confirmed
                    : await CloseAsync(session, bill.Id, cancellationToken);
            }

            if (payments.Value.Items.Any(payment => payment.Status == nameof(PaymentStatus.Confirmed)))
            {
                return await CloseAsync(session, bill.Id, cancellationToken);
            }

            if (payments.Value.Items.Any(payment => payment.Status == nameof(PaymentStatus.Rejected)))
            {
                return Result.Success(false);
            }

            var proof = await SubmitProofAsync(session, bill, bill.RemainingAmount, day, cancellationToken);
            if (proof.IsFailure)
            {
                return Result.Failure<bool>(proof.Error!);
            }

            if (proof.Value.Status != nameof(PaymentStatus.PendingReview))
            {
                return Result.Success(false);
            }

            var result = await ConfirmAsync(
                session,
                bill,
                proof.Value.PaymentId,
                bill.RemainingAmount,
                history,
                at,
                cancellationToken);
            return result.IsFailure
                ? result
                : await CloseAsync(session, bill.Id, cancellationToken);
        }

        private static async Task<Result<bool>> PayHybridAsync(
            ISeedCafeSession session,
            BillListItem bill,
            int day,
            SeedHistoryState history,
            DateTimeOffset at,
            CancellationToken cancellationToken)
        {
            if (bill.PaidAmount == 0)
            {
                var half = decimal.Round(bill.RemainingAmount / 2m, 2);
                if (half <= 0)
                {
                    return Result.Success(false);
                }

                var cash = await session.Sender.Send(
                    new ConfirmCashPaymentCommand
                    {
                        BillId = bill.Id,
                        Amount = half,
                        IdempotencyKey = $"seed-cash-{bill.Id:N}-{bill.OpenedAt.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}",
                    },
                    cancellationToken);
                if (cash.IsFailure)
                {
                    return Result.Failure<bool>(cash.Error!);
                }

                RecordPayment(
                    history,
                    new SeedHistoryPayment(
                        cash.Value.PaymentId,
                        bill.Id,
                        bill.PublicReference,
                        cash.Value.Amount,
                        at));
            }

            var fresh = await session.Sender.Send(new GetBillQuery(bill.Id), cancellationToken);
            if (fresh.IsFailure)
            {
                return Result.Failure<bool>(fresh.Error!);
            }

            if (fresh.Value.RemainingAmount <= 0)
            {
                return await CloseAsync(session, bill.Id, cancellationToken);
            }

            var proof = await SubmitProofAsync(
                session,
                bill,
                fresh.Value.RemainingAmount,
                day,
                cancellationToken);
            if (proof.IsFailure)
            {
                return Result.Failure<bool>(proof.Error!);
            }

            if (proof.Value.Status == nameof(PaymentStatus.PendingReview))
            {
                var result = await ConfirmAsync(
                    session,
                    bill,
                    proof.Value.PaymentId,
                    fresh.Value.RemainingAmount,
                    history,
                    at,
                    cancellationToken);
                if (result.IsFailure)
                {
                    return result;
                }
            }

            return await CloseAsync(session, bill.Id, cancellationToken);
        }

        private static async Task<Result<bool>> SubmitPendingProofAsync(
            ISeedCafeSession session,
            BillListItem bill,
            int day,
            IReadOnlyList<PaymentListItem> payments,
            CancellationToken cancellationToken)
        {
            if (payments.Any(payment =>
                payment.Status is nameof(PaymentStatus.PendingReview)
                    or nameof(PaymentStatus.Confirmed)
                    or nameof(PaymentStatus.Rejected)))
            {
                return Result.Success(false);
            }

            var proof = await SubmitProofAsync(session, bill, bill.RemainingAmount, day, cancellationToken);

            return proof.IsFailure ? Result.Failure<bool>(proof.Error!) : Result.Success(true);
        }

        private static async Task<Result<bool>> SubmitRejectedProofAsync(
            ISeedCafeSession session,
            BillListItem bill,
            int day,
            IReadOnlyList<PaymentListItem> payments,
            CancellationToken cancellationToken)
        {
            var pending = payments.FirstOrDefault(
                payment => payment.Status == nameof(PaymentStatus.PendingReview));
            if (pending is not null)
            {
                var rejected = await session.Sender.Send(
                    new RejectPaymentCommand
                    {
                        PaymentId = pending.Id,
                        Reason = "Demo proof rejection.",
                    },
                    cancellationToken);
                return rejected.IsFailure ? Result.Failure<bool>(rejected.Error!) : Result.Success(true);
            }

            if (payments.Any(payment =>
                payment.Status is nameof(PaymentStatus.Confirmed) or nameof(PaymentStatus.Rejected)))
            {
                return Result.Success(false);
            }

            var proof = await SubmitProofAsync(session, bill, bill.RemainingAmount, day, cancellationToken);
            if (proof.IsFailure)
            {
                return Result.Failure<bool>(proof.Error!);
            }

            var reject = await session.Sender.Send(
                new RejectPaymentCommand
                {
                    PaymentId = proof.Value.PaymentId,
                    Reason = "Demo proof rejection.",
                },
                cancellationToken);
            return reject.IsFailure ? Result.Failure<bool>(reject.Error!) : Result.Success(true);
        }

        private static async Task<Result<SubmitPaymentProofResult>> SubmitProofAsync(
            ISeedCafeSession session,
            BillListItem bill,
            decimal amount,
            int day,
            CancellationToken cancellationToken)
        {
            return await session.Sender.Send(
                new SubmitPaymentProofCommand
                {
                    BillReference = bill.PublicReference,
                    ClaimedAmount = amount,
                    Note = "Demo InstaPay proof.",
                    Content = SeedMedia.CreatePngStream(),
                    IdempotencyKey = $"seed-proof-{bill.Id:N}-{bill.OpenedAt.UtcDateTime.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}",
                },
                cancellationToken);
        }

        private static async Task<Result<bool>> ConfirmAsync(
            ISeedCafeSession session,
            BillListItem bill,
            Guid paymentId,
            decimal amount,
            SeedHistoryState history,
            DateTimeOffset at,
            CancellationToken cancellationToken)
        {
            var confirmed = await session.Sender.Send(
                new ConfirmPaymentCommand { PaymentId = paymentId, Amount = amount },
                cancellationToken);
            if (confirmed.IsFailure)
            {
                return Result.Failure<bool>(confirmed.Error!);
            }

            RecordPayment(
                history,
                new SeedHistoryPayment(
                    confirmed.Value.PaymentId,
                    bill.Id,
                    bill.PublicReference,
                    confirmed.Value.Amount,
                    at));

            return Result.Success(true);
        }

        private static async Task<Result<bool>> CloseAsync(
            ISeedCafeSession session,
            Guid billId,
            CancellationToken cancellationToken)
        {
            var closed = await session.Sender.Send(
                new CloseBillCommand { BillId = billId, Reason = Bill.AutomaticCloseReason },
                cancellationToken);
            if (closed.IsFailure)
            {
                return Result.Failure<bool>(closed.Error!);
            }

            var receipt = await session.Sender.Send(
                new GetBillReceiptQuery(billId),
                cancellationToken);

            return receipt.IsFailure ? Result.Failure<bool>(receipt.Error!) : Result.Success(true);
        }

        private static async Task<Result<OffsetPageResult>> GetPaymentsAsync(
            ISeedCafeSession session,
            BillListItem bill,
            CancellationToken cancellationToken)
        {
            var payments = await session.Sender.Send(
                new GetPaymentsQuery
                {
                    BranchId = bill.BranchId,
                    BillId = bill.Id,
                    Page = 1,
                    PageSize = 100,
                },
                cancellationToken);

            return payments.IsFailure
                ? Result.Failure<OffsetPageResult>(payments.Error!)
                : Result.Success(new OffsetPageResult(payments.Value.Items));
        }

        private static void RecordConfirmed(
            SeedHistoryState history,
            BillListItem bill,
            IReadOnlyList<PaymentListItem> payments,
            DateTimeOffset at)
        {
            foreach (var payment in payments.Where(
                item => item.Status == nameof(PaymentStatus.Confirmed)))
            {
                RecordPayment(
                    history,
                    new SeedHistoryPayment(
                        payment.Id,
                        bill.Id,
                        bill.PublicReference,
                        payment.Amount,
                        at));
            }
        }

        private static void RecordPayment(SeedHistoryState history, SeedHistoryPayment payment)
        {
            if (history.ConfirmedPayments.All(item => item.PaymentId != payment.PaymentId))
            {
                history.ConfirmedPayments.Add(payment);
            }
        }

        private enum SettlementTarget
        {
            Cash,
            Proof,
            Hybrid,
            Open,
            PendingProof,
            RejectedProof,
        }

        private sealed record PlannedOrder(
            int Index,
            string Kind,
            SubmitOrderResult Result,
            int TableIndex);

        private sealed record OffsetPageResult(IReadOnlyList<PaymentListItem> Items);
    }
}
