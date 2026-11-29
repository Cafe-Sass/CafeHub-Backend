using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Attendance.Commands;
using CafeHub.Application.Attendance.Queries;
using CafeHub.Application.Billing.Commands;
using CafeHub.Application.Billing.Queries;
using CafeHub.Application.Branches.DTOs;
using CafeHub.Application.Branches.Queries;
using CafeHub.Application.Printing.Commands;
using CafeHub.Application.Printing.Queries;
using CafeHub.Application.Stations.Queries;
using CafeHub.Application.Wifi.Commands;
using CafeHub.Application.Wifi.Queries;
using CafeHub.Domain.Tenants;
using Microsoft.Extensions.Configuration;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedCafeSettingsStep(
        ISeedCafeSessionFactory sessions,
        SeedRunState state,
        IConfiguration configuration) : ISeedStep
    {
        private const string ConnectorName = "Demo Connector";
        private const string AttendanceDeviceName = "Demo Fingerprint";
        private const int VouchersPerPackage = 20;

        public string Name => "cafe-settings";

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
            cafeState.WifiVoucherExamples.Clear();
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
            if (mainBranch is null)
            {
                return Result.Failure<bool>(
                    SeedErrors.InvalidState($"The demo branch '{cafe.Branches[0].Name}' was not found in '{cafe.Slug}'."));
            }

            var payment = await EnsurePaymentAsync(session, cafe, cancellationToken);
            if (payment.IsFailure)
            {
                return Result.Failure<bool>(payment.Error!);
            }

            changed |= payment.Value;

            var wifi = await EnsureWifiAsync(
                session,
                cafe,
                branches.Value.Items,
                mainBranch.Id,
                cafeState,
                cancellationToken);
            if (wifi.IsFailure)
            {
                return Result.Failure<bool>(wifi.Error!);
            }

            changed |= wifi.Value;

            var printers = await EnsurePrintersAsync(session, cafe, mainBranch.Id, cancellationToken);
            if (printers.IsFailure)
            {
                return Result.Failure<bool>(printers.Error!);
            }

            changed |= printers.Value;

            var attendance = await EnsureAttendanceAsync(session, cafe, mainBranch.Id, cancellationToken);
            if (attendance.IsFailure)
            {
                return Result.Failure<bool>(attendance.Error!);
            }

            changed |= attendance.Value;

            return Result.Success(changed);
        }

        private static async Task<Result<bool>> EnsurePaymentAsync(
            ISeedCafeSession session,
            SeedCafeDefinition cafe,
            CancellationToken cancellationToken)
        {
            var settings = await session.Sender.Send(new GetPaymentSettingsQuery(), cancellationToken);
            if (settings.IsFailure)
            {
                return Result.Failure<bool>(settings.Error!);
            }

            var link = cafe.Slug == SeedDemoData.NagmaSlug
                ? SeedDemoData.NagmaPaymentLink
                : SeedDemoData.QamarPaymentLink;

            if (settings.Value.OnlineEnabled
                && string.Equals(settings.Value.PaymentLink, link, StringComparison.Ordinal))
            {
                return Result.Success(false);
            }

            var updated = await session.Sender.Send(
                new UpdatePaymentSettingsCommand(
                    true,
                    "InstaPay",
                    link,
                    null,
                    cafe.Name,
                    settings.Value.ConcurrencyToken),
                cancellationToken);

            return updated.IsFailure
                ? Result.Failure<bool>(updated.Error!)
                : Result.Success(true);
        }

        private async Task<Result<bool>> EnsureWifiAsync(
            ISeedCafeSession session,
            SeedCafeDefinition cafe,
            IReadOnlyList<BranchResponse> branchList,
            Guid mainBranchId,
            SeedCafeState cafeState,
            CancellationToken cancellationToken)
        {
            var settings = await session.Sender.Send(new GetWifiSettingsQuery(), cancellationToken);
            if (settings.IsFailure)
            {
                return Result.Failure<bool>(settings.Error!);
            }

            var changed = false;
            var targetPolicy = cafe.Slug == SeedDemoData.NagmaSlug ? WifiPolicy.Free : WifiPolicy.Paid;

            if (settings.Value.Policy != targetPolicy)
            {
                var updated = await session.Sender.Send(
                    new UpdateWifiSettingsCommand(targetPolicy, settings.Value.ConcurrencyToken),
                    cancellationToken);
                if (updated.IsFailure)
                {
                    return Result.Failure<bool>(updated.Error!);
                }

                settings = updated;
                changed = true;
            }

            if (targetPolicy == WifiPolicy.Free)
            {
                foreach (var branch in cafe.Branches)
                {
                    var branchId = branchList.FirstOrDefault(item => item.Name == branch.Name)?.Id;
                    if (branchId is null)
                    {
                        return Result.Failure<bool>(
                            SeedErrors.InvalidState($"The demo branch '{branch.Name}' was not found in '{cafe.Slug}'."));
                    }

                    var ssid = branch == cafe.Branches[0]
                        ? "Nagma-Guest"
                        : "Nagma-Corniche";

                    if (settings.Value.Networks.Any(
                        item => item.BranchId == branchId.Value
                            && string.Equals(item.Ssid, ssid, StringComparison.Ordinal)))
                    {
                        continue;
                    }

                    var network = await session.Sender.Send(
                        new SetBranchWifiNetworkCommand(
                            branchId.Value,
                            ssid,
                            WifiSecurity.WPA,
                            "NagmaGuest123"),
                        cancellationToken);
                    if (network.IsFailure)
                    {
                        return Result.Failure<bool>(network.Error!);
                    }

                    changed = true;
                }

                return Result.Success(changed);
            }

            var packages = await session.Sender.Send(
                new GetWifiPackagesQuery { Page = 1, PageSize = 100 },
                cancellationToken);
            if (packages.IsFailure)
            {
                return Result.Failure<bool>(packages.Error!);
            }

            var packageIds = packages.Value.Items.ToDictionary(
                item => item.Name,
                item => item.Id,
                StringComparer.Ordinal);

            foreach (var definition in PaidPackages)
            {
                if (!packageIds.TryGetValue(definition.Name, out var packageId))
                {
                    var created = await session.Sender.Send(
                        new CreateWifiPackageCommand(
                            definition.Name,
                            definition.DurationMinutes,
                            null,
                            definition.DataMode,
                            definition.QuotaMb,
                            definition.Price,
                            definition.SortOrder),
                        cancellationToken);
                    if (created.IsFailure)
                    {
                        return Result.Failure<bool>(created.Error!);
                    }

                    packageId = created.Value.Id;
                    packageIds[definition.Name] = packageId;
                    changed = true;
                }

                var codes = Enumerable.Range(1, VouchersPerPackage)
                    .Select(index => $"QAMAR-{definition.CodePrefix}-{index:000}")
                    .ToArray();
                var voucherSummary = await session.Sender.Send(
                    new GetWifiVoucherSummaryQuery(packageId),
                    cancellationToken);
                if (voucherSummary.IsFailure)
                {
                    return Result.Failure<bool>(voucherSummary.Error!);
                }

                if (voucherSummary.Value.Total < VouchersPerPackage)
                {
                    var imported = await session.Sender.Send(
                        new ImportWifiVouchersCommand(packageId, codes),
                        cancellationToken);
                    if (imported.IsFailure)
                    {
                        return Result.Failure<bool>(imported.Error!);
                    }

                    if (imported.Value.Invalid > 0)
                    {
                        return Result.Failure<bool>(
                            SeedErrors.InvalidState($"The demo WiFi vouchers for '{definition.Name}' were rejected as invalid."));
                    }

                    if (imported.Value.Added > 0)
                    {
                        changed = true;
                    }
                }

                cafeState.WifiVoucherExamples.Add(codes[0]);
            }

            var qr = await session.Sender.Send(new GetWifiQrQuery(mainBranchId), cancellationToken);
            if (qr.IsFailure)
            {
                return Result.Failure<bool>(qr.Error!);
            }

            var (path, url) = SeedUrls.Build(configuration, $"/t/{cafe.Slug}/w/{qr.Value.Code}");
            cafeState.WifiQrPath = path;
            cafeState.WifiQrUrl = url;

            return Result.Success(changed);
        }

        private async Task<Result<bool>> EnsurePrintersAsync(
            ISeedCafeSession session,
            SeedCafeDefinition cafe,
            Guid mainBranchId,
            CancellationToken cancellationToken)
        {
            var stations = await session.Sender.Send(
                new ListStationsQuery { BranchId = mainBranchId, Page = 1, PageSize = 100 },
                cancellationToken);
            if (stations.IsFailure)
            {
                return Result.Failure<bool>(stations.Error!);
            }

            var barStation = stations.Value.Items.FirstOrDefault(item => item.Name == "Bar");
            var kitchenStation = stations.Value.Items.FirstOrDefault(item => item.Name == "Kitchen");
            if (barStation is null || kitchenStation is null)
            {
                return Result.Failure<bool>(
                    SeedErrors.InvalidState($"The demo stations were not found in '{cafe.Slug}'."));
            }

            var printers = await session.Sender.Send(
                new ListPrintersQuery(mainBranchId),
                cancellationToken);
            if (printers.IsFailure)
            {
                return Result.Failure<bool>(printers.Error!);
            }

            var printerIds = printers.Value.ToDictionary(
                item => item.Name,
                item => item.Id,
                StringComparer.Ordinal);
            var changed = false;

            foreach (var definition in new[]
            {
                (Name: "Bar Printer", StationId: (Guid?)barStation.Id),
                (Name: "Kitchen Printer", StationId: (Guid?)kitchenStation.Id),
            })
            {
                if (printerIds.ContainsKey(definition.Name))
                {
                    continue;
                }

                var created = await session.Sender.Send(
                    new RegisterPrinterCommand(
                        mainBranchId,
                        definition.StationId,
                        definition.Name,
                        PrinterProfile.Escpos80mm,
                        "Network"),
                    cancellationToken);
                if (created.IsFailure)
                {
                    return Result.Failure<bool>(created.Error!);
                }

                printerIds[definition.Name] = created.Value.Id;
                changed = true;
            }

            var routes = await session.Sender.Send(
                new ListPrintRoutesQuery(mainBranchId),
                cancellationToken);
            if (routes.IsFailure)
            {
                return Result.Failure<bool>(routes.Error!);
            }

            foreach (var route in new[]
            {
                (StationId: (Guid?)barStation.Id, DocumentType: PrintDocumentType.OrderTicket, PrinterName: "Bar Printer"),
                (StationId: (Guid?)kitchenStation.Id, DocumentType: PrintDocumentType.OrderTicket, PrinterName: "Kitchen Printer"),
                (StationId: (Guid?)null, DocumentType: PrintDocumentType.Receipt, PrinterName: "Bar Printer"),
            })
            {
                if (routes.Value.Any(item =>
                    item.DocumentType == route.DocumentType.ToString()
                    && item.StationId == route.StationId
                    && item.PrinterId == printerIds[route.PrinterName]))
                {
                    continue;
                }

                var created = await session.Sender.Send(
                    new SetPrintRouteCommand(
                        mainBranchId,
                        route.StationId,
                        route.DocumentType,
                        printerIds[route.PrinterName]),
                    cancellationToken);
                if (created.IsFailure)
                {
                    return Result.Failure<bool>(created.Error!);
                }

                changed = true;
            }

            var connectors = await session.Sender.Send(
                new ListPrintConnectorsQuery(mainBranchId),
                cancellationToken);
            if (connectors.IsFailure)
            {
                return Result.Failure<bool>(connectors.Error!);
            }

            if (connectors.Value.Any(item => string.Equals(item.Name, ConnectorName, StringComparison.Ordinal)))
            {
                return Result.Success(changed);
            }

            var connector = await session.Sender.Send(
                new CreatePrintConnectorCommand(mainBranchId, ConnectorName),
                cancellationToken);
            if (connector.IsFailure)
            {
                return Result.Failure<bool>(connector.Error!);
            }

            state.AddSecret("print-connector-key", cafe.Slug, ConnectorName, connector.Value.Key);

            return Result.Success(true);
        }

        private async Task<Result<bool>> EnsureAttendanceAsync(
            ISeedCafeSession session,
            SeedCafeDefinition cafe,
            Guid mainBranchId,
            CancellationToken cancellationToken)
        {
            var settings = await session.Sender.Send(new GetAttendanceSettingsQuery(), cancellationToken);
            if (settings.IsFailure)
            {
                return Result.Failure<bool>(settings.Error!);
            }

            var target = cafe.Slug == SeedDemoData.NagmaSlug ? AttendanceMode.Qr : AttendanceMode.Device;
            var changed = false;

            if (settings.Value.Mode != target.ToString())
            {
                var updated = await session.Sender.Send(
                    new UpdateAttendanceSettingsCommand(target, settings.Value.ConcurrencyToken),
                    cancellationToken);
                if (updated.IsFailure)
                {
                    return Result.Failure<bool>(updated.Error!);
                }

                changed = true;
            }

            if (target != AttendanceMode.Device)
            {
                return Result.Success(changed);
            }

            var devices = await session.Sender.Send(
                new GetAttendanceDevicesQuery(mainBranchId),
                cancellationToken);
            if (devices.IsFailure)
            {
                return Result.Failure<bool>(devices.Error!);
            }

            if (devices.Value.Any(item => string.Equals(item.Name, AttendanceDeviceName, StringComparison.Ordinal)))
            {
                return Result.Success(changed);
            }

            var device = await session.Sender.Send(
                new CreateAttendanceDeviceCommand(mainBranchId, AttendanceDeviceName),
                cancellationToken);
            if (device.IsFailure)
            {
                return Result.Failure<bool>(device.Error!);
            }

            state.AddSecret("attendance-device-key", cafe.Slug, AttendanceDeviceName, device.Value.Key);

            return Result.Success(true);
        }

        private static IReadOnlyList<PaidPackageDefinition> PaidPackages { get; } =
        [
            new PaidPackageDefinition("30 Minutes", "30", 30, WifiDataMode.Unlimited, null, 15m, 1),
            new PaidPackageDefinition("2 Hours", "120", 120, WifiDataMode.Limited, 2048, 30m, 2),
        ];

        private sealed record PaidPackageDefinition(
            string Name,
            string CodePrefix,
            int DurationMinutes,
            WifiDataMode DataMode,
            int? QuotaMb,
            decimal Price,
            int SortOrder);
    }
}
