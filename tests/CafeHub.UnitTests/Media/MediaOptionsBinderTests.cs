using CafeHub.Infrastructure.Media;
using Microsoft.Extensions.Configuration;

namespace CafeHub.UnitTests.Media
{
    public sealed class MediaOptionsBinderTests
    {
        private static IConfiguration CreateConfiguration(Dictionary<string, string?> settings)
        {
            var merged = new Dictionary<string, string?>(settings);
            merged.TryAdd(
                MediaConfigurationKeys.LocalSigningKeyPath,
                "0123456789abcdef0123456789abcdef");

            return new ConfigurationBuilder()
                .AddInMemoryCollection(merged)
                .Build();
        }

        private static string CreateRoot(string name)
        {
            return Path.Combine(Path.GetTempPath(), "cafehub-tests", Guid.NewGuid().ToString("N"), name);
        }

        private static InvalidMediaConfigurationException BindInvalid(
            Dictionary<string, string?> settings,
            string contentRootPath)
        {
            var configuration = CreateConfiguration(settings);

            return Assert.Throws<InvalidMediaConfigurationException>(
                () => MediaOptionsBinder.Bind(configuration, contentRootPath));
        }

        [Fact]
        public void Bind_WithAnAbsoluteRootOutsideTheContentRoot_ReturnsTheConfiguredValues()
        {
            var contentRoot = CreateRoot("app");
            var rootPath = CreateRoot("media");
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [MediaConfigurationKeys.RootPathPath] = rootPath,
                [MediaConfigurationKeys.MaxBytesPath] = "2048",
            });

            var options = MediaOptionsBinder.Bind(configuration, contentRoot);

