namespace CafeHub.Application.Media
{
    public static class MediaPurposes
    {
        public static IReadOnlyList<MediaContentType> AllowedContentTypes(MediaPurpose purpose)
        {
            return MediaUploadLimits.AllowedContentTypes(purpose);
        }

        public static bool Allows(MediaPurpose purpose, MediaContentType contentType)
        {
            return MediaUploadLimits.Allows(purpose, contentType);
        }
    }
}
