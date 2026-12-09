using System.Text.Json.Serialization;

namespace CafeHub.Infrastructure.Menu
{
    internal sealed record MenuExtractionApiResponse(
        [property: JsonPropertyName("request_id")] string? RequestId,
        [property: JsonPropertyName("menu")] MenuExtractionApiMenu? Menu,
        [property: JsonPropertyName("reliability")] string? Reliability,
        [property: JsonPropertyName("truncated")] bool Truncated);

    internal sealed record MenuExtractionApiMenu(
        [property: JsonPropertyName("categories")] IReadOnlyList<MenuExtractionApiCategory>? Categories);

    internal sealed record MenuExtractionApiCategory(
        [property: JsonPropertyName("name_ar")] string? NameAr,
        [property: JsonPropertyName("name_en")] string? NameEn,
        [property: JsonPropertyName("items")] IReadOnlyList<MenuExtractionApiItem>? Items);

    internal sealed record MenuExtractionApiItem(
        [property: JsonPropertyName("name_ar")] string? NameAr,
        [property: JsonPropertyName("name_en")] string? NameEn,
        [property: JsonPropertyName("price")] decimal? Price,
        [property: JsonPropertyName("variants")] Dictionary<string, decimal?>? Variants);
}
