using CafeHub.Application.Upgrades;
using CafeHub.Infrastructure.Upgrades;
using Microsoft.Extensions.Configuration;

namespace CafeHub.UnitTests.Upgrades.Domain
{
    public sealed class TenantSchemaReconciliationOptionsTests
    {
        private static IConfiguration CreateConfiguration(Dictionary<string, string?> settings)
        {
            var prefixed = settings.ToDictionary(
                pair => $"{TenantSchemaReconciliationConfigurationKeys.SectionName}:{pair.Key}",
                pair => pair.Value);

            return new ConfigurationBuilder()
                .AddInMemoryCollection(prefixed)
                .Build();
        }

        [Fact]
        public void Validate_AcceptsDefaultsAndKeepsTheReconcilerDisabled()
        {
            var options = new TenantSchemaReconciliationOptions();

            Assert.False(options.Enabled);
            Assert.Equal(300, options.IntervalSeconds);
            Assert.Equal(10, options.MaxRunsPerTick);
            Assert.Empty(options.Validate());
        }

        [Theory]
        [InlineData(0)]
        [InlineData(29)]
        [InlineData(86401)]
        [InlineData(-1)]
        public void Validate_RejectsAnIntervalOutsideRange(int intervalSeconds)
        {
            var options = new TenantSchemaReconciliationOptions { IntervalSeconds = intervalSeconds };

            var problems = options.Validate();

            Assert.Contains(problems, problem =>
                problem.Contains("IntervalSeconds", StringComparison.Ordinal));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(101)]
        [InlineData(-1)]
        public void Validate_RejectsACapOutsideRange(int maxRunsPerTick)
        {
            var options = new TenantSchemaReconciliationOptions { MaxRunsPerTick = maxRunsPerTick };

            var problems = options.Validate();

            Assert.Contains(problems, problem =>
                problem.Contains("MaxRunsPerTick", StringComparison.Ordinal));
        }

        [Fact]
        public void Bind_WithValidSettings_ReturnsBoundValues()
        {
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [TenantSchemaReconciliationConfigurationKeys.EnabledKey] = "true",
                [TenantSchemaReconciliationConfigurationKeys.IntervalSecondsKey] = "600",
                [TenantSchemaReconciliationConfigurationKeys.MaxRunsPerTickKey] = "25",
            });

            var options = TenantSchemaReconciliationOptionsBinder.Bind(configuration);

            Assert.True(options.Enabled);
            Assert.Equal(600, options.IntervalSeconds);
            Assert.Equal(25, options.MaxRunsPerTick);
            Assert.Equal(TimeSpan.FromSeconds(600), options.Interval);
        }

        [Fact]
        public void Bind_WithMissingSection_AppliesDefaults()
        {
            var configuration = new ConfigurationBuilder().Build();

            var options = TenantSchemaReconciliationOptionsBinder.Bind(configuration);

            Assert.False(options.Enabled);
            Assert.Equal(300, options.IntervalSeconds);
            Assert.Equal(10, options.MaxRunsPerTick);
        }

        [Theory]
        [InlineData("0")]
        [InlineData("ten")]
        public void Bind_WithInvalidInterval_Throws(string intervalSeconds)
        {
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [TenantSchemaReconciliationConfigurationKeys.IntervalSecondsKey] = intervalSeconds,
            });

            Assert.Throws<InvalidOperationException>(() =>
                TenantSchemaReconciliationOptionsBinder.Bind(configuration));
        }

        [Theory]
        [InlineData("0")]
        [InlineData("101")]
        public void Bind_WithInvalidCap_Throws(string maxRunsPerTick)
        {
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [TenantSchemaReconciliationConfigurationKeys.MaxRunsPerTickKey] = maxRunsPerTick,
            });

            Assert.Throws<InvalidOperationException>(() =>
                TenantSchemaReconciliationOptionsBinder.Bind(configuration));
        }
    }
}
