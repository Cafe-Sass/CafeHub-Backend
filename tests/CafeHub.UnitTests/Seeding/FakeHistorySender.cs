using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Attendance.DTOs;
using CafeHub.Application.Attendance.Queries;
using CafeHub.Application.Billing;
using CafeHub.Application.Billing.Commands;
using CafeHub.Application.Billing.DTOs;
using CafeHub.Application.Billing.Queries;
using CafeHub.Application.Branches.DTOs;
using CafeHub.Application.Branches.Queries;
using CafeHub.Application.Guests.Commands;
using CafeHub.Application.Guests.Queries;
using CafeHub.Application.Orders;
using CafeHub.Application.Orders.Commands;
using CafeHub.Application.Orders.DTOs;
using CafeHub.Application.Orders.Queries;
using CafeHub.Application.Pagination;
using CafeHub.Application.Printing.Queries;
using CafeHub.Application.Refunds.DTOs;
using CafeHub.Application.Refunds.Queries;
using CafeHub.Application.Seeding;
using CafeHub.Application.Staff.Queries;
using CafeHub.Application.Tables.DTOs;
using CafeHub.Application.Tables.Queries;
using CafeHub.Application.Wifi.DTOs;
using CafeHub.Application.Wifi.Queries;
using CafeHub.Domain.Tenants;
using MediatR;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class FakeHistorySender : ISender
    {
        private readonly SeedClock clock;
        private readonly Dictionary<string, Guid> branchIds = new(StringComparer.Ordinal);
        private readonly Dictionary<string, IReadOnlyList<TableQrData>> tables = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<FakeOrder>> orders = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<FakeBill>> bills = new(StringComparer.Ordinal);
        private readonly Dictionary<Guid, FakePayment> payments = [];
        private readonly Dictionary<string, Guid> idempotentOrders = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Guid> idempotentProofs = new(StringComparer.Ordinal);
        private readonly Dictionary<Guid, bool> receipts = [];
        private readonly Dictionary<string, string> wifiCodes = new(StringComparer.Ordinal);
        private int nextOrderNumber = 1;

        public FakeHistorySender(SeedClock clock)
        {
            this.clock = clock;
            foreach (var cafe in SeedDemoData.Cafes)
            {
                var branchId = Guid.NewGuid();
                branchIds[cafe.Slug] = branchId;
                tables[cafe.Slug] = Enumerable.Range(1, 12)
                    .Select(number => new TableQrData(
                        Guid.NewGuid(),
                        number,
                        null,
                        $"qr-{cafe.Slug}-{number}",
                        1))
                    .ToArray();
                orders[cafe.Slug] = [];
                bills[cafe.Slug] = [];
                wifiCodes[cafe.Slug] = $"wifi-{cafe.Slug}";
            }
        }

        public string CurrentCafeSlug { get; set; } = SeedDemoData.NagmaSlug;

        public int OrdersCreated => orders.Values.Sum(list => list.Count);

        public int BillsCreated => bills.Values.Sum(list => list.Count);

        public int PaymentsCreated => payments.Count;

        public int ReceiptsCreated => receipts.Count(value => value.Value);

        public IReadOnlyList<string> OrderStatuses =>
            orders.Values.SelectMany(list => list).Select(order => order.Status).ToArray();

        public List<CloseBillCommand> CloseBillCommands { get; } = [];

        public List<(string CafeSlug, string Kind, string DisplayName)> GuestNames { get; } = [];

        public List<GetPaymentsQuery> PaymentQueries { get; } = [];

        public List<Guid> MutedOrderIds { get; } = [];

        public List<(Guid? BranchId, Guid? OrderId)> ExpiryScopes { get; } = [];

        public IReadOnlyList<FakeBill> AllBills => bills.Values.SelectMany(list => list).ToArray();

        public Guid SeedOpenBill(string cafeSlug, int tableNumber, DateTimeOffset openedAt)
        {
            var bill = new FakeBill
            {
                Id = Guid.NewGuid(),
                BranchId = branchIds[cafeSlug],
                TableNumber = tableNumber,
                Status = nameof(BillStatus.Open),
                PublicReference = Reference("BILL"),
                OpenedAt = openedAt,
            };
            bills[cafeSlug].Add(bill);
            return bill.Id;
        }

        public Task<TResponse> Send<TResponse>(
            IRequest<TResponse> request,
            CancellationToken cancellationToken = default)
        {
            object response = request switch
            {
                ListBranchesQuery => ListBranches(),
                GetTableQrSheetQuery query => GetTables(query),
                SubmitOrderCommand command => SubmitOrder(command),
                SubmitAssistedOrderCommand command => SubmitAssistedOrder(command),
                SubmitWifiOrderCommand command => SubmitWifiOrder(command),
                GetOrderFeedQuery query => GetFeed(query),
                AcceptOrderCommand command => AcceptOrder(command),
                RejectOrderCommand command => RejectOrder(command),
                ExpireStaleOrdersCommand command => ExpireOrders(command),
                GetBillsQuery query => GetBills(query),
                GetBillQuery query => GetBill(query),
                GetPaymentsQuery query => GetPayments(query),
                ConfirmCashPaymentCommand command => ConfirmCash(command),
                SubmitPaymentProofCommand command => SubmitProof(command),
                ConfirmPaymentCommand command => ConfirmPayment(command),
                RejectPaymentCommand command => RejectPayment(command),
                CloseBillCommand command => CloseBill(command),
                GetBillReceiptQuery query => GetReceipt(query),
                GetWifiPackagesQuery query => GetPackages(query),
                GetWifiQrQuery query => GetWifiQr(query),
                GetRefundRequestsQuery query => Page(
                    Array.Empty<RefundRequestListItem>(),
                    query.Page,
                    query.PageSize),
                GetGuestMutesQuery query => Page(
                    Array.Empty<CafeHub.Application.Guests.DTOs.GuestMuteListItem>(),
                    query.Page,
                    query.PageSize),
                MuteGuestDeviceCommand command => MuteGuest(command),
                ListPrintConnectorsQuery => Result.Success<
                    IReadOnlyList<CafeHub.Application.Printing.DTOs.PrintConnectorResponse>>([]),
                GetAttendanceHistoryQuery query => Page(
                    Array.Empty<AttendanceHistoryItem>(),
                    query.Page,
                    query.PageSize),
                ListStaffQuery query => Page(
                    Array.Empty<CafeHub.Application.Staff.DTOs.StaffResponse>(),
                    query.Page,
                    query.PageSize),
                _ => throw new NotSupportedException(
                    $"The history test double does not handle {request.GetType().Name}."),
            };

            return Task.FromResult((TResponse)response);
        }

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The history test double only handles typed requests.");

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
            where TRequest : IRequest =>
            throw new NotSupportedException("The history test double only handles requests with a response.");

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
            IStreamRequest<TResponse> request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The history test double does not stream.");

        public IAsyncEnumerable<object?> CreateStream(
            object request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The history test double does not stream.");

        private Result<OffsetPage<BranchResponse>> ListBranches()
        {
            var branch = new BranchResponse
            {
                Id = branchIds[CurrentCafeSlug],
                Name = SeedDemoData.Nagma.Branches[0].Name,
                LifecycleStatus = "Active",
                Address = null,
                ContactPhone = null,
                OpeningHoursSummary = null,
                CreatedAt = clock.GetUtcNow(),
                UpdatedAt = clock.GetUtcNow(),
                ConcurrencyToken = "1",
            };

            return Result.Success(OffsetPage<BranchResponse>.Create([branch], 1, 20, 1));
        }

        private Result<IReadOnlyList<TableQrData>> GetTables(GetTableQrSheetQuery query) =>
            Result.Success(tables[CurrentCafeSlug]);

        private Result<SubmitOrderResult> SubmitOrder(SubmitOrderCommand command)
        {
            var slug = CurrentCafeSlug;
            if (command.IdempotencyKey is { } key
                && idempotentOrders.TryGetValue($"{slug}:{key}", out var existingId))
            {
                var existing = orders[slug].First(order => order.Id == existingId);
                return Result.Success(ToResult(existing));
            }

            GuestNames.Add((slug, "normal", command.GuestDisplayName));
            var order = new FakeOrder
            {
                Id = Guid.NewGuid(),
                Number = nextOrderNumber++,
                DisplayName = command.GuestDisplayName,
                Status = nameof(OrderStatus.Pending),
                TableNumber = TableNumberForCode(slug, command.Code!),
                Total = command.Lines.Sum(line => line.ExpectedUnitPrice * line.Quantity),
                SubmittedAt = clock.GetUtcNow(),
            };
            orders[slug].Add(order);
            if (command.IdempotencyKey is { } idempotencyKey)
            {
                idempotentOrders[$"{slug}:{idempotencyKey}"] = order.Id;
            }

            return Result.Success(ToResult(order));
        }

        private Result<SubmitOrderResult> SubmitAssistedOrder(SubmitAssistedOrderCommand command)
        {
            var slug = CurrentCafeSlug;
            if (command.IdempotencyKey is { } key
                && idempotentOrders.TryGetValue($"{slug}:{key}", out var existingId))
            {
                var existing = orders[slug].First(order => order.Id == existingId);
                return Result.Success(ToResult(existing));
            }

            GuestNames.Add((slug, "assisted", command.GuestDisplayName));
            var order = new FakeOrder
            {
                Id = Guid.NewGuid(),
                Number = nextOrderNumber++,
                DisplayName = command.GuestDisplayName,
                Status = nameof(OrderStatus.Accepted),
                TableNumber = TableNumberForId(slug, command.TableId),
                Total = command.Lines.Sum(line => line.ExpectedUnitPrice * line.Quantity),
                SubmittedAt = clock.GetUtcNow(),
            };
            orders[slug].Add(order);

            if (command.IdempotencyKey is { } storedKey)
            {
                idempotentOrders[$"{slug}:{storedKey}"] = order.Id;
            }

            var bill = EnsureBill(slug, order.TableNumber);
            bill.Total += order.Total;

            return Result.Success(ToResult(order));
        }

        private Result<SubmitOrderResult> SubmitWifiOrder(SubmitWifiOrderCommand command)
        {
            var slug = CurrentCafeSlug;
            if (command.IdempotencyKey is { } key
                && idempotentOrders.TryGetValue($"{slug}:{key}", out var existingId))
            {
                var existing = orders[slug].First(order => order.Id == existingId);
                return Result.Success(ToResult(existing));
            }

            GuestNames.Add((slug, "wifi", command.GuestDisplayName));
            var order = new FakeOrder
            {
                Id = Guid.NewGuid(),
                Number = nextOrderNumber++,
                DisplayName = command.GuestDisplayName,
                Status = nameof(OrderStatus.Accepted),
                TableNumber = null,
                Total = 15m,
                SubmittedAt = clock.GetUtcNow(),
            };
            orders[slug].Add(order);

            if (command.IdempotencyKey is { } storedKey)
            {
                idempotentOrders[$"{slug}:{storedKey}"] = order.Id;
            }

            bills[slug].Add(new FakeBill
            {
                Id = Guid.NewGuid(),
                BranchId = branchIds[slug],
                TableNumber = null,
                Status = nameof(BillStatus.Open),
                PublicReference = Reference("BILL"),
                OpenedAt = clock.GetUtcNow(),
                Total = order.Total,
            });

            return Result.Success(ToResult(order));
        }

        private Result<OffsetPage<OrderFeedItem>> GetFeed(GetOrderFeedQuery query)
        {
            var items = orders[CurrentCafeSlug]
                .Select(order => new OrderFeedItem(
                    order.Id,
                    order.Number,
                    order.TableNumber,
                    nameof(OrderServiceType.DineIn),
                    order.Status,
                    order.DisplayName,
                    order.SubmittedAt,
                    order.SubmittedAt.AddMinutes(5),
                    order.SubmittedAt,
                    order.Total,
                    Array.Empty<OrderFeedItemLine>()))
                .ToArray();
            var page = items
                .Skip((query.Page - 1) * 100)
                .Take(101)
                .ToArray();

            return Result.Success(OffsetPage<OrderFeedItem>.Create(page, query.Page, 100, items.Length));
        }

        private Result<OrderDecisionResult> AcceptOrder(AcceptOrderCommand command)
        {
            var order = FindOrder(command.OrderId);
            if (order is null)
            {
                return Result.Failure<OrderDecisionResult>(
                    OrdersErrors.NotFound());
            }

            order.Status = nameof(OrderStatus.Accepted);
            var bill = EnsureBill(CurrentCafeSlug, order.TableNumber);
            bill.Total += order.Total;

            return Result.Success(new OrderDecisionResult(
                order.Id,
                order.Number,
                order.Status,
                clock.GetUtcNow()));
        }

        private Result<OrderDecisionResult> RejectOrder(RejectOrderCommand command)
        {
            var order = FindOrder(command.OrderId)!;
            order.Status = nameof(OrderStatus.Rejected);

            return Result.Success(new OrderDecisionResult(
                order.Id,
                order.Number,
                order.Status,
                clock.GetUtcNow()));
        }

        private Result<IReadOnlyList<Guid>> ExpireOrders(ExpireStaleOrdersCommand command)
        {
            ExpiryScopes.Add((command.BranchId, command.OrderId));

            var expired = new List<Guid>();
            if (command.OrderId is { } orderId
                && FindOrder(orderId) is { Status: nameof(OrderStatus.Pending) } order)
            {
                order.Status = nameof(OrderStatus.Expired);
                expired.Add(order.Id);
            }

            return Result.Success<IReadOnlyList<Guid>>(expired);
        }

        private Result<OffsetPage<BillListItem>> GetBills(GetBillsQuery query)
        {
            var items = bills[CurrentCafeSlug]
                .Where(bill => query.TableId is null || bill.TableNumber == TableNumber(query.TableId.Value))
                .Where(bill => query.Status is null || bill.Status == query.Status.ToString())
                .Select(bill => new BillListItem(
                    bill.Id,
                    bill.BranchId,
                    null,
                    bill.TableNumber,
                    bill.Status,
                    bill.PublicReference,
                    bill.OpenedAt,
                    bill.ClosedAt,
                    bill.Total,
                    bill.Paid,
                    bill.Total - bill.Paid))
                .ToArray();

            return Result.Success(OffsetPage<BillListItem>.Create(items, 1, 50, items.Length));
        }

        private Result<BillDetail> GetBill(GetBillQuery query)
        {
            var bill = bills[CurrentCafeSlug].First(item => item.Id == query.BillId);

            return Result.Success(ToDetail(bill));
        }

        private Result<OffsetPage<PaymentListItem>> GetPayments(GetPaymentsQuery query)
        {
            PaymentQueries.Add(query);
            var items = payments.Values
                .Where(payment => payment.BillId == query.BillId)
                .Select(payment => new PaymentListItem(
                    payment.Id,
                    payment.BillId,
                    payment.Method,
                    payment.Status,
                    payment.Amount,
                    payment.ClaimedAmount,
                    null,
                    clock.GetUtcNow(),
                    payment.Status == nameof(PaymentStatus.Confirmed) ? clock.GetUtcNow() : null))
                .ToArray();

            return Result.Success(OffsetPage<PaymentListItem>.Create(items, 1, 100, items.Length));
        }

        private Result<CafeHub.Application.Guests.DTOs.GuestMuteResult> MuteGuest(
            MuteGuestDeviceCommand command)
        {
            MutedOrderIds.Add(command.OrderId);
            var now = clock.GetUtcNow();

            return Result.Success(new CafeHub.Application.Guests.DTOs.GuestMuteResult(
                Guid.NewGuid(),
                command.OrderId,
                1,
                command.Reason,
                now,
                now.AddHours(command.ExpiryHours ?? GuestMute.DefaultExpiryHours),
                null,
                Guid.NewGuid()));
        }

        private Result<ConfirmCashPaymentResult> ConfirmCash(ConfirmCashPaymentCommand command)
        {
            var bill = bills[CurrentCafeSlug].First(item => item.Id == command.BillId);
            var payment = new FakePayment
            {
                Id = Guid.NewGuid(),
                BillId = bill.Id,
                Method = nameof(PaymentMethod.Cash),
                Status = nameof(PaymentStatus.Confirmed),
                Amount = command.Amount,
            };
            payments[payment.Id] = payment;
            bill.Paid += payment.Amount;

            return Result.Success(new ConfirmCashPaymentResult(
                payment.Id,
                payment.Amount,
                payment.Method,
                payment.Status,
                null,
                bill.Paid,
                bill.Total - bill.Paid,
                clock.GetUtcNow()));
        }

        private Result<SubmitPaymentProofResult> SubmitProof(SubmitPaymentProofCommand command)
        {
            var bill = bills[CurrentCafeSlug].First(item => item.Id == BillForReference(command.BillReference!));
            if (command.IdempotencyKey is { } key
                && idempotentProofs.TryGetValue($"{CurrentCafeSlug}:{key}", out var id))
            {
                var existing = payments[id];
                return Result.Success(new SubmitPaymentProofResult(
                    existing.Id,
                    existing.Status,
                    existing.ClaimedAmount!.Value));
            }

            var payment = new FakePayment
            {
                Id = Guid.NewGuid(),
                BillId = bill.Id,
                Method = nameof(PaymentMethod.Online),
                Status = nameof(PaymentStatus.PendingReview),
                Amount = 0m,
                ClaimedAmount = command.ClaimedAmount,
            };
            payments[payment.Id] = payment;
            if (command.IdempotencyKey is { } idempotencyKey)
            {
                idempotentProofs[$"{CurrentCafeSlug}:{idempotencyKey}"] = payment.Id;
            }

            return Result.Success(new SubmitPaymentProofResult(
                payment.Id,
                payment.Status,
                command.ClaimedAmount));
        }

        private Result<ConfirmPaymentResult> ConfirmPayment(ConfirmPaymentCommand command)
        {
            var payment = payments[command.PaymentId];
            if (payment.Status == nameof(PaymentStatus.PendingReview))
            {
                payment.Status = nameof(PaymentStatus.Confirmed);
                payment.Amount = command.Amount ?? payment.ClaimedAmount ?? 0m;
                var bill = bills[CurrentCafeSlug].First(item => item.Id == payment.BillId);
                bill.Paid += payment.Amount;
            }

            var confirmedBill = bills[CurrentCafeSlug].First(item => item.Id == payment.BillId);

            return Result.Success(new ConfirmPaymentResult(
                payment.Id,
                payment.Status,
                payment.Amount,
                payment.ClaimedAmount ?? 0m,
                confirmedBill.Paid,
                confirmedBill.Total - confirmedBill.Paid,
                clock.GetUtcNow()));
        }

        private Result<RejectPaymentResult> RejectPayment(RejectPaymentCommand command)
        {
            var payment = payments[command.PaymentId];
            payment.Status = nameof(PaymentStatus.Rejected);
            var bill = bills[CurrentCafeSlug].First(item => item.Id == payment.BillId);

            return Result.Success(new RejectPaymentResult(
                payment.Id,
                payment.Status,
                bill.Paid,
                bill.Total - bill.Paid));
        }

        private Result<BillDetail> CloseBill(CloseBillCommand command)
        {
            CloseBillCommands.Add(command);
            var bill = bills[CurrentCafeSlug].First(item => item.Id == command.BillId);
            if (bill.Status == nameof(BillStatus.Open))
            {
                bill.Status = nameof(BillStatus.Closed);
                bill.ClosedAt = clock.GetUtcNow();
                receipts[bill.Id] = true;
            }

            return Result.Success(ToDetail(bill));
        }

        private Result<ReceiptDetail> GetReceipt(GetBillReceiptQuery query)
        {
            if (!receipts.ContainsKey(query.BillId))
            {
                return Result.Failure<ReceiptDetail>(BillingErrors.NotFound());
            }

            var bill = bills[CurrentCafeSlug].First(item => item.Id == query.BillId);

            return Result.Success(new ReceiptDetail(
                $"R-{bill.Id:N}",
                bill.ClosedAt ?? clock.GetUtcNow(),
                bill.Total,
                bill.Paid,
                bill.Total - bill.Paid,
                Array.Empty<ReceiptLineGroup>(),
                Array.Empty<ReceiptPaymentView>()));
        }

        private Result<OffsetPage<WifiPackageListItem>> GetPackages(GetWifiPackagesQuery query)
        {
            var packages = new[]
            {
                new WifiPackageListItem(
                    Guid.NewGuid(),
                    "30 Minutes",
                    30,
                    null,
                    nameof(WifiDataMode.Unlimited),
                    null,
                    15m,
                    1,
                    nameof(WifiPackageStatus.Active)),
            };

            return Result.Success(OffsetPage<WifiPackageListItem>.Create(packages, 1, 20, 1));
        }

        private Result<WifiQrData> GetWifiQr(GetWifiQrQuery query) =>
            Result.Success(new WifiQrData(query.BranchId, wifiCodes[CurrentCafeSlug]));

        private FakeBill EnsureBill(string slug, int? tableNumber)
        {
            var bill = bills[slug].FirstOrDefault(
                item => item.TableNumber == tableNumber && item.Status == nameof(BillStatus.Open));
            if (bill is not null)
            {
                return bill;
            }

            bill = new FakeBill
            {
                Id = Guid.NewGuid(),
                BranchId = branchIds[slug],
                TableNumber = tableNumber,
                Status = nameof(BillStatus.Open),
                PublicReference = Reference("BILL"),
                OpenedAt = clock.GetUtcNow(),
            };
            bills[slug].Add(bill);
            return bill;
        }

        private FakeOrder? FindOrder(Guid id) =>
            orders[CurrentCafeSlug].FirstOrDefault(order => order.Id == id);

        private Guid BillForReference(string reference) =>
            bills[CurrentCafeSlug].First(bill => bill.PublicReference == reference).Id;

        private int TableNumber(Guid tableId) =>
            tables[CurrentCafeSlug].First(table => table.TableId == tableId).Number;

        private int TableNumberForCode(string slug, string code) =>
            tables[slug].First(table => table.Code == code).Number;

        private int TableNumberForId(string slug, Guid tableId) =>
            tables[slug].First(table => table.TableId == tableId).Number;

        private static SubmitOrderResult ToResult(FakeOrder order) =>
            new(order.Number, order.PublicReference, order.Status, order.Total, order.SubmittedAt.AddMinutes(5));

        private static BillDetail ToDetail(FakeBill bill) =>
            new(
                bill.Id,
                bill.BranchId,
                null,
                bill.Status,
                bill.PublicReference,
                bill.OpenedAt,
                bill.ClosedAt,
                null,
                bill.Total,
                bill.Paid,
                bill.Total - bill.Paid,
                null,
                Array.Empty<BillGuestGroup>());

        private static string Reference(string prefix) =>
            $"{prefix}-{Guid.NewGuid():N}"[..22];

        private static Result<OffsetPage<T>> Page<T>(IReadOnlyList<T> items, int page, int? pageSize)
        {
            var size = pageSize ?? 20;

            return Result.Success(OffsetPage<T>.Create(items, page, size, items.Count));
        }

        public sealed class FakeOrder
        {
            public required Guid Id { get; init; }
            public required int Number { get; init; }
            public required string DisplayName { get; init; }
            public required string Status { get; set; }
            public required int? TableNumber { get; init; }
            public required decimal Total { get; init; }
            public required DateTimeOffset SubmittedAt { get; init; }
            public string PublicReference => $"ORD-{Number:0000}";
        }

        public sealed class FakeBill
        {
            public required Guid Id { get; init; }
            public required Guid BranchId { get; init; }
            public required int? TableNumber { get; init; }
            public required string Status { get; set; }
            public required string PublicReference { get; init; }
            public required DateTimeOffset OpenedAt { get; init; }
            public decimal Total { get; set; }
            public decimal Paid { get; set; }
            public DateTimeOffset? ClosedAt { get; set; }
        }

        private sealed class FakePayment
        {
            public required Guid Id { get; init; }
            public required Guid BillId { get; init; }
            public required string Method { get; init; }
            public required string Status { get; set; }
            public decimal Amount { get; set; }
            public decimal? ClaimedAmount { get; init; }
        }
    }

    public sealed class FakeHistorySessionFactory(FakeHistorySender sender) : ISeedCafeSessionFactory
    {
        public Task<Result<ISeedCafeSession>> OpenAsync(
            string slug,
            string ownerEmail,
            CancellationToken cancellationToken)
        {
            sender.CurrentCafeSlug = slug;

            return Task.FromResult(Result.Success<ISeedCafeSession>(
                new FakeSession(Guid.NewGuid(), slug, sender)));
        }

        private sealed class FakeSession(Guid tenantId, string slug, ISender sender) : ISeedCafeSession
        {
            public Guid TenantId { get; } = tenantId;

            public string Slug { get; } = slug;

            public Guid OwnerUserId { get; } = Guid.NewGuid();

            public ISender Sender { get; } = sender;

            public IDisposable BeginOwnerScope() => new SeedNoopScope();

            public Task BeginTransactionAsync(CancellationToken cancellationToken) => Task.CompletedTask;

            public Task CommitAsync(CancellationToken cancellationToken) => Task.CompletedTask;

            public Task RollbackAsync(CancellationToken cancellationToken) => Task.CompletedTask;

            public Task<Result<ISeedActingSession>> ActAsAsync(
                string email,
                CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success<ISeedActingSession>(new ActingSession(Sender)));

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;

            private sealed class ActingSession(ISender sender) : ISeedActingSession
            {
                public ISender Sender { get; } = sender;

                public IDisposable BeginActingScope() => new SeedNoopScope();
            }
        }
    }
}
