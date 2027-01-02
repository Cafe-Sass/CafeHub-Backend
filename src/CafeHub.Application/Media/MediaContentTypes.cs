namespace CafeHub.Application.Media
{
    public static class MediaContentTypes
    {
        public static string ToContentType(MediaContentType contentType)
        {
            return contentType switch
            {
                MediaContentType.Jpeg => "image/jpeg",
                MediaContentType.Png => "image/png",
                MediaContentType.Webp => "image/webp",
                MediaContentType.Pdf => "application/pdf",
                _ => throw new ArgumentOutOfRangeException(nameof(contentType)),
            };
        }

        public static bool TryParse(string? value, out MediaContentType contentType)
        {
            switch (value?.Trim().ToLowerInvariant())
            {
                case "image/jpeg":
                    contentType = MediaContentType.Jpeg;
                    return true;
                case "image/png":
                    contentType = MediaContentType.Png;
                    return true;
                case "image/webp":
                    contentType = MediaContentType.Webp;
                    return true;
                case "application/pdf":
                    contentType = MediaContentType.Pdf;
                    return true;
                default:
                    contentType = default;
                    return false;
            }
        }
    }
}
