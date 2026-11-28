using Microsoft.AspNetCore.Http;

namespace CafeHub.WebApi.Controllers
{
    public sealed record CreatePromoBannerRequest(
        string Title,
        string Text,
        DateTimeOffset? StartsAt,
        DateTimeOffset? EndsAt,
        int SortOrder,
        IFormFile? Image);

    public sealed record UpdatePromoBannerRequest(
        string Title,
        string Text,
        DateTimeOffset? StartsAt,
        DateTimeOffset? EndsAt,
        string ConcurrencyToken);

    public sealed record ReorderPromoBannersRequest(IReadOnlyList<Guid> OrderedIds);

    public sealed record PromoBannerLifecycleRequest(string ConcurrencyToken);
}
