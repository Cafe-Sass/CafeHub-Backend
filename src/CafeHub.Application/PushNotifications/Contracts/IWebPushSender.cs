namespace CafeHub.Application.PushNotifications.Contracts
{
    public interface IWebPushSender
    {
        Task<WebPushSendStatus> SendAsync(
            PushDeliverySubscription subscription,
            string payload,
            CancellationToken cancellationToken);
    }

    public enum WebPushSendStatus
    {
        Delivered,
        Gone,
        Failed,
    }
}
