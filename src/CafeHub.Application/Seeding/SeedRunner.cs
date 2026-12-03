using System.Diagnostics;
using CafeHub.Application.Abstractions.Correlation;
using CafeHub.Application.Abstractions.Results;
using Microsoft.Extensions.Logging;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedRunner(
        IEnumerable<ISeedStep> steps,
        IEnumerable<ISeedCafeStep> cafeSteps,
        ISeedCafeSessionFactory sessions,
        ISeedProvisioningWaiter provisioningWaiter,
        SeedOptions options,
        SeedClock clock,
        SeedSummaryStore summaries,
        SeedRunState state,
        ILogger<SeedRunner> logger,
        ICorrelationIdAccessor? correlationIds = null)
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

            var operationSequence = 0;
            foreach (var step in steps)
            {
                operationSequence++;
                var executed = await ExecuteStepAsync(step, operationSequence, cancellationToken);
                if (executed.IsFailure)
                {
                    return Result.Failure<SeedRunResponse>(executed.Error!);
                }

                stepReports.Add(new SeedStepReport(step.Name, executed.Value.Status, executed.Value.Reason));
            }

            var cafeStepsToRun = cafeSteps.ToArray();
            var cafeOutcomes = new Dictionary<string, SeedStepOutcome>(StringComparer.Ordinal);

            if (cafeStepsToRun.Length > 0)
            {
                foreach (var cafe in SeedDemoData.Cafes)
                {
                    var ready = await provisioningWaiter.WaitAsync(
                        cafe.Slug,
                        TimeSpan.FromSeconds(options.ProvisioningTimeoutSeconds),
                        cancellationToken);
                    if (ready.IsFailure)
                    {
                        return Result.Failure<SeedRunResponse>(
                            CafesStepFailed(cafe, cafeStepsToRun[0].Name, ready.Error!));
                    }

                    var opened = await sessions.OpenAsync(cafe.Slug, cafe.OwnerEmail, cancellationToken);
                    if (opened.IsFailure)
                    {
                        return Result.Failure<SeedRunResponse>(
                            CafesStepFailed(cafe, cafeStepsToRun[0].Name, opened.Error!));
                    }

                    await using var session = opened.Value;
                    using var ownerScope = session.BeginOwnerScope();
                    await session.BeginTransactionAsync(cancellationToken);

                    var runningStep = cafeStepsToRun[0].Name;
                    var runningSequence = 0;
                    try
                    {
                        var stepSequence = 0;
                        foreach (var step in cafeStepsToRun)
                        {
                            stepSequence++;
                            runningStep = step.Name;
                            runningSequence = stepSequence;
                            var executed = await step.ExecuteAsync(session, cafe, cancellationToken);
                            if (executed.IsFailure)
                            {
                                await session.RollbackAsync(cancellationToken);
                                logger.LogError(
                                    "Seed step {Step} failed for {Cafe} at sequence {Sequence} with {ErrorCode}; its tenant data was rolled back and later cafes were not run. TraceId {TraceId} CorrelationId {CorrelationId}.",
                                    step.Name,
                                    cafe.Slug,
                                    runningSequence,
                                    executed.Error!.Code,
                                    Activity.Current?.TraceId,
                                    correlationIds?.CorrelationId);

                                return Result.Failure<SeedRunResponse>(
                                    CafesStepFailed(cafe, step.Name, executed.Error!));
                            }

                            cafeOutcomes[step.Name] = Merge(
                                cafeOutcomes.GetValueOrDefault(step.Name),
                                executed.Value);

                            logger.LogInformation(
                                "Seed step {Step} finished for {Cafe} with outcome {Outcome}.",
                                step.Name,
                                cafe.Slug,
                                executed.Value.Status);
                        }

                        await session.CommitAsync(cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        await RollbackQuietlyAsync(session);
                        throw;
                    }
                    catch (Exception exception)
                    {
                        await RollbackQuietlyAsync(session);
                        logger.LogError(
                            exception,
                            "Seed step {Step} failed unexpectedly for {Cafe} at sequence {Sequence}. TraceId {TraceId} CorrelationId {CorrelationId}.",
                            runningStep,
                            cafe.Slug,
                            runningSequence,
                            Activity.Current?.TraceId,
                            correlationIds?.CorrelationId);

                        return Result.Failure<SeedRunResponse>(
                            SeedErrors.StepFailed(runningStep, "An unexpected error occurred."));
                    }
                }
            }

            foreach (var step in cafeStepsToRun)
            {
                var outcome = cafeOutcomes.TryGetValue(step.Name, out var value)
                    ? value
                    : SeedStepOutcome.Exists();

                stepReports.Add(new SeedStepReport(step.Name, outcome.Status, outcome.Reason));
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

        private async Task<Result<SeedStepOutcome>> ExecuteStepAsync(
            ISeedStep step,
            int sequence,
            CancellationToken cancellationToken)
        {
            try
            {
                var result = await step.ExecuteAsync(cancellationToken);
                if (result.IsFailure)
                {
                    logger.LogError(
                        "Seed step {Step} failed at sequence {Sequence} with {ErrorCode}; later steps were not run. TraceId {TraceId} CorrelationId {CorrelationId}.",
                        step.Name,
                        sequence,
                        result.Error!.Code,
                        Activity.Current?.TraceId,
                        correlationIds?.CorrelationId);

                    return Result.Failure<SeedStepOutcome>(
                        SeedErrors.StepFailed(step.Name, result.Error!.Message));
                }

                logger.LogInformation(
                    "Seed step {Step} finished with outcome {Outcome}.",
                    step.Name,
                    result.Value.Status);

                return result;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    exception,
                    "Seed step {Step} failed unexpectedly at sequence {Sequence}. TraceId {TraceId} CorrelationId {CorrelationId}.",
                    step.Name,
                    sequence,
                    Activity.Current?.TraceId,
                    correlationIds?.CorrelationId);

                return Result.Failure<SeedStepOutcome>(
                    SeedErrors.StepFailed(step.Name, "An unexpected error occurred."));
            }
        }

        private async Task RollbackQuietlyAsync(ISeedCafeSession session)
        {
            try
            {
                await session.RollbackAsync(CancellationToken.None);
            }
            catch (Exception exception)
            {
                logger.LogError(
                    exception,
                    "The seed could not roll back the transaction. TraceId {TraceId} CorrelationId {CorrelationId}.",
                    Activity.Current?.TraceId,
                    correlationIds?.CorrelationId);
            }
        }

        private static Error CafesStepFailed(SeedCafeDefinition cafe, string stepName, Error error)
        {
            var reason = error.Message.Contains(cafe.Slug, StringComparison.Ordinal)
                ? error.Message
                : $"{cafe.Slug}: {error.Message}";

            return SeedErrors.StepFailed(stepName, reason);
        }

        private static SeedStepOutcome Merge(SeedStepOutcome? previous, SeedStepOutcome current)
        {
            if (previous is null)
            {
                return current;
            }

            if (previous.Status == SeedStepStatus.Created || current.Status == SeedStepStatus.Created)
            {
                return SeedStepOutcome.Created();
            }

            if (previous.Status == SeedStepStatus.Skipped && current.Status == SeedStepStatus.Skipped)
            {
                return SeedStepOutcome.Skipped(string.Join(
                    " ",
                    new[] { previous.Reason, current.Reason }
                        .Where(reason => !string.IsNullOrWhiteSpace(reason))
                        .Distinct(StringComparer.Ordinal)));
            }

            return current.Status == SeedStepStatus.Skipped ? current : previous;
        }
    }
}
