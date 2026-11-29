namespace CafeHub.Application.Abstractions.Metrics
{
    /// <summary>
    /// Operational counters and timings. Tags carry only values from closed sets such as an outcome or a kind;
    /// they never carry tenant identifiers, slugs, recipients, or other personal data.
    /// </summary>
    public interface IApplicationMetrics
    {
        void OrderSubmitted();

        void OrdersExpired(int count);

        void PaymentConfirmed();

        void PrintJobFailed(string failureCode);

        void NotificationFailed(string kind);

        void TenantUpgradeCompleted(string outcome);

        void OrderDecisionRecorded(string outcome, TimeSpan decisionTime);
    }
}
