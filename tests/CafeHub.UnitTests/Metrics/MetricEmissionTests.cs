using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Printing;
using CafeHub.Application.Printing.Commands;
using CafeHub.Application.Printing.Contracts;
using CafeHub.Application.Printing.DTOs;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Metrics;

namespace CafeHub.UnitTests.Metrics
{
    public sealed class MetricEmissionTests
    {
        private static readonly Guid JobId = Guid.Parse("77777777-7777-7777-7777-777777777777");
        private static readonly Guid BranchId = Guid.Parse("88888888-8888-8888-8888-888888888888");
        private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-29T09:00:00Z");

        [Fact]
        public async Task AnAcceptedFailureReportEmitsThePrintJobFailureCounterByKind()
        {
            using var collector = new MetricCollector("cafehub.print_jobs.failed");
            var handler = new ReportPrintJobFailedCommandHandler(
                new FakePrintJobOperationsStore(acceptFailureReport: true), new ApplicationMetrics());

            var result = await handler.Handle(
                new ReportPrintJobFailedCommand(JobId, BranchId, PrintFailureCodes.PaperOut), default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            var measurement = collector.Single("cafehub.print_jobs.failed");
            Assert.Equal(1, measurement.Value);
            Assert.Equal("PaperOut", measurement.Tags["kind"]);
        }

        [Fact]
        public async Task ARejectedFailureReportEmitsNothing()
        {
            using var collector = new MetricCollector("cafehub.print_jobs.failed");
            var handler = new ReportPrintJobFailedCommandHandler(
                new FakePrintJobOperationsStore(acceptFailureReport: false), new ApplicationMetrics());

            var result = await handler.Handle(
                new ReportPrintJobFailedCommand(JobId, BranchId, PrintFailureCodes.PaperOut), default);

            Assert.True(result.IsFailure);
            Assert.Empty(collector.Measurements);
        }

        private static PrintJobResponse Response() =>
            new(
                JobId,
                BranchId,
                Guid.CreateVersion7(),
                PrintDocumentType.Receipt.ToString(),
                "bill",
                Guid.CreateVersion7(),
                PrintJobStatus.Failed.ToString(),
                2,
                3,
                PrintFailureCodes.PaperOut,
                null,
                Now,
                Now,
                "{}");

        private sealed class FakePrintJobOperationsStore(bool acceptFailureReport) : IPrintJobOperationsStore
        {
            public Task<PrintJob?> ClaimNextAsync(
                Guid branchId,
                TimeSpan lease,
                CancellationToken cancellationToken) =>
                Task.FromResult<PrintJob?>(null);

            public Task<Result<PrintJobResponse>> ReportSucceededAsync(
                Guid jobId,
                Guid branchId,
                CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success(Response()));

            public Task<Result<PrintJobResponse>> ReportFailedAsync(
                Guid jobId,
                Guid branchId,
                string failureCode,
                CancellationToken cancellationToken) =>
                Task.FromResult(acceptFailureReport
                    ? Result.Success(Response())
                    : Result.Failure<PrintJobResponse>(PrintingErrors.JobNotReportable()));

            public Task<Result<PrintJobResponse>> CancelAsync(
                Guid jobId,
                Guid branchId,
                Guid actorUserId,
                CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success(Response()));

            public Task<Result<PrintJobResponse>> RequeueAsync(
                Guid jobId,
                Guid branchId,
                Guid actorUserId,
                CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success(Response()));

            public Task<IReadOnlyList<PrintJobResponse>> ListAsync(
                Guid branchId,
                PrintJobStatus? status,
                Guid? printerId,
                PrintDocumentType? documentType,
                CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<PrintJobResponse>>([]);
        }
    }
}
