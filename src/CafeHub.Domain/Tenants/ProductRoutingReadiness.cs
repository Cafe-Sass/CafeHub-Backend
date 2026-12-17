namespace CafeHub.Domain.Tenants
{
    public sealed class ProductRoutingReadiness
    {
        private ProductRoutingReadiness() { }

        public bool Singleton { get; private init; }

        public static ProductRoutingReadiness Create(DateTimeOffset verifiedAt)
        {
            return new ProductRoutingReadiness
            {
                Singleton = true,
                VerifiedAt = verifiedAt,
            };
        }

        public DateTimeOffset VerifiedAt { get; private init; }
    }
}
