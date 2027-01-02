namespace CafeHub.Infrastructure.Media
{
    public sealed class MediaLocalOptions
    {
        public string SigningKey { get; set; } = string.Empty;
    }

    public sealed class MediaS3Options
    {
        public string Endpoint { get; set; } = string.Empty;

        public string Bucket { get; set; } = string.Empty;

        public string Region { get; set; } = string.Empty;

        public string AccessKey { get; set; } = string.Empty;

        public string SecretKey { get; set; } = string.Empty;

        public bool ForcePathStyle { get; set; }
    }
}
