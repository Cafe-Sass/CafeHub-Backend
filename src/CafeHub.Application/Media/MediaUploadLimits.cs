namespace CafeHub.Application.Media
{
    public static class MediaUploadLimits
    {
        public const int MaxFileBytes = 5242880;

        private static readonly MediaContentType[] Images =
        [
            MediaContentType.Jpeg,
            MediaContentType.Png,
            MediaContentType.Webp,
        ];

        private static readonly MediaContentType[] ImagesAndPdf =
        [
            MediaContentType.Jpeg,
            MediaContentType.Png,
            MediaContentType.Webp,
            MediaContentType.Pdf,
        ];

        public static IReadOnlyList<MediaContentType> AllowedContentTypes(MediaPurpose purpose)
        {
            return purpose switch
            {
                MediaPurpose.PaymentProof => Images,
                MediaPurpose.BrandingImage => Images,
                MediaPurpose.RefundEvidence => ImagesAndPdf,
                MediaPurpose.MenuImport => ImagesAndPdf,
                _ => [],
            };
        }

        public static bool Allows(MediaPurpose purpose, MediaContentType contentType)
        {
            return AllowedContentTypes(purpose).Contains(contentType);
        }

        public static string Describe(MediaPurpose purpose, long maxBytes)
        {
            var contentTypes = string.Join(
                ", ",
                AllowedContentTypes(purpose).Select(MediaContentTypes.ToContentType));

            return $"Maximum file size: {maxBytes} bytes. Accepted content types: {contentTypes}.";
        }
    }
}
