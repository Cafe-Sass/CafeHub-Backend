using System.Diagnostics.Metrics;
using CafeHub.Application.Abstractions.Metrics;

namespace CafeHub.Infrastructure.Metrics
{
    public sealed class ApplicationMetrics : IApplicationMetrics
    {
        public const string MeterName = "CafeHub";

        private const string OutcomeTag = "outcome";

        private const string KindTag = "kind";

        private static readonly Meter Meter = new(MeterName);
        private static readonly Counter<long> OrdersSubmittedCounter = Meter.CreateCounter<long>(
            "cafehub.orders.submitted", "{order}", "Orders persisted for a branch.");
        private static readonly Counter<long> OrdersExpiredCounter = Meter.CreateCounter<long>(
            "cafehub.orders.expired", "{order}", "Pending orders closed by the response deadline.");
        private static readonly Counter<long> PaymentsConfirmedCounter = Meter.CreateCounter<long>(
            "cafehub.payments.confirmed", "{payment}", "Payments moved to Confirmed.");
        private static readonly Counter<long> PrintJobsFailedCounter = Meter.CreateCounter<long>(
            "cafehub.print_jobs.failed", "{job}", "Print jobs reported failed by a connector.");
        private static readonly Counter<long> NotificationsFailedCounter = Meter.CreateCounter<long>(
            "cafehub.notifications.failed", "{attempt}", "Notification attempts recorded as failed or abandoned.");
        private static readonly Counter<long> TenantUpgradesCompletedCounter = Meter.CreateCounter<long>(
            "cafehub.tenant_upgrades.completed", "{run}", "Tenant schema upgrade runs that finished.");
        private static readonly Histogram<double> OrderDecisionDurationHistogram = Meter.CreateHistogram<double>(
            "cafehub.orders.decision.duration", "ms", "Time from order submission to the staff decision.");

        public void OrderSubmitted() => OrdersSubmittedCounter.Add(1);

        public void OrdersExpired(int count)
        {
            if (count > 0)
            {
                OrdersExpiredCounter.Add(count);
            }
        }

        public void PaymentConfirmed() => PaymentsConfirmedCounter.Add(1);

        public void PrintJobFailed(string failureCode) =>
            PrintJobsFailedCounter.Add(1, new KeyValuePair<string, object?>(KindTag, failureCode));

        public void NotificationFailed(string kind) =>
            NotificationsFailedCounter.Add(1, new KeyValuePair<string, object?>(KindTag, kind));

        public void TenantUpgradeCompleted(string outcome) =>
            TenantUpgradesCompletedCounter.Add(1, new KeyValuePair<string, object?>(OutcomeTag, outcome));

        public void OrderDecisionRecorded(string outcome, TimeSpan decisionTime) =>
            OrderDecisionDurationHistogram.Record(
                decisionTime.TotalMilliseconds,
                new KeyValuePair<string, object?>(OutcomeTag, outcome));
    }
}
