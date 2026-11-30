using CafeHub.Application.Abstractions.Results;
using Microsoft.Extensions.Logging;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedRunner(
        IEnumerable<ISeedStep> steps,
        SeedOptions options,
        SeedClock clock,
        SeedSummaryStore summaries,
        SeedRunState state,
        ILogger<SeedRunner> logger)
    {
        public async Task<Result<SeedRunResponse>> RunAsync(
            string environmentName,
            string? masterConnectionString,
            CancellationToken cancellationToken)
        {
            var guard = SeedGuard.Validate(options, environmentName, masterConnectionString);
            if (guard.IsFailure)
            {
                return Result.Failure<SeedRunResponse>(guard.Error!);
            }

            state.Reset();

            var startedAt = clock.GetUtcNow();
            using var scope = clock.BeginScope(startedAt);

            var stepReports = new List<SeedStepReport>();
            foreach (var step in steps)
            {
                Result<SeedStepOutcome> result;
                try
                {
                    result = await step.ExecuteAsync(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    logger.LogError(
                        "Seed step {Step} failed unexpectedly ({ExceptionType}).",
                        step.Name,
                        exception.GetType().Name);

                    return Result.Failure<SeedRunResponse>(
                        SeedErrors.StepFailed(step.Name, "An unexpected error occurred."));
                }

                if (result.IsFailure)
                {
                    logger.LogError(
                        "Seed step {Step} failed; later steps were not run.",
                        step.Name);

                    return Result.Failure<SeedRunResponse>(
                        SeedErrors.StepFailed(step.Name, result.Error!.Message));
                }

                stepReports.Add(new SeedStepReport(step.Name, result.Value.Status, result.Value.Reason));
                logger.LogInformation(
                    "Seed step {Step} finished with outcome {Outcome}.",
                    step.Name,
                    result.Value.Status);
            }

            var summary = new SeedSummary(
                startedAt,
                clock.GetUtcNow(),
                stepReports,
                state.Cafes
                    .Select(cafe => new SeedCafeSummary(
                        cafe.Slug,
                        cafe.Name,
                        cafe.Accounts.ToArray(),
                        cafe.Branches
                            .Select(branch => new SeedBranchSummary(branch.Name, branch.Tables.ToArray()))
                            .ToArray(),
                        cafe.WifiQrPath,
                        cafe.WifiQrUrl,
                        cafe.WifiVoucherExamples.ToArray(),
                        cafe.History.GuestOrderReference,
                        cafe.History.GuestBillReference))
                    .ToArray());
            summaries.Record(summary);

            logger.LogInformation(
                "Seed run finished with {Created} created, {Existing} existing, and {Skipped} skipped step(s).",
                stepReports.Count(report => report.Status == SeedStepStatus.Created),
                stepReports.Count(report => report.Status == SeedStepStatus.Exists),
                stepReports.Count(report => report.Status == SeedStepStatus.Skipped));

            return Result.Success(new SeedRunResponse(
                summary,
                options.DemoPassword!,
                state.Secrets.ToArray()));
        }
    }
}
