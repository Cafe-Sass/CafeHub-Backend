using System.Diagnostics.Metrics;
using System.Runtime.CompilerServices;
using CafeHub.Infrastructure.Metrics;

namespace CafeHub.UnitTests.Metrics
{
    public sealed class ApplicationMetricsTests
    {
        [Fact]
        public void EveryInstrumentIsEmittedOnTheCafeHubMeter()
        {
            using var collector = new MetricCollector();
            var metrics = new ApplicationMetrics();

            metrics.OrderSubmitted();
            metrics.OrdersExpired(3);
            metrics.PaymentConfirmed();
            metrics.PrintJobFailed("PaperOut");
            metrics.NotificationFailed("TenantReady");
            metrics.TenantUpgradeCompleted("succeeded");
            metrics.OrderDecisionRecorded("accepted", TimeSpan.FromMinutes(1));

            Assert.All(collector.Measurements, measurement => Assert.Equal("CafeHub", measurement.Meter));
            string[] expected =
            [
                "cafehub.notifications.failed",
                "cafehub.orders.decision.duration",
                "cafehub.orders.expired",
                "cafehub.orders.submitted",
                "cafehub.payments.confirmed",
                "cafehub.print_jobs.failed",
                "cafehub.tenant_upgrades.completed",
            ];
            Assert.Equal(
                expected,
                collector.Measurements
                    .Select(measurement => measurement.Name)
                    .Distinct()
                    .OrderBy(name => name, StringComparer.Ordinal));
        }

        [Theory]
        [InlineData("cafehub.orders.submitted", "{order}")]
        [InlineData("cafehub.orders.expired", "{order}")]
        [InlineData("cafehub.payments.confirmed", "{payment}")]
        [InlineData("cafehub.print_jobs.failed", "{job}")]
        [InlineData("cafehub.notifications.failed", "{attempt}")]
        [InlineData("cafehub.tenant_upgrades.completed", "{run}")]
        public void EachCounterIsALongCounterWithItsDocumentedUnit(string name, string unit)
        {
            using var collector = new MetricCollector();
            RuntimeHelpers.RunClassConstructor(typeof(ApplicationMetrics).TypeHandle);
            _ = new ApplicationMetrics();

            var instrument = Assert.Single(collector.Instruments, candidate => candidate.Name == name);
            Assert.IsType<Counter<long>>(instrument);
            Assert.Equal(unit, instrument.Unit);
        }

        [Fact]
        public void TheOrderDecisionTimeIsAMillisecondHistogramWithItsOutcome()
        {
            using var collector = new MetricCollector();
            var metrics = new ApplicationMetrics();

            metrics.OrderDecisionRecorded("rejected", TimeSpan.FromSeconds(30));

            var instrument = Assert.Single(
                collector.Instruments,
                candidate => candidate.Name == "cafehub.orders.decision.duration");
            Assert.IsType<Histogram<double>>(instrument);
            Assert.Equal("ms", instrument.Unit);
            var measurement = collector.Single("cafehub.orders.decision.duration");
            Assert.Equal(30000, measurement.Value);
            Assert.Equal("rejected", measurement.Tags["outcome"]);
        }

        [Fact]
        public void TagsCarryOnlyTheDocumentedClosedSetsAndNoTenantOrPersonalData()
        {
            using var collector = new MetricCollector();
            var metrics = new ApplicationMetrics();

            metrics.OrderSubmitted();
            metrics.OrdersExpired(2);
            metrics.PaymentConfirmed();
            metrics.PrintJobFailed("PayloadRejected");
            metrics.NotificationFailed("RenewalRequested");
            metrics.TenantUpgradeCompleted("failed");
            metrics.OrderDecisionRecorded("accepted", TimeSpan.FromSeconds(5));

            var allowedValues = new Dictionary<string, string[]>
            {
                ["kind"] =
                [
                    "InventoryAlert",
                    "PaperOut",
                    "PayloadRejected",
                    "PrinterOffline",
                    "RenewalRequested",
                    "TenantReady",
                    "Unknown",
                ],
                ["outcome"] = ["accepted", "failed", "rejected", "succeeded"],
            };

            Assert.Equal(7, collector.Measurements.Count);
            foreach (var measurement in collector.Measurements)
            {
                foreach (var tag in measurement.Tags)
                {
                    Assert.True(
                        allowedValues.ContainsKey(tag.Key),
                        $"{measurement.Name} carries the unexpected tag {tag.Key}.");
                    Assert.Contains(Assert.IsType<string>(tag.Value), allowedValues[tag.Key]);
                }
            }
        }
    }
}
