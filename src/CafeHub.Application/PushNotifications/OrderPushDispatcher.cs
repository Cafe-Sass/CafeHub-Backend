using System.Threading.Channels;
using CafeHub.Application.PushNotifications.Contracts;

namespace CafeHub.Application.PushNotifications
{
    public sealed class OrderPushDispatcher : IOrderPushDispatcher
    {
        public const int Capacity = 1000;

        private readonly Channel<OrderPushDelivery> channel = Channel.CreateBounded<OrderPushDelivery>(
            new BoundedChannelOptions(Capacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
                SingleWriter = false,
            });

        public bool TryEnqueue(OrderPushDelivery delivery)
        {
            ArgumentNullException.ThrowIfNull(delivery);
            return channel.Writer.TryWrite(delivery);
        }

        public IAsyncEnumerable<OrderPushDelivery> ReadAllAsync(CancellationToken cancellationToken) =>
            channel.Reader.ReadAllAsync(cancellationToken);
    }
}
