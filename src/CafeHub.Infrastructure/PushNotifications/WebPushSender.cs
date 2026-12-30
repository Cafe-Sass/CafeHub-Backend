using System.Net;
using CafeHub.Application.PushNotifications;
using CafeHub.Application.PushNotifications.Contracts;
using WebPush;

namespace CafeHub.Infrastructure.PushNotifications
{
    internal sealed class WebPushSender : IWebPushSender, IDisposable
    {
        private readonly WebPushClient? client;
        private readonly HttpClient? httpClient;

        public WebPushSender(WebPushOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            if (!options.IsEnabled
                || options.Subject is null
                || options.PublicKey is null
                || options.PrivateKey is null)
            {
                return;
            }

            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
            };
            httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            client = new WebPushClient(httpClient);
            client.SetVapidDetails(options.Subject, options.PublicKey, options.PrivateKey);
        }

        public async Task<WebPushSendStatus> SendAsync(
            PushDeliverySubscription subscription,
            string payload,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(subscription);
            if (client is null)
            {
                return WebPushSendStatus.Failed;
            }

            var pushSubscription = new WebPush.PushSubscription(
                subscription.Endpoint,
                subscription.P256dh,
                subscription.Auth);
            try
            {
                await client.SendNotificationAsync(
                    pushSubscription,
                    payload,
                    cancellationToken: cancellationToken);
                return WebPushSendStatus.Delivered;
            }
            catch (WebPushException exception) when (exception.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                return WebPushSendStatus.Gone;
            }
            catch (WebPushException)
            {
                return WebPushSendStatus.Failed;
            }
            catch (HttpRequestException)
            {
                return WebPushSendStatus.Failed;
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return WebPushSendStatus.Failed;
            }
        }

        public void Dispose() => httpClient?.Dispose();
    }
}
