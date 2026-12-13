using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Orders
{
    public sealed record OrderCatalog(IReadOnlyList<OrderCatalogProduct> Products)
    {
        public OrderCatalogProduct? FindProduct(Guid productId) =>
            Products.FirstOrDefault(product => product.Id == productId);
    }

    /// <summary>
    /// <paramref name="AssignedStationId"/> is the branch assignment (preferred routing);
    /// <paramref name="StationId"/> is the legacy scalar kept for rows not yet migrated.
    /// </summary>
    public sealed record OrderCatalogProduct(
        Guid Id,
        string Name,
        Guid? StationId,
        ProductStatus Status,
        bool IsVisible,
        bool IsAvailableInBranch,
        IReadOnlyList<OrderCatalogSize> Sizes,
        IReadOnlyList<OrderCatalogAddon> Addons,
        Guid? AssignedStationId = null)
    {
        public OrderCatalogSize? FindSize(Guid sizeId) =>
            Sizes.FirstOrDefault(size => size.Id == sizeId);

        public OrderCatalogAddon? FindAddon(Guid addonId) =>
            Addons.FirstOrDefault(addon => addon.Id == addonId);
    }

    public sealed record OrderCatalogSize(Guid Id, string Name, decimal Price);

    public sealed record OrderCatalogAddon(Guid Id, string Name, decimal Price);
}
