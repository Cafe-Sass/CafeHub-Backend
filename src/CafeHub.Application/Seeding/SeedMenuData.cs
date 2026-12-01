using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Seeding
{
    public sealed record SeedCategoryDefinition(string Name, string? ParentName, int SortOrder);

    public sealed record SeedSizeDefinition(string Name, decimal Price, bool IsDefault);

    public sealed record SeedAddonDefinition(string Name, decimal Price);

    public sealed record SeedProductDefinition(
        string CategoryName,
        string Name,
        string? Description,
        ProductKind Kind,
        bool Caffeine,
        int PreparationMinutes,
        int SortOrder,
        string StationName,
        IReadOnlyList<SeedSizeDefinition> Sizes,
        IReadOnlyList<SeedAddonDefinition> Addons,
        IReadOnlyList<string> Tags);

    public static class SeedMenuData
    {
        public static IReadOnlyList<SeedCategoryDefinition> Categories { get; } =
        [
            new SeedCategoryDefinition("Drinks", null, 1),
            new SeedCategoryDefinition("Hot Coffee", "Drinks", 1),
            new SeedCategoryDefinition("Cold Coffee", "Drinks", 2),
            new SeedCategoryDefinition("Tea", "Drinks", 3),
            new SeedCategoryDefinition("Food", null, 2),
            new SeedCategoryDefinition("Sandwiches", "Food", 1),
            new SeedCategoryDefinition("Desserts", "Food", 2),
        ];

        private static readonly IReadOnlyList<SeedAddonDefinition> DrinkAddons =
        [
            new SeedAddonDefinition("Extra Shot", 10m),
            new SeedAddonDefinition("Oat Milk", 12m),
            new SeedAddonDefinition("Vanilla Syrup", 8m),
        ];

        private static readonly IReadOnlyList<SeedAddonDefinition> FoodAddons =
        [
            new SeedAddonDefinition("Extra Cheese", 10m),
        ];

        public static IReadOnlyList<SeedProductDefinition> Products { get; } =
        [
            Drink("Hot Coffee", "Espresso", 45m, true, 3, 1, "hot", "classic"),
            Drink("Hot Coffee", "Americano", 55m, true, 3, 2, "hot", "classic"),
            Drink("Hot Coffee", "Latte", 70m, true, 4, 3, "hot", "milk", "best-seller"),
            Drink("Hot Coffee", "Cappuccino", 70m, true, 4, 4, "hot", "milk"),
            Drink("Hot Coffee", "Flat White", 75m, true, 4, 5, "hot", "milk"),
            Drink("Hot Coffee", "Mocha", 80m, true, 5, 6, "hot", "chocolate"),
            Drink("Hot Coffee", "Turkish Coffee", 50m, true, 4, 7, "hot", "classic"),
            Drink("Cold Coffee", "Iced Latte", 75m, true, 4, 1, "iced", "milk", "best-seller"),
            Drink("Cold Coffee", "Iced Americano", 60m, true, 4, 2, "iced"),
            Drink("Cold Coffee", "Cold Brew", 80m, true, 4, 3, "iced", "new"),
            Drink("Cold Coffee", "Caramel Frappe", 90m, true, 6, 4, "iced", "sweet"),
            Drink("Cold Coffee", "Iced Mocha", 85m, true, 6, 5, "iced", "chocolate"),
            Drink("Tea", "English Breakfast", 45m, true, 4, 1, "hot", "classic"),
            Drink("Tea", "Green Tea", 45m, true, 4, 2, "hot", "light"),
            Drink("Tea", "Mint Tea", 40m, false, 4, 3, "hot", "herbal"),
            Drink("Tea", "Hibiscus", 45m, false, 4, 4, "iced", "herbal"),
            Food("Sandwiches", "Club Sandwich", 120m, 12, 1, "best-seller"),
            Food("Sandwiches", "Grilled Cheese", 90m, 8, 2, "vegetarian"),
            Food("Sandwiches", "Chicken Panini", 130m, 12, 3),
            Food("Sandwiches", "Falafel Wrap", 85m, 8, 4, "vegan"),
            Food("Desserts", "Cheesecake", 95m, 3, 1, "best-seller"),
            Food("Desserts", "Chocolate Cake", 90m, 3, 2, "chocolate"),
            Food("Desserts", "Croissant", 60m, 3, 3, "baked"),
            Food("Desserts", "Muffin", 55m, 3, 4, "baked"),
            Food("Desserts", "Brownie", 70m, 3, 5, "chocolate"),
        ];

        private static SeedProductDefinition Drink(
            string category,
            string name,
            decimal price,
            bool caffeine,
            int preparationMinutes,
            int sortOrder,
            params string[] tags)
        {
            return new SeedProductDefinition(
                category,
                name,
                null,
                ProductKind.Drink,
                caffeine,
                preparationMinutes,
                sortOrder,
                "Bar",
                [
                    new SeedSizeDefinition("Small", price, true),
                    new SeedSizeDefinition("Medium", decimal.Round(price * 1.25m, 2), false),
                    new SeedSizeDefinition("Large", decimal.Round(price * 1.5m, 2), false),
                ],
                DrinkAddons,
                tags);
        }

        private static SeedProductDefinition Food(
            string category,
            string name,
            decimal price,
            int preparationMinutes,
            int sortOrder,
            params string[] tags)
        {
            return new SeedProductDefinition(
                category,
                name,
                null,
                ProductKind.Food,
                false,
                preparationMinutes,
                sortOrder,
                "Kitchen",
                [new SeedSizeDefinition("Regular", price, true)],
                FoodAddons,
                tags);
        }
    }
}
