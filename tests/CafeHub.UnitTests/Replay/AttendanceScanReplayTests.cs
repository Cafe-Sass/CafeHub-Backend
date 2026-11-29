using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Attendance;
using CafeHub.Application.Attendance.Commands;
using CafeHub.Application.Attendance.Contracts;
using CafeHub.Application.Attendance.DTOs;
using CafeHub.Application.Identity;
using CafeHub.Domain.Tenants;

namespace CafeHub.UnitTests.Replay
{
    public sealed class AttendanceScanReplayTests
    {
        private static readonly Guid StaffId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly Guid BranchId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        private static readonly DateTimeOffset Now = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);

        private static readonly string CheckInToken = new('a', AttendanceQrSession.TokenLength);
        private static readonly string CheckOutToken = new('b', AttendanceQrSession.TokenLength);

        [Fact]
        public async Task ARepeatedScanWithTheSameTokenCreatesOneRecord()
        {
            var store = new FakeRecordStore();
            store.AddSession(CheckInToken);
            var handler = CreateHandler(store);

            var first = await handler.Handle(new ScanAttendanceCommand(CheckInToken), default);
            var second = await handler.Handle(new ScanAttendanceCommand(CheckInToken), default);

            Assert.True(first.IsSuccess, first.Error?.Code);
            Assert.Equal(AttendanceScanResponse.CheckedIn, first.Value!.Status);
            Assert.True(second.IsFailure);
            Assert.Equal(AttendanceErrors.InvalidToken().Code, second.Error!.Code);
            Assert.Single(store.Records);
        }

        [Fact]
        public async Task AConcurrentDuplicateScanCreatesOneRecord()
        {
            var store = new FakeRecordStore { ConcurrentWinnerCommitted = true };
            store.AddSession(CheckInToken);
            var handler = CreateHandler(store);

            var result = await handler.Handle(new ScanAttendanceCommand(CheckInToken), default);

            Assert.True(result.IsFailure);
            Assert.Equal(AttendanceErrors.InvalidToken().Code, result.Error!.Code);
            var record = Assert.Single(store.Records);
            Assert.True(record.IsOpen);
        }

        [Fact]
        public async Task ARetryAfterTheCheckOutWasPersistedKeepsOneRecord()
        {
            var store = new FakeRecordStore();
            store.AddSession(CheckInToken);
            store.AddSession(CheckOutToken);
            var handler = CreateHandler(store);

            await handler.Handle(new ScanAttendanceCommand(CheckInToken), default);
            var checkOut = await handler.Handle(new ScanAttendanceCommand(CheckOutToken), default);
            var retry = await handler.Handle(new ScanAttendanceCommand(CheckOutToken), default);

            Assert.Null(checkOut.Error);
            Assert.Equal(AttendanceScanResponse.CheckedOut, checkOut.Value!.Status);
            Assert.True(retry.IsFailure);
            Assert.Equal(AttendanceErrors.InvalidToken().Code, retry.Error!.Code);
            var record = Assert.Single(store.Records);
            Assert.False(record.IsOpen);
        }

        private static ScanAttendanceCommandHandler CreateHandler(FakeRecordStore store) =>
            new(store, new FakeTenantUser());

        private sealed class FakeTenantUser : ICurrentTenantUser
        {
            public bool IsAuthenticated => true;

            public Guid? UserId => StaffId;

            public Guid? TenantId => BranchId;

            public IReadOnlyCollection<string> Roles => [];

            public Guid? BranchId => AttendanceScanReplayTests.BranchId;

            public TenantAccountAccess? AccountAccess { get; } =
                new(true, "1", true) { BranchId = AttendanceScanReplayTests.BranchId };
        }

        private sealed class FakeRecordStore : IAttendanceRecordStore
        {
            private readonly Dictionary<string, AttendanceQrSession> sessions = new(StringComparer.Ordinal);

            public bool ConcurrentWinnerCommitted { get; init; }

            public List<AttendanceRecord> Records { get; } = [];

            private DateTimeOffset now = Now;

            public void AddSession(string token) =>
                sessions[token] = AttendanceQrSession.Create(
                    Guid.CreateVersion7(), BranchId, token, Now, StaffId);

            public Task<Result<AttendanceScanResponse>> ScanAsync(
                Guid actorUserId,
                Guid staffBranchId,
                string token,
                CancellationToken cancellationToken)
            {
                var at = now;
                now = now.AddSeconds(10);
                if (!sessions.TryGetValue(token, out var session))
                {
                    return Task.FromResult(Result.Failure<AttendanceScanResponse>(
                        AttendanceErrors.InvalidToken()));
                }

                if (ConcurrentWinnerCommitted)
                {
                    Records.Add(AttendanceRecord.CheckIn(
                        Guid.CreateVersion7(),
                        BranchId,
                        actorUserId,
                        session.Id,
                        AttendanceSource.Qr,
                        at));
                }

                var openRecord = Records.FirstOrDefault(
                    record => record.IsOpen && record.StaffId == actorUserId);
                var sessionAlreadyUsed = Records.Any(
                    record => record.CheckInSessionId == session.Id
                        || record.CheckOutSessionId == session.Id);
                var decision = AttendanceScanPolicy.Decide(new AttendanceScanContext(
                    AttendanceMode.Qr,
                    session,
                    actorUserId,
                    true,
                    staffBranchId,
                    openRecord,
                    sessionAlreadyUsed,
                    at));
                if (decision.IsFailure)
                {
                    return Task.FromResult(Result.Failure<AttendanceScanResponse>(decision.Error!));
                }

                if (decision.Value.CheckOutRecordId is { } recordId)
                {
                    var existing = Records.Single(record => record.Id == recordId);
                    existing.CheckOut(decision.Value.SessionId, at);
                    return Task.FromResult(Result.Success(new AttendanceScanResponse(
                        existing.Id,
                        AttendanceScanResponse.CheckedOut,
                        existing.BranchId,
                        at)));
                }

                var created = AttendanceRecord.CheckIn(
                    Guid.CreateVersion7(),
                    decision.Value.BranchId,
                    actorUserId,
                    decision.Value.SessionId,
                    AttendanceSource.Qr,
                    at);
                Records.Add(created);
                return Task.FromResult(Result.Success(new AttendanceScanResponse(
                    created.Id,
                    AttendanceScanResponse.CheckedIn,
                    created.BranchId,
                    at)));
            }
        }
    }
}
