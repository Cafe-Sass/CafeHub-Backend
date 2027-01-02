using CafeHub.Application.Abstractions.Results;

namespace CafeHub.Application.Media.Contracts
{
    public sealed record MediaUploadUrlRequest(
        MediaKey Key,
        Guid UploadId,
        Guid TenantId,
        string TenantSlug,
        string Method,
        string ContentType,
        long MaxBytes,
        DateTimeOffset ExpiresAt);

    public sealed record MediaUploadUrl(
        string Url,
        string Method,
        IReadOnlyDictionary<string, string> Headers);
}
