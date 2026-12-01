using CafeHub.Application.Upgrades;
using CafeHub.Application.Upgrades.Contracts;
using CafeHub.Infrastructure.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CafeHub.UnitTests.Upgrades.Domain
{
    public sealed class TenantSchemaReconciliationWorkerTests
    {
        private sealed class FakeRunner : ITenantSchemaReconciliationRunner
        {
            public int RunCount { get; private set; }
            public Exception? FailureToThrow { get; set; }

            public Task RunOnceAsync(CancellationToken cancellationToken)
            {
                RunCount++;

                if (FailureToThrow is not null)
                {
                    throw FailureToThrow;
                }

                return Task.CompletedTask;
            }
        }

        private sealed class FakeLogger : ILogger<TenantSchemaReconciliationWorker>
        {
            public List<string> Messages { get; } = [];

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                Messages.Add(formatter(state, exception)!);
            }
        }

        private sealed class ScopeFactoryStub : IServiceScopeFactory
        {
            private readonly FakeRunner _runner;

            public ScopeFactoryStub(FakeRunner runner)
            {
                _runner = runner;
            }

            public IServiceScope CreateScope() => new ServiceScopeStub(_runner);
        }

        private sealed class ServiceScopeStub : IServiceScope
        {
            public ServiceScopeStub(FakeRunner runner)
            {
                ServiceProvider = new ServiceProviderStub(runner);
            }

            public IServiceProvider ServiceProvider { get; }

            public void Dispose()
            {
            }
        }

        private sealed class ServiceProviderStub : IServiceProvider
        {
            private readonly FakeRunner _runner;

            public ServiceProviderStub(FakeRunner runner)
            {
                _runner = runner;
            }

            public object? GetService(Type serviceType)
            {
                return serviceType == typeof(ITenantSchemaReconciliationRunner) ? _runner : null;
            }
        }

        private static TenantSchemaReconciliationWorker CreateWorker(
            FakeRunner runner,
            TenantSchemaReconciliationOptions options,
            FakeLogger logger)
        {
            return new TenantSchemaReconciliationWorker(
                new ScopeFactoryStub(runner),
                options,
                logger);
        }

        [Fact]
        public async Task Worker_DoesNotRunWhenDisabled()
        {
            var runner = new FakeRunner();
            var worker = CreateWorker(runner, new TenantSchemaReconciliationOptions(), new FakeLogger());

            await worker.ExecuteOnceAsync(CancellationToken.None);

            Assert.Equal(0, runner.RunCount);
        }

        [Fact]
        public async Task Worker_RunsOneReconciliationPassWhenEnabled()
        {
            var runner = new FakeRunner();
            var worker = CreateWorker(
                runner,
                new TenantSchemaReconciliationOptions { Enabled = true },
                new FakeLogger());

            await worker.ExecuteOnceAsync(CancellationToken.None);

            Assert.Equal(1, runner.RunCount);
        }

        [Fact]
        public async Task Worker_ContinuesAfterAPassFailureAndLogsOnlyTheExceptionType()
        {
            var runner = new FakeRunner { FailureToThrow = new InvalidOperationException("boom") };
            var logger = new FakeLogger();
            var worker = CreateWorker(
                runner,
                new TenantSchemaReconciliationOptions { Enabled = true },
                logger);

            await worker.ExecuteOnceAsync(CancellationToken.None);

            Assert.Equal(1, runner.RunCount);
            Assert.Contains(logger.Messages, message =>
                message.Contains("InvalidOperationException", StringComparison.Ordinal));
            Assert.DoesNotContain(logger.Messages, message =>
                message.Contains("password", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("connection", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("secret", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public async Task Worker_StopsBeforeARunWhenTheHostIsAlreadyCancelled()
        {
            var runner = new FakeRunner();
            var worker = CreateWorker(
                runner,
                new TenantSchemaReconciliationOptions { Enabled = true },
                new FakeLogger());
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            await worker.ExecuteOnceAsync(cancellation.Token);

            Assert.Equal(0, runner.RunCount);
        }
    }
}
