using System.Collections.Concurrent;
using CafeHub.Application.PushNotifications.Contracts;

namespace CafeHub.IntegrationTests
{
    public sealed class FakeWebPushSender : IWebPushSender
    {
        private readonly ConcurrentQueue<CapturedWebPush> sent = new();
        private readonly ConcurrentDictionary<string, byte> goneEndpoints = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, byte> failedEndpoints = new(StringComparer.Ordinal);
        private int throwOnSend;

        public IReadOnlyList<CapturedWebPush> Sent => [.. sent];

        public bool ThrowOnSend
        {
            get => Volatile.Read(ref throwOnSend) == 1;
            set => Volatile.Write(ref throwOnSend, value ? 1 : 0);
        }

        public void MarkGone(string endpoint) => goneEndpoints[endpoint] = 0;

        public void MarkFailed(string endpoint) => failedEndpoints[endpoint] = 0;

        public void Reset()
        {
            while (sent.TryDequeue(out _))
            {
            }

            goneEndpoints.Clear();
            failedEndpoints.Clear();
            ThrowOnSend = false;
        }

        public Task<WebPushSendStatus> SendAsync(
            PushDeliverySubscription subscription,
            string payload,
            CancellationToken cancellationToken)
        {
            sent.Enqueue(new CapturedWebPush(subscription.Id, subscription.Endpoint, payload));
            if (ThrowOnSend)
            {
                throw new InvalidOperationException("Fake push sender failure.");
            }

            if (goneEndpoints.ContainsKey(subscription.Endpoint))
            {
                return Task.FromResult(WebPushSendStatus.Gone);
            }

            if (failedEndpoints.ContainsKey(subscription.Endpoint))
            {
                return Task.FromResult(WebPushSendStatus.Failed);
            }

            return Task.FromResult(WebPushSendStatus.Delivered);
        }

        public async Task<CapturedWebPush> WaitForAsync(
            Func<CapturedWebPush, bool> predicate,
            TimeSpan? timeout = null)
        {
            var deadline = DateTimeOffset.UtcNow + (timeout ?? TimeSpan.FromSeconds(20));
            while (DateTimeOffset.UtcNow < deadline)
            {
                var match = Sent.FirstOrDefault(predicate);
                if (match is not null)
                {
                    return match;
                }

                await Task.Delay(50);
            }

            throw new TimeoutException("The fake push sender did not receive the expected push notification.");
        }
    }

    public sealed record CapturedWebPush(Guid SubscriptionId, string Endpoint, string Payload);
}
