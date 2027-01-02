namespace CafeHub.Application.Media
{
    public sealed record MediaUploadPolicy(long MaxBytes, TimeSpan UrlLifetime, int CleanupBatchSize);
}
