using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Seeding
{
    public sealed record SeedInventoryDefinition(
        string Key,
        string Name,
        InventoryUnit Unit,
        decimal LowStockThreshold,
        bool TracksExpiry,
        int NearExpiryDays,
        decimal InitialQuantity,
        bool NearExpiry,
        bool LowStock);

    public static class SeedInventoryData
    {
        public static IReadOnlyList<SeedInventoryDefinition> Items { get; } =
        [
            new SeedInventoryDefinition("beans", "Coffee Beans", InventoryUnit.Kg, 2m, true, 30, 12m, false, false),
            new SeedInventoryDefinition("milk", "Milk", InventoryUnit.L, 5m, true, 5, 20m, true, false),
            new SeedInventoryDefinition("sugar", "Sugar", InventoryUnit.Kg, 2m, false, 30, 10m, false, false),
            new SeedInventoryDefinition("cups", "Takeaway Cups", InventoryUnit.Pack, 10m, false, 30, 8m, false, true),
            new SeedInventoryDefinition("chocolate", "Chocolate", InventoryUnit.Kg, 1m, true, 30, 6m, false, false),
            new SeedInventoryDefinition("croissant", "Croissant", InventoryUnit.Piece, 6m, true, 3, 18m, true, false),
        ];
    }
}
