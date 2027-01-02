using Amazon.S3;
using CafeHub.Application.Media;
using CafeHub.Application.Media.Contracts;
using CafeHub.Infrastructure.Media;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CafeHub.WebApi.Media
{
    public static class MediaStorageExtensions
    {
        public static IServiceCollection AddMediaStorage(
            this IServiceCollection services,
            IConfiguration configuration,
            IHostEnvironment environment)
        {
            if (services is null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            if (configuration is null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            if (environment is null)
            {
                throw new ArgumentNullException(nameof(environment));
            }

            var options = MediaOptionsBinder.Bind(configuration, environment.ContentRootPath);
            services.AddSingleton(options);
            services.AddSingleton(new MediaUploadPolicy(
                options.MaxBytes,
                TimeSpan.FromSeconds(options.UploadUrlLifetimeSeconds),
                MediaOptions.DefaultCleanupBatchSize));
            services.AddSingleton<ILocalMediaUploadSignature, HmacLocalMediaUploadSignature>();

            if (options.Provider == MediaProvider.Local)
            {
                services.AddScoped<IMediaStorage, LocalDiskMediaStorage>();
            }
            else
            {
                services.AddSingleton<IAmazonS3>(_ => S3ClientFactory.Create(options));
                services.AddScoped<IMediaStorage, S3MediaStorage>();
            }

            services.AddScoped<MediaUploadConfirmationService>();
            services.AddScoped<IMediaUploadStore, MediaUploadStore>();
            services.AddScoped<IMediaUploadCleanupTenantStore, MediaUploadCleanupTenantStore>();
            services.AddScoped<IMediaUploadCleanupRunner, MediaUploadCleanupService>();
            services.AddHostedService<MediaUploadCleanupWorker>();
            services.AddScoped<IMediaUploadService>(provider => new MediaUploadService(
                provider.GetRequiredService<IMediaStorage>(),
                options.MaxBytes));

            return services;
        }
    }
}
