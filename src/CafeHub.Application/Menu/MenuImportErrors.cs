using CafeHub.Application.Abstractions.Results;

namespace CafeHub.Application.Menu
{
    public static class MenuImportErrors
    {
        public const string NotFoundCode = "MenuImports.NotFound";
        public const string ItemNotFoundCode = "MenuImports.ItemNotFound";
        public const string ProviderNotConfiguredCode = "MenuImports.ProviderNotConfigured";
        public const string ExtractionFailedCode = "MenuImports.ExtractionFailed";
        public const string ExtractionUnavailableCode = "MenuImports.ExtractionUnavailable";
        public const string DraftInvalidCode = "MenuImports.DraftInvalid";
        public const string NotReviewableCode = "MenuImports.NotReviewable";
        public const string ConcurrencyConflictCode = "MenuImports.ConcurrencyConflict";

        public static Error FileRequired() =>
            ValidationError.Create([new("file", "A menu image or PDF is required.")]);

        public static Error NotFound() =>
            Error.NotFound(NotFoundCode, "The menu import session was not found.");

        public static Error ItemNotFound() =>
            Error.NotFound(ItemNotFoundCode, "The import draft item was not found.");

        public static Error ProviderNotConfigured() =>
            Error.Conflict(ProviderNotConfiguredCode, "Menu extraction is not configured.");

        public static Error ExtractionFailed() =>
            Error.Failure(ExtractionFailedCode, "Menu extraction failed.");

        public static Error ExtractionUnavailable() =>
            Error.ServiceUnavailable(
                ExtractionUnavailableCode,
                "Menu extraction is temporarily unavailable. Try again later.");

        public static Error DraftInvalid() =>
            Error.Conflict(DraftInvalidCode, "The import draft contains invalid items.");

        public static Error NotReviewable() =>
            Error.Conflict(NotReviewableCode, "The import session is no longer reviewable.");

        public static Error ConcurrencyConflict() =>
            Error.Conflict(ConcurrencyConflictCode, "The import session was modified. Refresh and try again.");
    }
}