            Assert.Equal(rootPath, options.RootPath);
            Assert.Equal(2048, options.MaxBytes);
        }

        [Fact]
        public void Bind_WithoutMaxBytes_UsesTheFiveMegabyteDefault()
        {
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [MediaConfigurationKeys.RootPathPath] = CreateRoot("media"),
            });

            var options = MediaOptionsBinder.Bind(configuration, CreateRoot("app"));

            Assert.Equal(5242880, options.MaxBytes);
        }

        [Fact]
        public void Bind_WithoutARootPath_Fails()
        {
            var exception = BindInvalid(new Dictionary<string, string?>(), CreateRoot("app"));

            Assert.Contains(exception.Problems, problem => problem.Contains("Media:RootPath is required", StringComparison.Ordinal));
        }

        [Fact]
        public void Bind_WithARelativeRootPath_Fails()
        {
            var exception = BindInvalid(
                new Dictionary<string, string?> { [MediaConfigurationKeys.RootPathPath] = "media/uploads" },
                CreateRoot("app"));

            Assert.Contains(exception.Problems, problem => problem.Contains("must be an absolute path", StringComparison.Ordinal));
        }

        [Fact]
        public void Bind_WithARootPathInsideTheContentRoot_Fails()
        {
            var contentRoot = CreateRoot("app");

            var exception = BindInvalid(
                new Dictionary<string, string?> { [MediaConfigurationKeys.RootPathPath] = Path.Combine(contentRoot, "media") },
                contentRoot);

            Assert.Contains(exception.Problems, problem => problem.Contains("outside the application content root", StringComparison.Ordinal));
        }

        [Fact]
        public void Bind_WithTheContentRootItself_Fails()
        {
            var contentRoot = CreateRoot("app");

            var exception = BindInvalid(
                new Dictionary<string, string?> { [MediaConfigurationKeys.RootPathPath] = contentRoot },
                contentRoot);

            Assert.Contains(exception.Problems, problem => problem.Contains("outside the application content root", StringComparison.Ordinal));
        }

        [Fact]
        public void Bind_WithARootPathInsideAWebServedFolder_Fails()
        {
            var exception = BindInvalid(
                new Dictionary<string, string?>
                {
                    [MediaConfigurationKeys.RootPathPath] = Path.Combine(CreateRoot("site"), "wwwroot", "media"),
                },
                CreateRoot("app"));

            Assert.Contains(exception.Problems, problem => problem.Contains("web-served wwwroot", StringComparison.Ordinal));
        }

        [Theory]
        [InlineData("1023")]
        [InlineData("20971521")]
        [InlineData("-1")]
        public void Bind_WithAnOutOfRangeMaxBytes_Fails(string maxBytes)
        {
            var exception = BindInvalid(
                new Dictionary<string, string?>
                {
                    [MediaConfigurationKeys.RootPathPath] = CreateRoot("media"),
                    [MediaConfigurationKeys.MaxBytesPath] = maxBytes,
                },
                CreateRoot("app"));

            Assert.Contains(exception.Problems, problem => problem.Contains("Media:MaxBytes must be between", StringComparison.Ordinal));
        }

        [Theory]
        [InlineData("1024")]
        [InlineData("20971520")]
        public void Bind_WithTheRangeBoundaries_Succeeds(string maxBytes)
        {
            var configuration = CreateConfiguration(new Dictionary<string, string?>
            {
                [MediaConfigurationKeys.RootPathPath] = CreateRoot("media"),
                [MediaConfigurationKeys.MaxBytesPath] = maxBytes,
            });

            var options = MediaOptionsBinder.Bind(configuration, CreateRoot("app"));

            Assert.Equal(int.Parse(maxBytes), options.MaxBytes);
        }

        [Fact]
        public void Bind_WithANonNumericMaxBytes_Fails()
        {
            var exception = BindInvalid(
                new Dictionary<string, string?>
                {
                    [MediaConfigurationKeys.RootPathPath] = CreateRoot("media"),
                    [MediaConfigurationKeys.MaxBytesPath] = "large",
                },
                CreateRoot("app"));

            Assert.Contains(exception.Problems, problem => problem.Contains("not a valid 32-bit integer", StringComparison.Ordinal));
        }

        [Fact]
        public void Bind_WithoutALocalSigningKey_Fails()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [MediaConfigurationKeys.RootPathPath] = CreateRoot("media"),
                })
                .Build();

            var exception = Assert.Throws<InvalidMediaConfigurationException>(
                () => MediaOptionsBinder.Bind(configuration, CreateRoot("app")));

            Assert.Contains(
                exception.Problems,
                problem => problem.Contains("Media:Local:SigningKey", StringComparison.Ordinal));
        }

        [Theory]
        [InlineData("29")]
        [InlineData("901")]
        public void Bind_WithAnOutOfRangeUploadLifetime_Fails(string lifetime)
        {
            var exception = BindInvalid(
                new Dictionary<string, string?>
                {
                    [MediaConfigurationKeys.RootPathPath] = CreateRoot("media"),
                    [MediaConfigurationKeys.UploadUrlLifetimeSecondsPath] = lifetime,
                },
                CreateRoot("app"));

            Assert.Contains(
                exception.Problems,
                problem => problem.Contains("Media:UploadUrlLifetimeSeconds must be between", StringComparison.Ordinal));
        }

        [Fact]
        public void Bind_WithAValidS3Configuration_DoesNotRequireALocalRootOrSigningKey()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [MediaConfigurationKeys.ProviderPath] = "S3",
                    [MediaConfigurationKeys.S3EndpointPath] = "http://localhost:8333",
                    [MediaConfigurationKeys.S3BucketPath] = "cafehub-media",
                    [MediaConfigurationKeys.S3RegionPath] = "us-east-1",
                    [MediaConfigurationKeys.S3AccessKeyPath] = "access",
                    [MediaConfigurationKeys.S3SecretKeyPath] = "secret",
                    [MediaConfigurationKeys.S3ForcePathStylePath] = "true",
                })
                .Build();

            var options = MediaOptionsBinder.Bind(configuration, CreateRoot("app"));

            Assert.Equal(MediaProvider.S3, options.Provider);
            Assert.Equal("http://localhost:8333", options.S3.Endpoint);
            Assert.Equal("cafehub-media", options.S3.Bucket);
            Assert.True(options.S3.ForcePathStyle);
            Assert.Equal(300, options.UploadUrlLifetimeSeconds);
            Assert.Equal(60, options.CleanupIntervalSeconds);
        }

        [Fact]
        public void Bind_WithS3MissingRequiredValues_FailsWithEveryProblem()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [MediaConfigurationKeys.ProviderPath] = "S3",
                    [MediaConfigurationKeys.S3EndpointPath] = "ftp://localhost:8333",
                    [MediaConfigurationKeys.S3ForcePathStylePath] = "sometimes",
                })
                .Build();

            var exception = Assert.Throws<InvalidMediaConfigurationException>(
                () => MediaOptionsBinder.Bind(configuration, CreateRoot("app")));

            Assert.Contains(exception.Problems, problem => problem.Contains("Media:S3:Bucket", StringComparison.Ordinal));
            Assert.Contains(exception.Problems, problem => problem.Contains("Media:S3:Region", StringComparison.Ordinal));
            Assert.Contains(exception.Problems, problem => problem.Contains("Media:S3:AccessKey", StringComparison.Ordinal));
            Assert.Contains(exception.Problems, problem => problem.Contains("Media:S3:SecretKey", StringComparison.Ordinal));
            Assert.Contains(exception.Problems, problem => problem.Contains("absolute HTTP or HTTPS URL", StringComparison.Ordinal));
            Assert.Contains(exception.Problems, problem => problem.Contains("must be true or false", StringComparison.Ordinal));
        }
    }
}
