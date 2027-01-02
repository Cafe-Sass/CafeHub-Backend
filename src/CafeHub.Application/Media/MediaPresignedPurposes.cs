namespace CafeHub.Application.Media
{
    public static class MediaPresignedPurposes
    {
        public static IReadOnlyList<MediaPurpose> All { get; } = Array.AsReadOnly(
            [MediaPurpose.BrandingImage, MediaPurpose.MenuImport]);

        public static bool Supports(MediaPurpose purpose) => All.Contains(purpose);
    }
}
