using System.Globalization;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Attendance.Commands;
using CafeHub.Application.Attendance.DTOs;
using CafeHub.Application.Attendance.Queries;
using CafeHub.Application.Branches.Queries;
using CafeHub.Application.Guests.Commands;
using CafeHub.Application.Guests.Queries;
using CafeHub.Application.Printing.Commands;
using CafeHub.Application.Printing.DTOs;
using CafeHub.Application.Printing.Queries;
using CafeHub.Application.Refunds.Commands;
using CafeHub.Application.Refunds.Contracts;
using CafeHub.Application.Refunds.DTOs;
using CafeHub.Application.Refunds.Queries;
using CafeHub.Application.Staff.DTOs;
using CafeHub.Application.Staff.Queries;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedOperationsHistoryStep(
        SeedRunState state,
        SeedClock clock) : ISeedCafeStep
    {
        private const int HistoryDays = 14;
        internal const string DemoPrintFailureCode = PrintFailureCodes.PaperOut;

        public string Name => "cafe-operations-history";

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

            if (ensured.Value.Changed)
            {
                return Result.Success(SeedStepOutcome.Created());
            }

            return Result.Success(ensured.Value.SkippedReason is null
                ? SeedStepOutcome.Exists()
                : SeedStepOutcome.Skipped(ensured.Value.SkippedReason));
        }

        private async Task<Result<OperationsOutcome>> EnsureCafeAsync(
            ISeedCafeSession session,
            SeedCafeDefinition cafe,
            CancellationToken cancellationToken)
        {
            var cafeState = state.GetOrAddCafe(cafe.Slug, cafe.Name);
            var changed = false;
            var skipped = new List<string>();

            var branches = await session.Sender.Send(
                new ListBranchesQuery { Page = 1, PageSize = 100 },
                cancellationToken);
            if (branches.IsFailure)
            {
                return Result.Failure<OperationsOutcome>(branches.Error!);
            }

            var mainBranch = branches.Value.Items.FirstOrDefault(
                item => string.Equals(item.Name, cafe.Branches[0].Name, StringComparison.Ordinal));
            if (mainBranch is null)
            {
                return Result.Failure<OperationsOutcome>(
                    SeedErrors.InvalidState($"The demo branch '{cafe.Branches[0].Name}' was not found in '{cafe.Slug}'."));
            }

            var refunds = await EnsureRefundsAsync(session, mainBranch.Id, cafeState.History, clock, cancellationToken);
            if (refunds.IsFailure)
            {
                return Result.Failure<OperationsOutcome>(refunds.Error!);
            }

            changed |= refunds.Value;

            var mute = await EnsureMuteAsync(session, mainBranch.Id, cafeState.History, clock, cancellationToken);
            if (mute.IsFailure)
            {
                return Result.Failure<OperationsOutcome>(mute.Error!);
            }

            changed |= mute.Value;

            var print = await EnsurePrintJobsAsync(session, mainBranch.Id, cancellationToken);
            if (print.IsFailure)
            {
                return Result.Failure<OperationsOutcome>(print.Error!);
            }

            changed |= print.Value.Changed;
            if (print.Value.SkippedReason is not null)
            {
                skipped.Add(print.Value.SkippedReason);
            }

            var attendance = await EnsureAttendanceAsync(session, cafe, mainBranch.Id, cancellationToken);
            if (attendance.IsFailure)
            {
                return Result.Failure<OperationsOutcome>(attendance.Error!);
            }

            changed |= attendance.Value.Changed;
            if (attendance.Value.SkippedReason is not null)
            {
                skipped.Add(attendance.Value.SkippedReason);
            }

            return Result.Success(new OperationsOutcome(
                changed,
                skipped.Count == 0 ? null : string.Join(" ", skipped)));
        }

        private static async Task<Result<bool>> EnsureRefundsAsync(
            ISeedCafeSession session,
            Guid branchId,
            SeedHistoryState history,
            SeedClock clock,
            CancellationToken cancellationToken)
        {
            if (history.ConfirmedPayments.Count == 0)
            {
                return Result.Success(false);
            }

            var targets = new[] { "Open", "InReview", "Approved", "Rejected" };
            var changed = false;

            for (var index = 0; index < targets.Length && index < history.ConfirmedPayments.Count; index++)
            {
                var payment = history.ConfirmedPayments[index];
                using var scope = clock.BeginScope(payment.At);
                var submitted = await session.Sender.Send(
                    new SubmitGuestRefundRequestCommand
                    {
                        BillReference = payment.BillReference,
                        PaymentId = payment.PaymentId,
                        ClaimedAmount = payment.Amount,
                        Reason = "Demo refund reason.",
                        Details = "Demo refund request for the review screen.",
                        GuestDisplayName = "Demo guest",
                        Evidence = Array.Empty<RefundRequestEvidence>(),
                        IdempotencyKey = $"seed-refund-{payment.PaymentId:N}",
                    },
                    cancellationToken);
                if (submitted.IsFailure)
                {
                    return Result.Failure<bool>(submitted.Error!);
                }

                var target = targets[index];
                if (!ShouldAdvanceRefund(submitted.Value.Status, target))
                {
                    continue;
                }

                var requests = await session.Sender.Send(
                    new GetRefundRequestsQuery
                    {
                        BranchId = branchId,
                        Page = 1,
                        PageSize = 100,
                    },
                    cancellationToken);
                if (requests.IsFailure)
                {
                    return Result.Failure<bool>(requests.Error!);
                }

                var request = requests.Value.Items.FirstOrDefault(
                    item => string.Equals(
                        item.PublicReference,
                        submitted.Value.PublicReference,
                        StringComparison.Ordinal));
                if (request is null)
                {
                    return Result.Failure<bool>(
                        SeedErrors.InvalidState("The demo refund request was not found after submission."));
                }

                var moved = await session.Sender.Send(
                    new ChangeRefundRequestStatusCommand
                    {
                        RefundRequestId = request.Id,
                        Status = target,
                        Note = target is "Approved" or "Rejected" ? "Demo refund decision." : null,
                    },
                    cancellationToken);
                if (moved.IsFailure)
                {
                    return Result.Failure<bool>(moved.Error!);
                }

                changed = true;
            }

            return Result.Success(changed);
        }

        internal static bool ShouldAdvanceRefund(string currentStatus, string target) =>
            !string.Equals(target, "Open", StringComparison.Ordinal)
            && string.Equals(currentStatus, "Open", StringComparison.Ordinal);

        private static async Task<Result<bool>> EnsureMuteAsync(
            ISeedCafeSession session,
            Guid branchId,
            SeedHistoryState history,
            SeedClock clock,
            CancellationToken cancellationToken)
        {
            var rejected = history.RejectedOrders.LastOrDefault();
            if (rejected is null)
            {
                return Result.Success(false);
            }

            using var scope = clock.BeginScope(rejected.At);
            var mutes = await session.Sender.Send(
                new GetGuestMutesQuery
                {
                    BranchId = branchId,
                    Active = true,
                    Page = 1,
                    PageSize = 100,
                },
                cancellationToken);
            if (mutes.IsFailure)
            {
                return Result.Failure<bool>(mutes.Error!);
            }

            if (mutes.Value.Items.Any(item => item.OrderId == rejected.Id))
            {
                return Result.Success(false);
            }

            var muted = await session.Sender.Send(
                new MuteGuestDeviceCommand
                {
                    OrderId = rejected.Id,
                    Reason = "Demo guest mute.",
                    ExpiryHours = 24,
                },
                cancellationToken);

            return muted.IsFailure ? Result.Failure<bool>(muted.Error!) : Result.Success(true);
        }

        private static async Task<Result<OperationsOutcome>> EnsurePrintJobsAsync(
            ISeedCafeSession session,
            Guid branchId,
            CancellationToken cancellationToken)
        {
            var connectors = await session.Sender.Send(
                new ListPrintConnectorsQuery(branchId),
                cancellationToken);
            if (connectors.IsFailure)
            {
                return Result.Failure<OperationsOutcome>(connectors.Error!);
            }

            var connector = connectors.Value.FirstOrDefault(item => item.Name == "Demo Connector");
            if (connector is null)
            {
                return Result.Success(new OperationsOutcome(
                    false,
                    "The demo print connector is missing."));
            }

            var succeeded = await session.Sender.Send(
                new ListPrintJobsQuery(branchId, "Succeeded", null, null),
                cancellationToken);
            var failed = await session.Sender.Send(
                new ListPrintJobsQuery(branchId, "Failed", null, null),
                cancellationToken);
            if (succeeded.IsFailure || failed.IsFailure)
            {
                return Result.Failure<OperationsOutcome>((succeeded.IsFailure ? succeeded : failed).Error!);
            }

            var queued = await session.Sender.Send(
                new ListPrintJobsQuery(branchId, "Queued", null, null),
                cancellationToken);
            if (queued.IsFailure)
            {
                return Result.Failure<OperationsOutcome>(queued.Error!);
            }

            // A failed report is retried until MaxAttempts, so a queued job that
            // already carries the demo failure code counts as the demo failure.
            var hasDemoFailure = failed.Value.Count > 0
                || queued.Value.Any(job => string.Equals(
                    job.LastErrorCode,
                    DemoPrintFailureCode,
                    StringComparison.Ordinal));
            if (succeeded.Value.Count > 0 && hasDemoFailure)
            {
                return Result.Success(new OperationsOutcome(false, null));
            }

            if (queued.Value.Count == 0)
            {
                return Result.Success(new OperationsOutcome(
                    false,
                    "No queued print jobs were available."));
            }

            var changed = false;
            var successCount = succeeded.Value.Count == 0 ? 3 : 0;
            var failureCount = failed.Value.Count == 0 ? 2 : 0;

            var claimable = queued.Value
                .Where(job => !string.Equals(job.LastErrorCode, DemoPrintFailureCode, StringComparison.Ordinal))
                .Take(successCount + failureCount)
                .ToArray();
            foreach (var job in claimable)
            {
                var claimed = await session.Sender.Send(
                    new ClaimPrintJobCommand(connector.Id, branchId),
                    cancellationToken);
                if (claimed.IsFailure)
                {
                    return Result.Failure<OperationsOutcome>(claimed.Error!);
                }

                if (claimed.Value is null)
                {
                    break;
                }

                if (successCount > 0)
                {
                    var reported = await session.Sender.Send(
                        new ReportPrintJobSucceededCommand(claimed.Value.Id, branchId),
                        cancellationToken);
                    if (reported.IsFailure)
                    {
                        return Result.Failure<OperationsOutcome>(reported.Error!);
                    }

                    successCount--;
                }
                else if (failureCount > 0)
                {
                    var reported = await session.Sender.Send(
                        new ReportPrintJobFailedCommand(claimed.Value.Id, branchId, DemoPrintFailureCode),
                        cancellationToken);
                    if (reported.IsFailure)
                    {
                        return Result.Failure<OperationsOutcome>(reported.Error!);
                    }

                    failureCount--;
                }

                changed = true;
            }

            return Result.Success(new OperationsOutcome(changed, null));
        }

        private async Task<Result<OperationsOutcome>> EnsureAttendanceAsync(
            ISeedCafeSession ownerSession,
            SeedCafeDefinition cafe,
            Guid branchId,
            CancellationToken cancellationToken)
        {
            var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            var history = await ownerSession.Sender.Send(
                new GetAttendanceHistoryQuery
                {
                    BranchId = branchId,
                    From = today.AddDays(-HistoryDays),
                    To = today,
                    Page = 1,
                    PageSize = 100,
                },
                cancellationToken);
            if (history.IsFailure)
            {
                return Result.Failure<OperationsOutcome>(history.Error!);
            }

            var recordedDays = history.Value.Items
                .Select(item => DateOnly.FromDateTime(item.CheckInAt.UtcDateTime))
                .ToHashSet();

            if (recordedDays.Count >= HistoryDays)
            {
                return Result.Success(new OperationsOutcome(false, null));
            }

            var staff = await ownerSession.Sender.Send(
                new ListStaffQuery { Page = 1, PageSize = 100 },
                cancellationToken);
            if (staff.IsFailure)
            {
                return Result.Failure<OperationsOutcome>(staff.Error!);
            }

            var baristaEmail = $"barista@{cafe.EmailDomain}";
            var barista = staff.Value.Items.FirstOrDefault(
                item => string.Equals(item.Email, baristaEmail, StringComparison.OrdinalIgnoreCase));
            if (barista is null)
            {
                return Result.Success(new OperationsOutcome(
                    false,
                    "The demo barista account is missing for attendance."));
            }

            return cafe.Slug == SeedDemoData.NagmaSlug
                ? await EnsureQrAttendanceAsync(
                    ownerSession,
                    cafe,
                    branchId,
                    barista,
                    recordedDays,
                    cancellationToken)
                : await EnsureDeviceAttendanceAsync(
                    ownerSession,
                    cafe,
                    branchId,
                    staff.Value.Items,
                    recordedDays,
                    cancellationToken);
        }

        private async Task<Result<OperationsOutcome>> EnsureQrAttendanceAsync(
            ISeedCafeSession ownerSession,
            SeedCafeDefinition cafe,
            Guid branchId,
            StaffResponse barista,
            IReadOnlySet<DateOnly> recordedDays,
            CancellationToken cancellationToken)
        {
            var today = new DateTimeOffset(clock.GetUtcNow().UtcDateTime.Date, TimeSpan.Zero);
            var changed = false;

            for (var day = 0; day < HistoryDays; day++)
            {
                var dayStart = today.AddDays(-HistoryDays + day);
                if (recordedDays.Contains(DateOnly.FromDateTime(dayStart.UtcDateTime)))
                {
                    continue;
                }

                string checkInToken;
                string checkOutToken;

                using (clock.BeginScope(dayStart.AddHours(9)))
                {
                    var issued = await ownerSession.Sender.Send(
                        new IssueAttendanceQrCommand(branchId),
                        cancellationToken);
                    if (issued.IsFailure)
                    {
                        return Result.Failure<OperationsOutcome>(issued.Error!);
                    }

                    checkInToken = issued.Value.Token;
                }

                using (clock.BeginScope(dayStart.AddHours(17)))
                {
                    var issued = await ownerSession.Sender.Send(
                        new IssueAttendanceQrCommand(branchId),
                        cancellationToken);
                    if (issued.IsFailure)
                    {
                        return Result.Failure<OperationsOutcome>(issued.Error!);
                    }

                    checkOutToken = issued.Value.Token;
                }

                var acting = await ownerSession.ActAsAsync(barista.Email, cancellationToken);
                if (acting.IsFailure)
                {
                    return Result.Failure<OperationsOutcome>(acting.Error!);
                }

                using (acting.Value.BeginActingScope())
                {
                    using (clock.BeginScope(dayStart.AddHours(9).AddMinutes(5)))
                    {
                        var scanned = await acting.Value.Sender.Send(
                            new ScanAttendanceCommand(checkInToken),
                            cancellationToken);
                        if (scanned.IsFailure)
                        {
                            return Result.Failure<OperationsOutcome>(scanned.Error!);
                        }
                    }

                    using (clock.BeginScope(dayStart.AddHours(17).AddMinutes(5)))
                    {
                        var scanned = await acting.Value.Sender.Send(
                            new ScanAttendanceCommand(checkOutToken),
                            cancellationToken);
                        if (scanned.IsFailure)
                        {
                            return Result.Failure<OperationsOutcome>(scanned.Error!);
                        }
                    }
                }

                changed = true;
            }

            return Result.Success(new OperationsOutcome(changed, null));
        }

        private async Task<Result<OperationsOutcome>> EnsureDeviceAttendanceAsync(
            ISeedCafeSession ownerSession,
            SeedCafeDefinition cafe,
            Guid branchId,
            IReadOnlyList<StaffResponse> staff,
            IReadOnlySet<DateOnly> recordedDays,
            CancellationToken cancellationToken)
        {
            var devices = await ownerSession.Sender.Send(
                new GetAttendanceDevicesQuery(branchId),
                cancellationToken);
            if (devices.IsFailure)
            {
                return Result.Failure<OperationsOutcome>(devices.Error!);
            }

            var device = devices.Value.FirstOrDefault(item => item.Name == "Demo Fingerprint");
            if (device is null)
            {
                return Result.Success(new OperationsOutcome(
                    false,
                    "The demo attendance device is missing."));
            }

            var people = new[]
            {
                (Email: $"barista@{cafe.EmailDomain}", Code: "DEMO-BAR"),
                (Email: $"head.barista@{cafe.EmailDomain}", Code: "DEMO-HEAD"),
            };
            var mapped = new List<(Guid Id, string Code)>();

            foreach (var person in people)
            {
                var member = staff.FirstOrDefault(
                    item => string.Equals(item.Email, person.Email, StringComparison.OrdinalIgnoreCase));
                if (member is null)
                {
                    continue;
                }

                var result = await ownerSession.Sender.Send(
                    new MapAttendanceDeviceCodeCommand(branchId, member.Id, person.Code),
                    cancellationToken);
                if (result.IsFailure)
                {
                    return Result.Failure<OperationsOutcome>(result.Error!);
                }

                mapped.Add((member.Id, person.Code));
            }

            if (mapped.Count == 0)
            {
                return Result.Success(new OperationsOutcome(
                    false,
                    "No demo staff could be mapped to the attendance device."));
            }

            var today = new DateTimeOffset(clock.GetUtcNow().UtcDateTime.Date, TimeSpan.Zero);
            var changed = false;

            for (var day = 0; day < HistoryDays; day++)
            {
                var dayStart = today.AddDays(-HistoryDays + day);
                if (recordedDays.Contains(DateOnly.FromDateTime(dayStart.UtcDateTime)))
                {
                    continue;
                }

                var events = new List<AttendanceDeviceEventInput>();
                var eventDate = dayStart.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

                foreach (var person in mapped)
                {
                    events.Add(new AttendanceDeviceEventInput(
                        $"seed-att-{cafe.Slug}-{eventDate}-{person.Code}-in",
                        person.Code,
                        dayStart.AddHours(9),
                        "In"));
                    events.Add(new AttendanceDeviceEventInput(
                        $"seed-att-{cafe.Slug}-{eventDate}-{person.Code}-out",
                        person.Code,
                        dayStart.AddHours(17),
                        "Out"));
                }

                using var scope = clock.BeginScope(dayStart.AddHours(18));
                var ingested = await ownerSession.Sender.Send(
                    new IngestAttendanceDeviceEventsCommand(device.Id, branchId, events),
                    cancellationToken);
                if (ingested.IsFailure)
                {
                    return Result.Failure<OperationsOutcome>(ingested.Error!);
                }

                var processed = ingested.Value.Outcomes.Count(
                    item => item.Outcome == AttendanceDeviceEventOutcomes.Processed);
                if (processed == 0 && ingested.Value.Outcomes.Count > 0)
                {
                    var reason = ingested.Value.Outcomes
                        .Select(item => item.Reason)
                        .FirstOrDefault(value => value is not null);

                    return Result.Success(new OperationsOutcome(
                        changed,
                        $"Device attendance was not accepted: {reason ?? "unknown reason"}."));
                }

                changed |= processed > 0;
            }

            return Result.Success(new OperationsOutcome(changed, null));
        }

        private sealed record OperationsOutcome(bool Changed, string? SkippedReason);
    }
}
