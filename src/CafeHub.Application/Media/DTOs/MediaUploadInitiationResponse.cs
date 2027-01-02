namespace CafeHub.Application.Media.DTOs
{
    public sealed record MediaUploadInitiationResponse(
        Guid UploadId,
        string UploadUrl,
        string Method,
        IReadOnlyDictionary<string, string> Headers,
        DateTimeOffset ExpiresAt,
        long MaxBytes);
}
