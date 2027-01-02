using CafeHub.Application.CafeProfile;
using CafeHub.Application.CafeProfile.Commands;
using CafeHub.Application.CafeProfile.DTOs;
using CafeHub.Application.Media;
using CafeHub.Application.Media.Commands;
using CafeHub.Application.Media.Contracts;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Media;
using CafeHub.UnitTests.Branches;
using CafeHub.UnitTests.CafeProfile;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.UnitTests.Media
{
    public sealed class LocalMediaProviderFlowTests : IDisposable
    {
        private static readonly byte[] Png =
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
        private static readonly byte[] OtherPng =
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0E, 0x01];

        private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid ActorId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly DateTimeOffset Now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        private readonly string rootPath = Path.Combine(
            Path.GetTempPath(), "cafehub-local-media-flow", Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(rootPath))
            {
                Directory.Delete(rootPath, recursive: true);
            }
        }

        [Fact]
        public async Task LocalProvider_SignedUploadConfirmAndCleanupKeepOnlyTheValidatedFinalFile()
        {
            const int maxBytes = 1024;
            var options = new MediaOptions
            {
                RootPath = rootPath,
                MaxBytes = maxBytes,
                UploadUrlLifetimeSeconds = 300,
                Local = new MediaLocalOptions { SigningKey = "0123456789abcdef0123456789abcdef" },
            };
            var signature = new HmacLocalMediaUploadSignature(options);
            var storage = new LocalDiskMediaStorage(
                options, NullLogger<LocalDiskMediaStorage>.Instance, signature);
            var uploads = new FakeMediaUploadStore();
            var clock = new FixedTimeProvider(Now);
            var currentUser = new FakeCurrentTenantUser { TenantId = TenantId, UserId = ActorId };
            var tenantContext = new StubTenantContextAccessor(
                TenantContext.Create(TenantId, "tenant-secret-reference", true, "cafe-one"));
            var policy = new MediaUploadPolicy(maxBytes, TimeSpan.FromSeconds(300), 100);

            var initiated = await new InitiateMediaUploadCommandHandler(
                uploads, storage, currentUser, tenantContext, clock, policy).Handle(
                new InitiateMediaUploadCommand(MediaPurpose.BrandingImage, "image/png"), default);
            Assert.True(initiated.IsSuccess);
            var upload = Assert.Single(uploads.All);
            var query = initiated.Value.UploadUrl.Split('?', 2)[1]
                .Split('&')
                .ToDictionary(
                    part => part.Split('=', 2)[0],
                    part => Uri.UnescapeDataString(part.Split('=', 2)[1]));
            var command = new UploadSignedMediaCommand(
                upload.Id,
                long.Parse(query["expires"]),
                query["signature"],
                "image/png",
                new MemoryStream(Png));
            Assert.True((await new UploadSignedMediaCommandHandler(
                uploads, storage, signature, tenantContext, clock).Handle(command, default)).IsSuccess);

            var reader = new FakeCafeSettingsReader { Profile = Profile(null) };
            var writer = new FakeCafeSettingsWriter { Response = Profile(upload.FinalMediaKey) };
            var confirmation = new MediaUploadConfirmationService(uploads, storage, clock);
            var confirmed = await new ConfirmCafeLogoUploadCommandHandler(
                reader, writer, confirmation, storage, currentUser, tenantContext).Handle(
                new ConfirmCafeLogoUploadCommand(upload.Id), default);
            Assert.True(confirmed.IsSuccess);

            var temporaryKey = Parse(upload.TemporaryMediaKey);
            var finalKey = Parse(upload.FinalMediaKey);
            Assert.False(await storage.ExistsAsync(temporaryKey, default));
            Assert.Equal(Png, await ReadAllAsync(storage, finalKey));

            await storage.SaveAsync(temporaryKey, new MemoryStream(OtherPng), default);
            Assert.True(await storage.ExistsAsync(temporaryKey, default));

            var services = new ServiceCollection();
            services.AddSingleton<ITenantRegistryReader>(new FakeTenantRegistryReader(
                new TenantRegistration(
                    TenantId, "cafe-one", TenantLifecycleStatus.Active, "tenant-secret-reference")));
            services.AddSingleton<ITenantContextSetter>(new FakeTenantContextSetter());
            services.AddSingleton<IMediaUploadStore>(uploads);
            services.AddSingleton<IMediaStorage>(storage);
            using var provider = services.BuildServiceProvider();
            var cleanup = new MediaUploadCleanupService(
                new FakeMediaUploadCleanupTenantStore([TenantId]),
                provider.GetRequiredService<IServiceScopeFactory>(),
                new FixedTimeProvider(Now.AddSeconds(1)),
                policy,
                NullLogger<MediaUploadCleanupService>.Instance);

            await cleanup.RunOnceAsync(default);

            Assert.False(await storage.ExistsAsync(temporaryKey, default));
            Assert.Equal(Png, await ReadAllAsync(storage, finalKey));
            Assert.Equal(MediaUploadStatus.Confirmed, upload.Status);
        }

        private static async Task<byte[]> ReadAllAsync(IMediaStorage storage, MediaKey key)
        {
            await using var stream = await storage.OpenAsync(key, default);
            Assert.NotNull(stream);
            using var buffer = new MemoryStream();
            await stream!.CopyToAsync(buffer);
            return buffer.ToArray();
        }

        private static MediaKey Parse(string value)
        {
            Assert.True(MediaKey.TryParse(value, out var key));
            return key!;
        }

        private static CafeProfileResponse Profile(string? logo) => new()
        {
            CafeName = "Cafe",
            LogoMediaReference = logo,
            PrimaryColor = "#112233",
            SecondaryColor = null,
            AccentColor = null,
            ContactPhone = null,
            ContactEmail = null,
            ContactAddress = null,
            Timezone = "UTC",
            Currency = "egp",
            ConcurrencyToken = "1",
        };
    }
}
