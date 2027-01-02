namespace CafeHub.Domain.Tenants
{
    public sealed class MediaUpload
    {
        public const int MaximumKeyLength = 512;
        public const int MaximumPurposeLength = 64;
        public const int MaximumContentTypeLength = 128;
        public const int Sha256Length = 64;

        private MediaUpload()
        {
        }

        public Guid Id { get; private set; }

        public string TemporaryMediaKey { get; private set; } = string.Empty;

        public string FinalMediaKey { get; private set; } = string.Empty;

        public string Purpose { get; private set; } = string.Empty;

        public string ContentType { get; private set; } = string.Empty;

        public long MaxBytes { get; private set; }

        public MediaUploadStatus Status { get; private set; }

        public Guid CreatedBy { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public DateTimeOffset ExpiresAt { get; private set; }

        public DateTimeOffset? ConfirmedAt { get; private set; }

        public long? ConfirmedSizeBytes { get; private set; }

        public string? ConfirmedSha256 { get; private set; }

        public static MediaUpload Create(
            Guid id,
            string temporaryMediaKey,
            string finalMediaKey,
            string purpose,
            string contentType,
            long maxBytes,
            Guid createdBy,
            DateTimeOffset createdAt,
            DateTimeOffset expiresAt)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("The upload id is required.", nameof(id));
            }

            if (createdBy == Guid.Empty)
            {
                throw new ArgumentException("The upload creator is required.", nameof(createdBy));
            }

            if (!IsValidKey(temporaryMediaKey) || !IsValidKey(finalMediaKey)
                || string.Equals(temporaryMediaKey, finalMediaKey, StringComparison.Ordinal))
            {
                throw new ArgumentException("The upload requires two distinct valid media keys.");
            }

            if (string.IsNullOrWhiteSpace(purpose) || purpose.Length > MaximumPurposeLength)
            {
                throw new ArgumentException("The upload purpose is invalid.", nameof(purpose));
            }

            if (string.IsNullOrWhiteSpace(contentType) || contentType.Length > MaximumContentTypeLength)
            {
                throw new ArgumentException("The upload content type is invalid.", nameof(contentType));
            }

            if (maxBytes <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxBytes));
            }

            if (expiresAt <= createdAt)
            {
                throw new ArgumentException("The upload expiry must be after its creation.", nameof(expiresAt));
            }

            return new MediaUpload
            {
                Id = id,
                TemporaryMediaKey = temporaryMediaKey,
                FinalMediaKey = finalMediaKey,
                Purpose = purpose,
                ContentType = contentType,
                MaxBytes = maxBytes,
                Status = MediaUploadStatus.Pending,
                CreatedBy = createdBy,
                CreatedAt = createdAt,
                ExpiresAt = expiresAt,
            };
        }

        public void Confirm(long sizeBytes, string sha256, DateTimeOffset confirmedAt)
        {
            if (Status != MediaUploadStatus.Pending)
            {
                throw new InvalidOperationException("Only a pending upload can be confirmed.");
            }

            if (sizeBytes <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sizeBytes));
            }

            if (!IsValidSha256(sha256))
            {
                throw new ArgumentException("The confirmed hash must be a lower-case SHA-256 hex digest.", nameof(sha256));
            }

            Status = MediaUploadStatus.Confirmed;
            ConfirmedAt = confirmedAt;
            ConfirmedSizeBytes = sizeBytes;
            ConfirmedSha256 = sha256;
        }

        public void Reject(DateTimeOffset rejectedAt)
        {
            if (Status != MediaUploadStatus.Pending)
            {
                return;
            }

            if (rejectedAt < CreatedAt)
            {
                throw new ArgumentException("The rejection time cannot precede creation.", nameof(rejectedAt));
            }

            Status = MediaUploadStatus.Rejected;
        }

        private static bool IsValidKey(string? key) =>
            !string.IsNullOrWhiteSpace(key) && key.Length <= MaximumKeyLength;

        private static bool IsValidSha256(string? value) =>
            value is { Length: Sha256Length } && value.All(character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
    }
}
