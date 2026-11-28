namespace CafeHub.Domain.Tenants
{
    public sealed class MenuImportSession
    {
        public const int MaximumMediaKeyLength = 512;
        public const int MaximumFailureCodeLength = 128;

        private MenuImportSession()
        {
        }

        public Guid Id { get; private set; }

        public string MediaKey { get; private set; } = string.Empty;

        public MenuImportSessionStatus Status { get; private set; }

        public string? FailureCode { get; private set; }

        public Guid CreatedBy { get; private set; }

        public Guid? AppliedBy { get; private set; }

        public DateTimeOffset? AppliedAt { get; private set; }

        public int CreatedCategoryCount { get; private set; }

        public int CreatedProductCount { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public DateTimeOffset UpdatedAt { get; private set; }

        public static MenuImportSession Create(Guid id, string mediaKey, Guid actorId, DateTimeOffset now)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("The import session id is required.", nameof(id));
            }

            if (actorId == Guid.Empty)
            {
                throw new ArgumentException("The import session actor is required.", nameof(actorId));
            }

            if (!IsValidMediaKey(mediaKey))
            {
                throw new ArgumentException("The media key is required.", nameof(mediaKey));
            }

            return new MenuImportSession
            {
                Id = id,
                MediaKey = mediaKey,
                Status = MenuImportSessionStatus.Uploaded,
                CreatedBy = actorId,
                CreatedAt = now,
                UpdatedAt = now,
            };
        }

        public void MarkExtracted(DateTimeOffset now)
        {
            EnsureReviewable();
            Status = MenuImportSessionStatus.Extracted;
            FailureCode = null;
            UpdatedAt = now;
        }

        public void MarkFailed(string failureCode, DateTimeOffset now)
        {
            EnsureReviewable();
            if (string.IsNullOrWhiteSpace(failureCode) || failureCode.Length > MaximumFailureCodeLength)
            {
                throw new ArgumentException("The failure code is invalid.", nameof(failureCode));
            }

            Status = MenuImportSessionStatus.Failed;
            FailureCode = failureCode;
            UpdatedAt = now;
        }

        public bool Discard(DateTimeOffset now)
        {
            if (Status == MenuImportSessionStatus.Discarded)
            {
                return false;
            }

            EnsureReviewable();
            Status = MenuImportSessionStatus.Discarded;
            UpdatedAt = now;
            return true;
        }

        public bool Apply(Guid actorId, int categoryCount, int productCount, DateTimeOffset now)
        {
            if (actorId == Guid.Empty)
            {
                throw new ArgumentException("The import session actor is required.", nameof(actorId));
            }

            ArgumentOutOfRangeException.ThrowIfNegative(categoryCount);
            ArgumentOutOfRangeException.ThrowIfNegative(productCount);

            if (Status != MenuImportSessionStatus.Extracted)
            {
                throw new InvalidOperationException("Only an extracted import session can be applied.");
            }

            Status = MenuImportSessionStatus.Applied;
            AppliedBy = actorId;
            AppliedAt = now;
            CreatedCategoryCount = categoryCount;
            CreatedProductCount = productCount;
            UpdatedAt = now;
            return true;
        }

        private void EnsureReviewable()
        {
            if (Status is MenuImportSessionStatus.Applied or MenuImportSessionStatus.Discarded)
            {
                throw new InvalidOperationException("The import session is no longer reviewable.");
            }
        }

        private static bool IsValidMediaKey(string? mediaKey) =>
            !string.IsNullOrWhiteSpace(mediaKey) && mediaKey.Length <= MaximumMediaKeyLength;
    }
}
