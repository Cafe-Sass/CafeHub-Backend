namespace CafeHub.Domain.Tenants
{
    public sealed class PromoBanner
    {
        public const int MaximumTitleLength = 64;
        public const int MaximumTextLength = 140;
        public const int MaximumImageKeyLength = 512;
        public const int MaximumActiveBanners = 10;

        private PromoBanner()
        {
        }

        public Guid Id { get; private set; }

        public string Title { get; private set; } = string.Empty;

        public string Text { get; private set; } = string.Empty;

        public string ImageMediaKey { get; private set; } = string.Empty;

        public DateTimeOffset? StartsAt { get; private set; }

        public DateTimeOffset? EndsAt { get; private set; }

        public int SortOrder { get; private set; }

        public PromoBannerStatus Status { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public DateTimeOffset UpdatedAt { get; private set; }

        public Guid? CreatedBy { get; private set; }

        public Guid? UpdatedBy { get; private set; }

        public static PromoBanner Create(
            Guid id,
            string title,
            string text,
            string imageMediaKey,
            DateTimeOffset? startsAt,
            DateTimeOffset? endsAt,
            int sortOrder,
            DateTimeOffset now,
            Guid actorId)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("The banner id is required.", nameof(id));
            }

            if (actorId == Guid.Empty)
            {
                throw new ArgumentException("The banner actor is required.", nameof(actorId));
            }

            var (validatedStartsAt, validatedEndsAt) = ValidateWindow(startsAt, endsAt);

            return new PromoBanner
            {
                Id = id,
                Title = ValidateTitle(title),
                Text = ValidateText(text),
                ImageMediaKey = ValidateImageKey(imageMediaKey),
                StartsAt = validatedStartsAt,
                EndsAt = validatedEndsAt,
                SortOrder = ValidateSortOrder(sortOrder),
                Status = PromoBannerStatus.Active,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actorId,
                UpdatedBy = actorId,
            };
        }

        public bool Update(
            string title,
            string text,
            DateTimeOffset? startsAt,
            DateTimeOffset? endsAt,
            DateTimeOffset now,
            Guid actorId)
        {
            var validatedTitle = ValidateTitle(title);
            var validatedText = ValidateText(text);
            var (validatedStartsAt, validatedEndsAt) = ValidateWindow(startsAt, endsAt);
            if (Title == validatedTitle
                && Text == validatedText
                && StartsAt == validatedStartsAt
                && EndsAt == validatedEndsAt)
            {
                return false;
            }

            Title = validatedTitle;
            Text = validatedText;
            StartsAt = validatedStartsAt;
            EndsAt = validatedEndsAt;
            Touch(now, actorId);
            return true;
        }

        public bool ChangeStatus(PromoBannerStatus status, DateTimeOffset now, Guid actorId)
        {
            if (!Enum.IsDefined(status))
            {
                throw new ArgumentOutOfRangeException(nameof(status));
            }

            if (Status == status)
            {
                return false;
            }

            Status = status;
            Touch(now, actorId);
            return true;
        }

        public bool SetSortOrder(int sortOrder, DateTimeOffset now, Guid actorId)
        {
            var validated = ValidateSortOrder(sortOrder);
            if (SortOrder == validated)
            {
                return false;
            }

            SortOrder = validated;
            Touch(now, actorId);
            return true;
        }

        public static bool IsValidTitle(string? title)
        {
            var trimmed = title?.Trim();
            return !string.IsNullOrEmpty(trimmed)
                && trimmed.Length <= MaximumTitleLength
                && !trimmed.Any(char.IsControl);
        }

        public static bool IsValidText(string? text)
        {
            var trimmed = text?.Trim();
            return !string.IsNullOrEmpty(trimmed)
                && trimmed.Length <= MaximumTextLength
                && !trimmed.Any(char.IsControl);
        }

        public static bool IsValidWindow(DateTimeOffset? startsAt, DateTimeOffset? endsAt) =>
            startsAt is null || endsAt is null || endsAt > startsAt;

        private static string ValidateTitle(string title)
        {
            if (!IsValidTitle(title))
            {
                throw new ArgumentException(
                    "The banner title must be between 1 and 64 characters after trimming, with no control characters.",
                    nameof(title));
            }

            return title.Trim();
        }

        private static string ValidateText(string text)
        {
            if (!IsValidText(text))
            {
                throw new ArgumentException(
                    "The banner text must be between 1 and 140 characters after trimming, with no control characters.",
                    nameof(text));
            }

            return text.Trim();
        }

        private static string ValidateImageKey(string imageMediaKey)
        {
            if (string.IsNullOrWhiteSpace(imageMediaKey) || imageMediaKey.Length > MaximumImageKeyLength)
            {
                throw new ArgumentException("The banner image media key is invalid.", nameof(imageMediaKey));
            }

            return imageMediaKey;
        }

        private static (DateTimeOffset? StartsAt, DateTimeOffset? EndsAt) ValidateWindow(
            DateTimeOffset? startsAt, DateTimeOffset? endsAt)
        {
            if (!IsValidWindow(startsAt, endsAt))
            {
                throw new ArgumentException("The banner end must be after its start.", nameof(endsAt));
            }

            return (startsAt, endsAt);
        }

        private static int ValidateSortOrder(int sortOrder)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(sortOrder);
            return sortOrder;
        }

        private void Touch(DateTimeOffset now, Guid actorId)
        {
            UpdatedAt = now;
            UpdatedBy = actorId;
        }
    }
}
