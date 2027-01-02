using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using CafeHub.Application.Media;

namespace CafeHub.Infrastructure.Media
{
    public static class S3ClientFactory
    {
        public static IAmazonS3 Create(MediaOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            var config = new AmazonS3Config
            {
                ForcePathStyle = options.S3.ForcePathStyle,
                AuthenticationRegion = options.S3.Region,
            };

            if (string.IsNullOrWhiteSpace(options.S3.Endpoint))
            {
                config.RegionEndpoint = Amazon.RegionEndpoint.GetBySystemName(options.S3.Region);
            }
            else
            {
                config.ServiceURL = options.S3.Endpoint;
                config.UseHttp = options.S3.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
            }

            return new AmazonS3Client(
                new BasicAWSCredentials(options.S3.AccessKey, options.S3.SecretKey),
                config);
        }
    }
}
