using CafeHub.Application.Media;

namespace CafeHub.Infrastructure.Media
{
    public sealed class MediaOptions
    {
        public const int DefaultMaxBytes = MediaUploadLimits.MaxFileBytes;
        public const int MinMaxBytes = 1024;
        public const int MaxMaxBytes = 20971520;
        public const int DefaultUploadUrlLifetimeSeconds = 300;
        public const int MinUploadUrlLifetimeSeconds = 30;
        public const int MaxUploadUrlLifetimeSeconds = 900;
        public const int DefaultCleanupIntervalSeconds = 60;
        public const int MinCleanupIntervalSeconds = 1;
        public const int MaxCleanupIntervalSeconds = 3600;
        public const int DefaultCleanupBatchSize = 100;
        public const int MinLocalSigningKeyLength = 32;

        public string RootPath { get; set; } = string.Empty;

        public int MaxBytes { get; set; } = DefaultMaxBytes;

        public MediaProvider Provider { get; set; } = MediaProvider.Local;

        public int UploadUrlLifetimeSeconds { get; set; } = DefaultUploadUrlLifetimeSeconds;

        public int CleanupIntervalSeconds { get; set; } = DefaultCleanupIntervalSeconds;

        public MediaLocalOptions Local { get; set; } = new();

        public MediaS3Options S3 { get; set; } = new();

        public string RootDirectory => Path.GetFullPath(RootPath);

        public StringComparison PathComparison =>
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        public IReadOnlyList<string> Validate(string contentRootPath)
        {
            var problems = new List<string>();

            if (MaxBytes < MinMaxBytes || MaxBytes > MaxMaxBytes)
            {
                problems.Add(
                    $"{MediaConfigurationKeys.MaxBytesPath} must be between {MinMaxBytes} and {MaxMaxBytes} but was {MaxBytes}.");
            }

            if (UploadUrlLifetimeSeconds < MinUploadUrlLifetimeSeconds || UploadUrlLifetimeSeconds > MaxUploadUrlLifetimeSeconds)
            {
                problems.Add(
                    $"{MediaConfigurationKeys.UploadUrlLifetimeSecondsPath} must be between {MinUploadUrlLifetimeSeconds} and {MaxUploadUrlLifetimeSeconds} but was {UploadUrlLifetimeSeconds}.");
            }

            if (CleanupIntervalSeconds < MinCleanupIntervalSeconds || CleanupIntervalSeconds > MaxCleanupIntervalSeconds)
            {
                problems.Add(
                    $"{MediaConfigurationKeys.CleanupIntervalSecondsPath} must be between {MinCleanupIntervalSeconds} and {MaxCleanupIntervalSeconds} but was {CleanupIntervalSeconds}.");
            }

            if (Provider == MediaProvider.Local)
            {
                ValidateLocal(contentRootPath, problems);
            }
            else
            {
                ValidateS3(problems);
            }

            return problems;
        }

        private void ValidateLocal(string contentRootPath, List<string> problems)
        {
            if (string.IsNullOrWhiteSpace(RootPath))
            {
                problems.Add($"{MediaConfigurationKeys.RootPathPath} is required.");
            }
            else if (!Path.IsPathFullyQualified(RootPath))
            {
                problems.Add($"{MediaConfigurationKeys.RootPathPath} must be an absolute path.");
            }
            else
            {
                var rootDirectory = Path.GetFullPath(RootPath);

                if (ContainsWebServedSegment(rootDirectory))
                {
                    problems.Add($"{MediaConfigurationKeys.RootPathPath} must not point into a web-served wwwroot folder.");
                }

                if (!string.IsNullOrWhiteSpace(contentRootPath)
                    && IsSameOrInside(rootDirectory, Path.GetFullPath(contentRootPath)))
                {
                    problems.Add($"{MediaConfigurationKeys.RootPathPath} must be outside the application content root.");
                }
            }

            if (string.IsNullOrWhiteSpace(Local.SigningKey) || Local.SigningKey.Length < MinLocalSigningKeyLength)
            {
                problems.Add(
                    $"{MediaConfigurationKeys.LocalSigningKeyPath} must be at least {MinLocalSigningKeyLength} characters.");
            }
        }

        private void ValidateS3(List<string> problems)
        {
            if (string.IsNullOrWhiteSpace(S3.Bucket))
            {
                problems.Add($"{MediaConfigurationKeys.S3BucketPath} is required.");
            }

            if (string.IsNullOrWhiteSpace(S3.Region))
            {
                problems.Add($"{MediaConfigurationKeys.S3RegionPath} is required.");
            }

            if (string.IsNullOrWhiteSpace(S3.AccessKey))
            {
                problems.Add($"{MediaConfigurationKeys.S3AccessKeyPath} is required.");
            }

            if (string.IsNullOrWhiteSpace(S3.SecretKey))
            {
                problems.Add($"{MediaConfigurationKeys.S3SecretKeyPath} is required.");
            }

            if (!string.IsNullOrWhiteSpace(S3.Endpoint)
                && (!Uri.TryCreate(S3.Endpoint, UriKind.Absolute, out var endpoint)
                    || (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps)))
            {
                problems.Add($"{MediaConfigurationKeys.S3EndpointPath} must be an absolute HTTP or HTTPS URL.");
            }
        }

        private bool IsSameOrInside(string candidate, string parent)
        {
            var normalizedParent = Path.EndsInDirectorySeparator(parent)
                ? parent
                : parent + Path.DirectorySeparatorChar;

            return string.Equals(candidate, parent, PathComparison)
                || candidate.StartsWith(normalizedParent, PathComparison);
        }

        private static bool ContainsWebServedSegment(string path)
        {
            var segments = path.Split(
                new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries);

            return segments.Any(segment => string.Equals(segment, "wwwroot", StringComparison.OrdinalIgnoreCase));
        }
    }
}
