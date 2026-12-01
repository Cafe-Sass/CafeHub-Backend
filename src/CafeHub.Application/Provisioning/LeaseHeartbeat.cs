using CafeHub.Application.Abstractions.Results;
using Microsoft.Extensions.Logging;

namespace CafeHub.Application.Provisioning
{
    /// <summary>
    /// Renews the worker lease of a claimed job or upgrade run for as long as its owner executes it.
    /// </summary>
    public sealed class LeaseHeartbeat : IAsyncDisposable
    {
        private readonly Guid _claimId;
        private readonly string _workerId;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;
        private int _lost;
        private int _disposed;

        private LeaseHeartbeat(
            Guid claimId,
            string workerId,
            TimeSpan interval,
            TimeProvider timeProvider,
            Func<CancellationToken, Task<Result<bool>>> renewAsync,
            ILogger logger)
        {
            _claimId = claimId;
            _workerId = workerId;
            _loop = RunAsync(interval, timeProvider, renewAsync, logger);
        }

        public bool IsLost => Volatile.Read(ref _lost) == 1;

        public static LeaseHeartbeat Start(
            Guid claimId,
            string workerId,
            TimeSpan interval,
            TimeProvider timeProvider,
            Func<CancellationToken, Task<Result<bool>>> renewAsync,
            ILogger logger)
        {
            if (interval <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(interval), "The renewal interval must be positive.");
            }

            ArgumentNullException.ThrowIfNull(timeProvider);
            ArgumentNullException.ThrowIfNull(renewAsync);
            ArgumentNullException.ThrowIfNull(logger);

            return new LeaseHeartbeat(claimId, workerId, interval, timeProvider, renewAsync, logger);
        }

        private async Task RunAsync(
            TimeSpan interval,
            TimeProvider timeProvider,
            Func<CancellationToken, Task<Result<bool>>> renewAsync,
            ILogger logger)
        {
            using var timer = new PeriodicTimer(interval, timeProvider);

            try
            {
                while (await timer.WaitForNextTickAsync(_stop.Token))
                {
                    try
                    {
                        var result = await renewAsync(_stop.Token);
                        if (result.IsFailure)
                        {
                            logger.LogWarning(
                                "worker.lease.renew.failed {ClaimId} {ErrorCode}",
                                _claimId,
                                result.Error!.Code);
                            continue;
                        }

                        if (!result.Value)
                        {
                            Volatile.Write(ref _lost, 1);
                            logger.LogWarning(
                                "worker.lease.lost {ClaimId} {WorkerId}",
                                _claimId,
                                _workerId);
                            return;
                        }
                    }
                    catch (OperationCanceledException) when (_stop.IsCancellationRequested)
                    {
                        return;
                    }
                    catch (Exception exception)
                    {
                        logger.LogWarning(
                            "worker.lease.renew.failed {ClaimId} {ExceptionType}",
                            _claimId,
                            exception.GetType().Name);
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
            {
                return;
            }

            await _stop.CancelAsync();

            try
            {
                await _loop;
            }
            catch (OperationCanceledException)
            {
            }

            _stop.Dispose();
        }
    }
}
