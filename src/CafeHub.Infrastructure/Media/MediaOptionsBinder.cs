using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace CafeHub.Infrastructure.Media
{
    public static class MediaOptionsBinder
    {
        public static MediaOptions Bind(IConfiguration? configuration, string contentRootPath)
        {
            var section = configuration?.GetSection(MediaConfigurationKeys.SectionName);
            var options = new MediaOptions
            {
                RootPath = section?[MediaConfigurationKeys.RootPathKey] ?? string.Empty,
                Local = new MediaLocalOptions
                {
                    SigningKey = section?.GetSection(MediaConfigurationKeys.LocalSectionName)?[MediaConfigurationKeys.LocalSigningKeyKey] ?? string.Empty,
                },
                S3 = new MediaS3Options
                {
                    Endpoint = section?.GetSection(MediaConfigurationKeys.S3SectionName)?[MediaConfigurationKeys.S3EndpointKey] ?? string.Empty,
                    Bucket = section?.GetSection(MediaConfigurationKeys.S3SectionName)?[MediaConfigurationKeys.S3BucketKey] ?? string.Empty,
                    Region = section?.GetSection(MediaConfigurationKeys.S3SectionName)?[MediaConfigurationKeys.S3RegionKey] ?? string.Empty,
                    AccessKey = section?.GetSection(MediaConfigurationKeys.S3SectionName)?[MediaConfigurationKeys.S3AccessKeyKey] ?? string.Empty,
                    SecretKey = section?.GetSection(MediaConfigurationKeys.S3SectionName)?[MediaConfigurationKeys.S3SecretKeyKey] ?? string.Empty,
                },
            };

            var problems = new List<string>();
            var provider = section?[MediaConfigurationKeys.ProviderKey];
            if (!string.IsNullOrWhiteSpace(provider))
            {
                if (Enum.TryParse<MediaProvider>(provider, ignoreCase: true, out var parsedProvider))
                {
                    options.Provider = parsedProvider;
                }
                else
                {
                    problems.Add($"{MediaConfigurationKeys.ProviderPath} must be Local or S3.");
                }
            }

            ReadInt32(section, MediaConfigurationKeys.MaxBytesKey, MediaConfigurationKeys.MaxBytesPath, problems, value => options.MaxBytes = value);
            ReadInt32(section, MediaConfigurationKeys.UploadUrlLifetimeSecondsKey, MediaConfigurationKeys.UploadUrlLifetimeSecondsPath, problems, value => options.UploadUrlLifetimeSeconds = value);
            ReadInt32(section, MediaConfigurationKeys.CleanupIntervalSecondsKey, MediaConfigurationKeys.CleanupIntervalSecondsPath, problems, value => options.CleanupIntervalSeconds = value);
            ReadBoolean(section?.GetSection(MediaConfigurationKeys.S3SectionName), MediaConfigurationKeys.S3ForcePathStyleKey, MediaConfigurationKeys.S3ForcePathStylePath, problems, value => options.S3.ForcePathStyle = value);

            if (Enum.IsDefined(options.Provider))
            {
                problems.AddRange(options.Validate(contentRootPath));
            }

            if (problems.Count > 0)
            {
                throw new InvalidMediaConfigurationException(problems);
            }

            return options;
        }

        private static void ReadInt32(
            IConfigurationSection? section,
            string key,
            string path,
            List<string> problems,
            Action<int> assign)
        {
            var raw = section?[key];
            if (string.IsNullOrWhiteSpace(raw))
            {
                return;
            }

            if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            {
                assign(value);
            }
            else
            {
                problems.Add($"{path} is not a valid 32-bit integer.");
            }
        }

        private static void ReadBoolean(
            IConfigurationSection? section,
            string key,
            string path,
            List<string> problems,
            Action<bool> assign)
        {
            var raw = section?[key];
            if (string.IsNullOrWhiteSpace(raw))
            {
                return;
            }

            if (bool.TryParse(raw, out var value))
            {
                assign(value);
            }
            else
            {
                problems.Add($"{path} must be true or false.");
            }
        }
    }
}
