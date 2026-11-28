namespace CafeHub.Domain.Tenants
{
    public sealed class MenuImportDraftItem
    {
        public const int MaximumCategoryNameLength = MenuCategory.MaximumNameLength;
        public const int MaximumSizeNameLength = ProductSize.MaximumNameLength;
        public const int MaximumValidationErrorsLength = 2000;

        private MenuImportDraftItem()
        {
        }

        public Guid Id { get; private set; }

        public Guid SessionId { get; private set; }

        public string? CategoryName { get; private set; }

        public string? ParentCategoryName { get; private set; }

        public string? ProductName { get; private set; }

        public string? SizeName { get; private set; }

        public decimal? Price { get; private set; }

        public MenuImportDraftItemStatus Status { get; private set; }

        public string? ValidationErrors { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public DateTimeOffset UpdatedAt { get; private set; }

        public static MenuImportDraftItem Create(
            Guid id,
            Guid sessionId,
            string? categoryName,
            string? parentCategoryName,
            string? productName,
            string? sizeName,
            decimal? price,
            string? validationErrors,
            DateTimeOffset now)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("The draft item id is required.", nameof(id));
            }

            if (sessionId == Guid.Empty)
            {
                throw new ArgumentException("The draft item session is required.", nameof(sessionId));
            }

            if (price is { } value && !ProductSize.IsValidPrice(value))
            {
                throw new ArgumentOutOfRangeException(nameof(price), "The draft price is out of range.");
            }

            ValidateErrors(validationErrors);

            return new MenuImportDraftItem
            {
                Id = id,
                SessionId = sessionId,
                CategoryName = NormalizeName(categoryName, MaximumCategoryNameLength, nameof(categoryName)),
                ParentCategoryName = NormalizeName(parentCategoryName, MaximumCategoryNameLength, nameof(parentCategoryName)),
                ProductName = NormalizeName(productName, Product.MaximumNameLength, nameof(productName)),
                SizeName = NormalizeName(sizeName, MaximumSizeNameLength, nameof(sizeName)),
                Price = price,
                Status = MenuImportDraftItemStatus.Active,
                ValidationErrors = validationErrors,
                CreatedAt = now,
                UpdatedAt = now,
            };
        }

        public bool Update(
            string? categoryName,
            string? parentCategoryName,
            string? productName,
            string? sizeName,
            decimal? price,
            string? validationErrors,
            DateTimeOffset now)
        {
            if (Status != MenuImportDraftItemStatus.Active)
            {
                throw new InvalidOperationException("Only an active draft item can be edited.");
            }

            if (price is { } value && !ProductSize.IsValidPrice(value))
            {
                throw new ArgumentOutOfRangeException(nameof(price), "The draft price is out of range.");
            }

            ValidateErrors(validationErrors);

            CategoryName = NormalizeName(categoryName, MaximumCategoryNameLength, nameof(categoryName));
            ParentCategoryName = NormalizeName(parentCategoryName, MaximumCategoryNameLength, nameof(parentCategoryName));
            ProductName = NormalizeName(productName, Product.MaximumNameLength, nameof(productName));
            SizeName = NormalizeName(sizeName, MaximumSizeNameLength, nameof(sizeName));
            Price = price;
            ValidationErrors = validationErrors;
            UpdatedAt = now;
            return true;
        }

        public bool Remove(DateTimeOffset now)
        {
            if (Status == MenuImportDraftItemStatus.Removed)
            {
                return false;
            }

            if (Status != MenuImportDraftItemStatus.Active)
            {
                throw new InvalidOperationException("Only an active draft item can be removed.");
            }

            Status = MenuImportDraftItemStatus.Removed;
            UpdatedAt = now;
            return true;
        }

        public bool MarkApplied(DateTimeOffset now)
        {
            if (Status != MenuImportDraftItemStatus.Active)
            {
                throw new InvalidOperationException("Only an active draft item can be applied.");
            }

            Status = MenuImportDraftItemStatus.Applied;
            UpdatedAt = now;
            return true;
        }

        private static void ValidateErrors(string? validationErrors)
        {
            if (validationErrors is { Length: 0 } || validationErrors is { Length: > MaximumValidationErrorsLength })
            {
                throw new ArgumentException("The validation errors text is invalid.", nameof(validationErrors));
            }
        }

        private static string? NormalizeName(string? value, int maximumLength, string parameterName)
        {
            if (value is null)
            {
                return null;
            }

            var trimmed = value.Trim();
            if (trimmed.Length == 0)
            {
                return null;
            }

            if (trimmed.Length > maximumLength || trimmed.Contains('\0'))
            {
                throw new ArgumentException("The draft name is invalid.", parameterName);
            }

            return trimmed;
        }
    }
}
