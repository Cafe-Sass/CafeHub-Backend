using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Attendance.Commands;
using CafeHub.Application.Attendance.DTOs;
using CafeHub.Application.Attendance.Queries;
using CafeHub.Application.Billing.Commands;
using CafeHub.Application.Billing.DTOs;
using CafeHub.Application.Billing.Queries;
using CafeHub.Application.Branches.Commands;
using CafeHub.Application.Branches.DTOs;
using CafeHub.Application.Branches.Queries;
using CafeHub.Application.Identity;
using CafeHub.Application.Onboarding;
using CafeHub.Application.Onboarding.Commands;
using CafeHub.Application.Onboarding.Contracts;
using CafeHub.Application.Onboarding.DTOs;
using CafeHub.Application.Onboarding.PaymentGateway;
using CafeHub.Application.Pagination;
using CafeHub.Application.Plans.Commands;
using CafeHub.Application.Plans.DTOs;
using CafeHub.Application.Plans.Queries;
using CafeHub.Application.Printing.Commands;
using CafeHub.Application.Printing.DTOs;
using CafeHub.Application.Printing.Queries;
using CafeHub.Application.Roles;
using CafeHub.Application.Seeding;
using CafeHub.Application.Staff.Commands;
using CafeHub.Application.Staff.DTOs;
using CafeHub.Application.Staff.Queries;
using CafeHub.Application.Stations.Commands;
using CafeHub.Application.Stations.DTOs;
using CafeHub.Application.Stations.Queries;
using CafeHub.Application.Tables.Commands;
using CafeHub.Application.Tables.DTOs;
using CafeHub.Application.Tables.Queries;
using CafeHub.Application.Wifi.Commands;
using CafeHub.Application.Wifi.DTOs;
using CafeHub.Application.Wifi.Queries;
using CafeHub.Domain.Onboarding;
using CafeHub.Domain.Subscriptions;
using CafeHub.Domain.Tenants;
using MediatR;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class FakeSeedSender : ISender
    {
        private static readonly DateTimeOffset Now = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

        private readonly List<FakePlan> plans = [];
        private readonly Dictionary<string, List<FakeBranch>> branches = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<TenantRoleResponse>> roles = new(StringComparer.Ordinal);
        private readonly List<StaffResponse> staff = [];
        private readonly List<StationResponse> stations = [];
        private readonly List<FakeTable> tables = [];
        private readonly List<FakePrinter> printers = [];
        private readonly List<FakeRoute> routes = [];
        private readonly List<FakeConnector> connectors = [];
        private readonly List<WifiNetworkResponse> networks = [];
        private readonly List<FakePackage> packages = [];
        private readonly List<AttendanceDeviceResponse> devices = [];
        private readonly Dictionary<Guid, HashSet<string>> vouchersByPackage = [];
        private readonly Dictionary<Guid, string> wifiQrCodes = [];

        private readonly Dictionary<string, FakePaymentState> payments = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> wifiPolicies = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> attendanceModes = new(StringComparer.Ordinal);
        private int connectorCount;

        public string CurrentCafeSlug { get; set; } = string.Empty;

        public FakeSeedSender(FakeOnboardingStore onboarding)
        {
            Onboarding = onboarding;
        }

        public FakeOnboardingStore Onboarding { get; }

        public int BranchCreations => branches.Values.Sum(list => list.Count);

        public int RoleCreations => roles.Values.Sum(list => list.Count);

        public int StaffCreations => staff.Count;

        public int StationCreations => stations.Count;

        public int TableCreations => tables.Count;

        public int PackageCreations => packages.Count;

        public int VoucherCreations => vouchersByPackage.Values.Sum(set => set.Count);

        public int PrinterCreations => printers.Count;

        public int RouteCreations => routes.Count;

        public int ConnectorCreations => connectors.Count;

        public int DeviceCreations => devices.Count;

        public int ReplaceRoleCalls { get; private set; }

        public int ReplacePermissionCalls { get; private set; }

        public int RegisterCalls { get; private set; }

        public int PayCalls { get; private set; }

        public int ApproveCalls { get; private set; }

        public int RejectCalls { get; private set; }

        public Task<TResponse> Send<TResponse>(
            IRequest<TResponse> request,
            CancellationToken cancellationToken = default)
        {
            object response = request switch
            {
                ListPlansQuery query => Page(plans.Select(ToResponse), query.Page, query.PageSize),
                CreatePlanCommand command => CreatePlan(command),
                CreatePlanVersionCommand command => CreatePlanVersion(command),
                RegisterOwnerCommand command => RegisterOwner(command),
                PayOnboardingRequestCommand command => Pay(command),
                ApproveOnboardingRequestCommand command => Approve(command),
                RejectOnboardingRequestCommand command => Reject(command),
                ListBranchesQuery query => Page(CurrentBranches().Select(ToResponse), query.Page, query.PageSize),
                CreateBranchCommand command => CreateBranch(command),
                ListTenantRoles => Result.Success<IReadOnlyList<TenantRoleResponse>>(CurrentRoles().ToArray()),
                CreateTenantRole command => CreateRole(command),
                ListStaffQuery query => Page(staff, query.Page, query.PageSize),
                CreateStaffCommand command => CreateStaff(command),
                ReplaceStaffRoles => ReplaceRoles(),
                ReplaceStaffPermissions => ReplacePermissions(),
                ListStationsQuery query => Page(
                    stations.Where(item => item.BranchId == query.BranchId),
                    query.Page,
                    query.PageSize),
                CreateStationCommand command => CreateStation(command),
                ListTablesQuery query => Page(
                    tables
                        .Where(item => item.BranchId == query.BranchId)
                        .OrderBy(item => item.Number)
                        .Select(item => ToResponse(item)),
                    query.Page,
                    query.PageSize),
                AddTablesBulkCommand command => AddTables(command),
                GetTableQrSheetQuery query => GetQrSheet(query),
                GetPaymentSettingsQuery => Result.Success(ToPaymentResponse()),
                UpdatePaymentSettingsCommand command => UpdatePayment(command),
                GetWifiSettingsQuery => Result.Success(ToWifiResponse()),
                UpdateWifiSettingsCommand command => UpdateWifi(command),
                SetBranchWifiNetworkCommand command => SetNetwork(command),
                GetWifiPackagesQuery query => Page(
                    packages.Select(ToListItem),
                    query.Page,
                    query.PageSize),
                CreateWifiPackageCommand command => CreatePackage(command),
                GetWifiVoucherSummaryQuery query => GetVoucherSummary(query),
                ImportWifiVouchersCommand command => ImportVouchers(command),
                GetWifiQrQuery query => GetWifiQr(query),
                ListPrintersQuery query => Result.Success<IReadOnlyList<PrinterResponse>>(
                    printers
                        .Where(item => query.BranchId is null || item.BranchId == query.BranchId)
                        .Select(ToResponse)
                        .ToArray()),
                RegisterPrinterCommand command => RegisterPrinter(command),
                ListPrintRoutesQuery query => Result.Success<IReadOnlyList<PrintRouteResponse>>(
                    routes
                        .Where(item => query.BranchId is null || item.BranchId == query.BranchId)
                        .Select(ToResponse)
                        .ToArray()),
                SetPrintRouteCommand command => SetRoute(command),
                ListPrintConnectorsQuery query => Result.Success<IReadOnlyList<PrintConnectorResponse>>(
                    connectors
                        .Where(item => query.BranchId is null || item.BranchId == query.BranchId)
                        .Select(ToResponse)
                        .ToArray()),
                CreatePrintConnectorCommand command => CreateConnector(command),
                GetAttendanceSettingsQuery => Result.Success(
                    new AttendanceSettingsResponse(CurrentAttendanceMode(), "1")),
                UpdateAttendanceSettingsCommand command => UpdateAttendance(command),
                GetAttendanceDevicesQuery query => Result.Success<IReadOnlyList<AttendanceDeviceResponse>>(
                    devices.Where(item => item.BranchId == query.BranchId).ToArray()),
                CreateAttendanceDeviceCommand command => CreateDevice(command),
                _ => throw new NotSupportedException(
                    $"The seed test double does not handle {request.GetType().Name}."),
            };

            return Task.FromResult((TResponse)response);
        }

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The seed test double only handles typed requests.");

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
            where TRequest : IRequest =>
            throw new NotSupportedException("The seed test double only handles requests with a response.");

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
            IStreamRequest<TResponse> request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The seed test double does not stream.");

        public IAsyncEnumerable<object?> CreateStream(
            object request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The seed test double does not stream.");

        private static Result<OffsetPage<T>> Page<T>(IEnumerable<T> items, int page, int? pageSize)
        {
            var list = items.ToArray();
            var size = pageSize ?? 20;

            return Result.Success(OffsetPage<T>.Create(list, page, size, list.Length));
        }

        private Result<PlanResponse> CreatePlan(CreatePlanCommand command)
        {
            var plan = new FakePlan(Guid.NewGuid(), command.Key, command.Name);
            plans.Add(plan);

            return Result.Success(ToResponse(plan));
        }

        private Result<PlanResponse> CreatePlanVersion(CreatePlanVersionCommand command)
        {
            var plan = plans.First(item => item.Id == command.PlanId);
            plan.Versions.Add(new FakePlanVersion(
                Guid.NewGuid(),
                plan.Versions.Count + 1,
                command.Price,
                command.Currency,
                command.Period,
                command.Entitlements));

            return Result.Success(ToResponse(plan));
        }

        private Result<OwnerRegistrationResponse> RegisterOwner(RegisterOwnerCommand command)
        {
            RegisterCalls++;
            var request = OnboardingRequest.CreateForPublicRegistration(
                Guid.NewGuid(),
                command.PlanVersionId,
                command.OwnerEmail,
                command.OwnerFullName,
                command.OwnerPhone,
                command.CafeName,
                "seed-password-hash",
                command.Slug,
                Now);
            Onboarding.Requests.Add(request);

            return Result.Success(new OwnerRegistrationResponse(
                request.Id,
                request.PlanVersionId,
                request.Status,
                false));
        }

        private Result<PaymentOutcomeResponse> Pay(PayOnboardingRequestCommand command)
        {
            PayCalls++;
            var request = Onboarding.Requests.First(item => item.Id == command.RequestId);
            request.TransitionTo(OnboardingRequestStatus.PaidAwaitingReview, Now);

            return Result.Success(new PaymentOutcomeResponse(
                request.Id,
                request.Status,
                PlatformPaymentTransactionStatus.Succeeded));
        }

        private Result<ApprovalResponse> Approve(ApproveOnboardingRequestCommand command)
        {
            ApproveCalls++;
            var request = Onboarding.Requests.First(item => item.Id == command.RequestId);
            if (request.Status != OnboardingRequestStatus.Approved)
            {
                request.Approve(Guid.NewGuid(), Now);
            }

            return Result.Success(new ApprovalResponse(request.Id, Guid.NewGuid(), request.Status.ToString()));
        }

        private Result<RejectionResponse> Reject(RejectOnboardingRequestCommand command)
        {
            RejectCalls++;
            var request = Onboarding.Requests.First(item => item.Id == command.RequestId);
            if (request.Status != OnboardingRequestStatus.Rejected)
            {
                request.Reject(Guid.NewGuid(), Now, command.Reason);
            }

            return Result.Success(new RejectionResponse(request.Id, request.Status.ToString()));
        }

        private Result<BranchResponse> CreateBranch(CreateBranchCommand command)
        {
            var branch = new FakeBranch(Guid.NewGuid(), command.Name);
            CurrentBranches().Add(branch);

            return Result.Success(ToResponse(branch));
        }

        private Result<TenantRoleResponse> CreateRole(CreateTenantRole command)
        {
            var role = new TenantRoleResponse(
                Guid.NewGuid(),
                command.Name!,
                command.PermissionCodes!.ToArray(),
                "1");
            CurrentRoles().Add(role);

            return Result.Success(role);
        }

        private Result<StaffResponse> CreateStaff(CreateStaffCommand command)
        {
            var branch = CurrentBranches().First(item => item.Id == command.BranchId);
            var member = new StaffResponse
            {
                Id = Guid.NewGuid(),
                FullName = command.FullName,
                Email = command.Email.ToLowerInvariant(),
                PhoneNumber = command.PhoneNumber,
                BranchId = branch.Id,
                BranchName = branch.Name,
                IsActive = true,
                CreatedAt = Now,
                UpdatedAt = Now,
                ConcurrencyToken = "1",
            };
            staff.Add(member);

            return Result.Success(member);
        }

        private List<FakeBranch> CurrentBranches()
        {
            if (!branches.TryGetValue(CurrentCafeSlug, out var list))
            {
                list = [];
                branches[CurrentCafeSlug] = list;
            }

            return list;
        }

        private List<TenantRoleResponse> CurrentRoles()
        {
            if (!roles.TryGetValue(CurrentCafeSlug, out var list))
            {
                list = [];
                roles[CurrentCafeSlug] = list;
            }

            return list;
        }

        private Result ReplaceRoles()
        {
            ReplaceRoleCalls++;

            return Result.Success();
        }

        private Result ReplacePermissions()
        {
            ReplacePermissionCalls++;

            return Result.Success();
        }

        private Result<StationResponse> CreateStation(CreateStationCommand command)
        {
            var station = new StationResponse
            {
                Id = Guid.NewGuid(),
                BranchId = command.BranchId,
                Name = command.Name,
                Status = "Active",
                SortOrder = command.SortOrder,
                CreatedAt = Now,
                UpdatedAt = Now,
                ConcurrencyToken = "1",
            };
            stations.Add(station);

            return Result.Success(station);
        }

        private Result<TableBulkResult> AddTables(AddTablesBulkCommand command)
        {
            var from = tables
                .Where(item => item.BranchId == command.BranchId)
                .Select(item => item.Number)
                .DefaultIfEmpty(0)
                .Max() + 1;

            for (var number = from; number < from + command.Count; number++)
            {
                tables.Add(new FakeTable(
                    Guid.NewGuid(),
                    command.BranchId,
                    number,
                    $"qr-{command.BranchId:N}-{number}"));
            }

            return Result.Success(new TableBulkResult(command.Count, from, from + command.Count - 1));
        }

        private Result<IReadOnlyList<TableQrData>> GetQrSheet(GetTableQrSheetQuery query)
        {
            IReadOnlyList<TableQrData> result = tables
                .Where(item => item.BranchId == query.BranchId)
                .OrderBy(item => item.Number)
                .Select(item => new TableQrData(
                    item.Id,
                    item.Number,
                    null,
                    item.Code,
                    1))
                .ToArray();

            return Result.Success(result);
        }

        private PaymentSettingsResponse ToPaymentResponse()
        {
            var payment = payments.GetValueOrDefault(CurrentCafeSlug)
                ?? new FakePaymentState(false, "Cash", null, null, null);

            return new(
                payment.Online,
                payment.Label,
                payment.Link,
                payment.Address,
                payment.DisplayName,
                "1");
        }

        private Result<PaymentSettingsResponse> UpdatePayment(UpdatePaymentSettingsCommand command)
        {
            payments[CurrentCafeSlug] = new FakePaymentState(
                command.OnlineEnabled,
                command.MethodLabel!,
                command.PaymentLink,
                command.PaymentAddress,
                command.DisplayName);

            return Result.Success(ToPaymentResponse());
        }

        private WifiSettingsResponse ToWifiResponse() =>
            new(
                Enum.Parse<WifiPolicy>(
                    wifiPolicies.GetValueOrDefault(CurrentCafeSlug) ?? "Free"),
                "1",
                networks.ToArray());

        private Result<WifiSettingsResponse> UpdateWifi(UpdateWifiSettingsCommand command)
        {
            wifiPolicies[CurrentCafeSlug] = command.Policy.ToString();

            return Result.Success(ToWifiResponse());
        }

        private Result<WifiNetworkResponse?> SetNetwork(SetBranchWifiNetworkCommand command)
        {
            networks.RemoveAll(item => item.BranchId == command.BranchId);
            var network = new WifiNetworkResponse(
                command.BranchId,
                command.Ssid!,
                command.Security!.Value.ToString(),
                command.Password);
            networks.Add(network);

            return Result.Success<WifiNetworkResponse?>(network);
        }

        private Result<WifiPackageResponse> CreatePackage(CreateWifiPackageCommand command)
        {
            var package = new FakePackage(
                Guid.NewGuid(),
                command.Name!,
                command.DurationMinutes,
                command.DataMode,
                command.QuotaMb,
                command.Price,
                command.SortOrder);
            packages.Add(package);

            return Result.Success(new WifiPackageResponse(
                package.Id,
                package.Name,
                package.DurationMinutes,
                null,
                package.DataMode.ToString(),
                package.QuotaMb,
                package.Price,
                package.SortOrder,
                "Active",
                "1"));
        }

        private Result<WifiVoucherSummary> GetVoucherSummary(GetWifiVoucherSummaryQuery query)
        {
            var codes = vouchersByPackage.TryGetValue(query.PackageId, out var set)
                ? set.Count
                : 0;

            return Result.Success(new WifiVoucherSummary(codes, 0, 0, codes));
        }

        private Result<WifiVoucherImportResult> ImportVouchers(ImportWifiVouchersCommand command)
        {
            if (!vouchersByPackage.TryGetValue(command.PackageId, out var codes))
            {
                codes = new HashSet<string>(StringComparer.Ordinal);
                vouchersByPackage[command.PackageId] = codes;
            }

            var added = 0;
            var duplicate = 0;

            foreach (var code in command.Codes!)
            {
                if (codes.Add(code!))
                {
                    added++;
                }
                else
                {
                    duplicate++;
                }
            }

            return Result.Success(new WifiVoucherImportResult(added, duplicate, 0));
        }

        private Result<WifiQrData> GetWifiQr(GetWifiQrQuery query)
        {
            if (!wifiQrCodes.TryGetValue(query.BranchId, out var code))
            {
                code = $"wifi-{query.BranchId:N}";
                wifiQrCodes[query.BranchId] = code;
            }

            return Result.Success(new WifiQrData(query.BranchId, code));
        }

        private Result<PrinterResponse> RegisterPrinter(RegisterPrinterCommand command)
        {
            var printer = new FakePrinter(
                Guid.NewGuid(),
                command.BranchId,
                command.StationId,
                command.Name!);
            printers.Add(printer);

            return Result.Success(ToResponse(printer));
        }

        private Result<PrintRouteResponse> SetRoute(SetPrintRouteCommand command)
        {
            var route = new FakeRoute(
                Guid.NewGuid(),
                command.BranchId,
                command.StationId,
                command.DocumentType,
                command.PrinterId);
            routes.Add(route);

            return Result.Success(ToResponse(route));
        }

        private Result<PrintConnectorCreatedResponse> CreateConnector(CreatePrintConnectorCommand command)
        {
            connectorCount++;
            var key = $"connector-key-{connectorCount}";
            var connector = new FakeConnector(Guid.NewGuid(), command.BranchId, command.Name!, key);
            connectors.Add(connector);

            return Result.Success(new PrintConnectorCreatedResponse(
                connector.Id,
                connector.BranchId,
                connector.Name,
                "Active",
                Now,
                key));
        }

        private string CurrentAttendanceMode() =>
            attendanceModes.GetValueOrDefault(CurrentCafeSlug) ?? "Off";

        private Result<AttendanceSettingsResponse> UpdateAttendance(UpdateAttendanceSettingsCommand command)
        {
            attendanceModes[CurrentCafeSlug] = command.Mode.ToString();

            return Result.Success(new AttendanceSettingsResponse(CurrentAttendanceMode(), "1"));
        }

        private Result<AttendanceDeviceCreatedResponse> CreateDevice(CreateAttendanceDeviceCommand command)
        {
            var device = new AttendanceDeviceResponse(
                Guid.NewGuid(),
                command.BranchId,
                command.Name!,
                "Active",
                null,
                Now);
            devices.Add(device);

            return Result.Success(new AttendanceDeviceCreatedResponse(
                device.Id,
                device.BranchId,
                device.Name,
                device.Status,
                device.CreatedAt,
                $"device-key-{devices.Count}"));
        }

        private static PlanResponse ToResponse(FakePlan plan) =>
            new()
            {
                Id = plan.Id,
                Key = plan.Key,
                Name = plan.Name,
                IsSelectable = true,
                Versions = plan.Versions.Select(version => new PlanVersionResponse
                {
                    PlanVersionId = version.Id,
                    Number = version.Number,
                    Price = version.Price,
                    Currency = version.Currency,
                    Period = version.Period,
                    Entitlements = version.Entitlements
                        .Select(item => new PlanEntitlementResponse { Key = item.Key, Value = item.Value })
                        .ToArray(),
                    CreatedAt = Now,
                    UpdatedAt = Now,
                }).ToArray(),
                CreatedAt = Now,
                UpdatedAt = Now,
            };

        private static BranchResponse ToResponse(FakeBranch branch) =>
            new()
            {
                Id = branch.Id,
                Name = branch.Name,
                LifecycleStatus = "Active",
                Address = "Demo address",
                ContactPhone = null,
                OpeningHoursSummary = "09:00-23:00",
                CreatedAt = Now,
                UpdatedAt = Now,
                ConcurrencyToken = "1",
            };

        private static TableResponse ToResponse(FakeTable table) =>
            new()
            {
                Id = table.Id,
                BranchId = table.BranchId,
                Number = table.Number,
                Label = null,
                Status = "Active",
                QrCode = table.Code,
                CreatedAt = Now,
                UpdatedAt = Now,
                ConcurrencyToken = "1",
            };

        private static WifiPackageListItem ToListItem(FakePackage package) =>
            new(
                package.Id,
                package.Name,
                package.DurationMinutes,
                null,
                package.DataMode.ToString(),
                package.QuotaMb,
                package.Price,
                package.SortOrder,
                "Active");

        private static PrinterResponse ToResponse(FakePrinter printer) =>
            new(
                printer.Id,
                printer.BranchId,
                printer.StationId,
                printer.Name,
                "Escpos80mm",
                "Network",
                "Active",
                "1");

        private static PrintRouteResponse ToResponse(FakeRoute route) =>
            new(
                route.Id,
                route.BranchId,
                route.StationId,
                route.DocumentType.ToString(),
                route.PrinterId);

        private static PrintConnectorResponse ToResponse(FakeConnector connector) =>
            new(
                connector.Id,
                connector.BranchId,
                connector.Name,
                "Active",
                null,
                Now);

        private sealed class FakePlan(Guid id, string key, string name)
        {
            public Guid Id { get; } = id;

            public string Key { get; } = key;

            public string Name { get; } = name;

            public List<FakePlanVersion> Versions { get; } = [];
        }

        private sealed record FakePlanVersion(
            Guid Id,
            int Number,
            decimal Price,
            string Currency,
            string Period,
            IReadOnlyList<PlanEntitlementRequest> Entitlements);

        private sealed record FakeBranch(Guid Id, string Name);

        private sealed record FakeTable(Guid Id, Guid BranchId, int Number, string Code);

        private sealed record FakePrinter(Guid Id, Guid BranchId, Guid? StationId, string Name);

        private sealed record FakeRoute(
            Guid Id,
            Guid BranchId,
            Guid? StationId,
            PrintDocumentType DocumentType,
            Guid PrinterId);

        private sealed record FakeConnector(Guid Id, Guid BranchId, string Name, string Key);

        private sealed record FakePackage(
            Guid Id,
            string Name,
            int DurationMinutes,
            WifiDataMode DataMode,
            int? QuotaMb,
            decimal Price,
            int SortOrder);

        private sealed record FakePaymentState(
            bool Online,
            string Label,
            string? Link,
            string? Address,
            string? DisplayName);
    }

    public sealed class FakeOnboardingStore : IOnboardingRequestStore
    {
        public List<OnboardingRequest> Requests { get; } = [];

        public Task<OnboardingRequest?> FindPublicByEmailAsync(
            string emailLower,
            CancellationToken cancellationToken) =>
            Task.FromResult(Requests.FirstOrDefault(
                request => request.OwnerEmail == emailLower));

        public Task<OnboardingRequest?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Requests.FirstOrDefault(request => request.Id == id));

        public Task AddAsync(OnboardingRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);

            return Task.CompletedTask;
        }

        public Task UpdateAsync(OnboardingRequest request, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<CafeHub.Application.Onboarding.Contracts.OnboardingRequestListPage> ListForReviewAsync(
            CafeHub.Application.Onboarding.Contracts.OnboardingRequestListRequest request,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException("The seed test double does not list review requests.");
    }

    public sealed class FakeCafeSessionFactory(FakeSeedSender sender) : ISeedCafeSessionFactory
    {
        public List<string> OpenedSlugs { get; } = [];

        public List<string> CommittedSlugs { get; } = [];

        public List<string> RolledBackSlugs { get; } = [];

        public Task<Result<ISeedCafeSession>> OpenAsync(
            string slug,
            string ownerEmail,
            CancellationToken cancellationToken)
        {
            sender.CurrentCafeSlug = slug;
            OpenedSlugs.Add(slug);

            return Task.FromResult(Result.Success<ISeedCafeSession>(
                new FakeCafeSession(Guid.NewGuid(), slug, sender, this)));
        }

        private sealed class FakeCafeSession(
            Guid tenantId,
            string slug,
            ISender sender,
            FakeCafeSessionFactory factory) : ISeedCafeSession
        {
            public Guid TenantId { get; } = tenantId;

            public string Slug { get; } = slug;

            public Guid OwnerUserId { get; } = Guid.NewGuid();

            public ISender Sender { get; } = sender;

            public IDisposable BeginOwnerScope() => new SeedNoopScope();

            public Task BeginTransactionAsync(CancellationToken cancellationToken) => Task.CompletedTask;

            public Task CommitAsync(CancellationToken cancellationToken)
            {
                factory.CommittedSlugs.Add(Slug);

                return Task.CompletedTask;
            }

            public Task RollbackAsync(CancellationToken cancellationToken)
            {
                factory.RolledBackSlugs.Add(Slug);

                return Task.CompletedTask;
            }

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

    public sealed class FakeProvisioningWaiter(Result? failure = null) : ISeedProvisioningWaiter
    {
        public Task<Result> WaitAsync(
            string slug,
            TimeSpan timeout,
            CancellationToken cancellationToken) =>
            Task.FromResult(failure ?? Result.Success());
    }

    public sealed class FakeSeedScopeFactory(IServiceProvider provider) : ISeedScopeFactory
    {
        public int ScopesCreated { get; private set; }

        public Task<TResult> RunAsync<TResult>(
            Func<IServiceProvider, CancellationToken, Task<TResult>> useCase,
            CancellationToken cancellationToken)
        {
            ScopesCreated++;

            return useCase(provider, cancellationToken);
        }
    }

    internal sealed class SeedNoopScope : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
