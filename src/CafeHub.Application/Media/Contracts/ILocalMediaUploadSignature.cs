namespace CafeHub.Application.Media.Contracts
{
    public interface ILocalMediaUploadSignature
    {
        string Sign(
            Guid tenantId,
            Guid uploadId,
            string mediaKey,
            string method,
            string contentType,
            long maxBytes,
            DateTimeOffset expiresAt);

        bool Verify(
            Guid tenantId,
            Guid uploadId,
            string mediaKey,
            string method,
            string contentType,
            long maxBytes,
            DateTimeOffset expiresAt,
            string? signature);
    }
}
