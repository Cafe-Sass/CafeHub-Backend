using CafeHub.Application.Abstractions.Results;

namespace CafeHub.Application.Media
{
    public static class MediaErrors
    {
        public const string InvalidFileCode = "Media.InvalidFile";
        public const string TooLargeCode = "Media.TooLarge";
        public const string KeyExistsCode = "Media.KeyExists";
        public const string StorageFailedCode = "Media.StorageFailed";
        public const string ContentTypeNotAllowedCode = "Media.ContentTypeNotAllowed";
        public const string PurposeNotAllowedCode = "Media.PurposeNotAllowed";
        public const string UploadNotFoundCode = "Media.UploadNotFound";
        public const string UploadNotReadyCode = "Media.UploadNotReady";
        public const string UploadExpiredCode = "Media.UploadExpired";
        public const string UploadAlreadyConfirmedCode = "Media.UploadAlreadyConfirmed";
        public const string UploadRejectedCode = "Media.UploadRejected";
        public const string UploadUrlInvalidCode = "Media.UploadUrlInvalid";

        public static Error InvalidFile() =>
            Error.Validation(InvalidFileCode, "The file is empty or its content is not a supported type.");

        public static Error TooLarge() =>
            Error.Validation(TooLargeCode, "The file exceeds the configured size limit.");

        public static Error KeyExists() =>
            Error.Conflict(KeyExistsCode, "A file already exists for this media key.");

        public static Error StorageFailed() =>
            Error.Failure(StorageFailedCode, "The file could not be stored.");

        public static Error ContentTypeNotAllowed() =>
            Error.Validation(ContentTypeNotAllowedCode, "The content type is not allowed for this purpose.");

        public static Error PurposeNotAllowed() =>
            Error.Validation(PurposeNotAllowedCode, "The purpose does not support pre-signed uploads.");

        public static Error UploadNotFound() =>
            Error.NotFound(UploadNotFoundCode, "The upload was not found.");

        public static Error UploadNotReady() =>
            Error.Conflict(UploadNotReadyCode, "The uploaded file is not ready for confirmation.");

        public static Error UploadExpired() =>
            Error.Conflict(UploadExpiredCode, "The upload URL has expired.");

        public static Error UploadAlreadyConfirmed() =>
            Error.Conflict(UploadAlreadyConfirmedCode, "The upload has already been confirmed.");

        public static Error UploadRejected() =>
            Error.Conflict(UploadRejectedCode, "The upload was rejected.");

        public static Error UploadUrlInvalid() =>
            Error.Forbidden(UploadUrlInvalidCode, "The upload URL is invalid or has expired.");
    }
}
