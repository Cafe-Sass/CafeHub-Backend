using System.Security.Cryptography;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.CafeProfile;
using CafeHub.Application.CafeProfile.Commands;
using CafeHub.Application.CafeProfile.DTOs;
using CafeHub.Application.Media;
using CafeHub.Application.Media.Commands;
using CafeHub.Application.Media.Contracts;
using CafeHub.Application.Menu.Commands;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Media;
using CafeHub.UnitTests.Branches;
using CafeHub.UnitTests.CafeProfile;
using CafeHub.UnitTests.Menu.Commands;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.UnitTests.Media
{
    public sealed class MediaUploadPreSignedFlowTests
    {
        private const long MaxBytes = 1024;

        private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid ActorId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly DateTimeOffset Now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
        private static readonly MediaUploadPolicy Policy = new(MaxBytes, Lifetime, 100);

        private static readonly byte[] Png =
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
        private static readonly byte[] OtherPng =
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0E, 0x01];
        private static readonly byte[] Jpeg =
            [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01];
        private static readonly byte[] Pdf = "%PDF-1.7\n"u8.ToArray();

        private readonly FakeMediaUploadStore uploads = new();
        private readonly FakeMediaStorage storage = new();
        private readonly FakeCurrentTenantUser currentUser = new() { TenantId = TenantId, UserId = ActorId };
        private readonly StubTenantContextAccessor tenantContext = new(
            TenantContext.Create(TenantId, "tenant-secret-reference", true, "cafe-one"));

        [Fact]
        public async Task Initiate_WithAnAllowedPurposeAndType_CreatesATemporaryAndFinalKey()
        {
            var handler = new InitiateMediaUploadCommandHandler(
                uploads, storage, currentUser, tenantContext, new FixedTimeProvider(Now), Policy);

            var result = await handler.Handle(
                new InitiateMediaUploadCommand(MediaPurpose.BrandingImage, "IMAGE/PNG"), default);

            Assert.True(result.IsSuccess);
            Assert.Equal(Now.Add(Lifetime), result.Value.ExpiresAt);
            Assert.Equal(MaxBytes, result.Value.MaxBytes);
            Assert.Equal("PUT", result.Value.Method);
            Assert.Equal("image/png", result.Value.Headers["Content-Type"]);
            Assert.Contains($"/uploads/{result.Value.UploadId:D}", result.Value.UploadUrl, StringComparison.Ordinal);

            var upload = Assert.Single(uploads.All);
            Assert.Equal(result.Value.UploadId, upload.Id);
            Assert.Equal(MediaUploadStatus.Pending, upload.Status);
            Assert.Equal(nameof(MediaPurpose.BrandingImage), upload.Purpose);
            Assert.Equal("image/png", upload.ContentType);
            Assert.Equal(ActorId, upload.CreatedBy);
            Assert.NotEqual(upload.TemporaryMediaKey, upload.FinalMediaKey);
            Assert.StartsWith($"tenants/{TenantId:D}/", upload.TemporaryMediaKey);
            Assert.StartsWith($"tenants/{TenantId:D}/", upload.FinalMediaKey);
        }

        [Fact]
        public async Task Initiate_WithADisallowedContentType_IsRejectedBeforePersisting()
        {
            var handler = new InitiateMediaUploadCommandHandler(
                uploads, storage, currentUser, tenantContext, new FixedTimeProvider(Now), Policy);

            var result = await handler.Handle(
                new InitiateMediaUploadCommand(MediaPurpose.BrandingImage, "application/pdf"), default);

            Assert.Equal(MediaErrors.ContentTypeNotAllowed(), result.Error);
            Assert.Equal(0, uploads.Count);
        }

        [Fact]
        public async Task Initiate_ForAnUnsupportedPreSignedPurpose_IsRejected()
        {
            var handler = new InitiateMediaUploadCommandHandler(
                uploads, storage, currentUser, tenantContext, new FixedTimeProvider(Now), Policy);

            var result = await handler.Handle(
                new InitiateMediaUploadCommand(MediaPurpose.PaymentProof, "image/png"), default);

            Assert.Equal(MediaErrors.PurposeNotAllowed(), result.Error);
            Assert.Equal(0, uploads.Count);
        }

        [Fact]
        public async Task SignedUpload_WithAValidSignature_StoresOnlyTheTemporaryKey()
        {
            var upload = await SeedUploadAsync(MediaPurpose.BrandingImage, "image/png", null);
            var signature = CreateSignature();
            var handler = new UploadSignedMediaCommandHandler(
                uploads, storage, signature, tenantContext, new FixedTimeProvider(Now));

            var result = await handler.Handle(
                CommandFor(upload, signature, Png),
                default);

            Assert.True(result.IsSuccess);
            Assert.True(await storage.ExistsAsync(Parse(upload.TemporaryMediaKey), default));
            Assert.False(await storage.ExistsAsync(Parse(upload.FinalMediaKey), default));
        }

        [Fact]
        public async Task SignedUpload_WithATamperedSignature_IsRejectedWithoutStoring()
        {
            var upload = await SeedUploadAsync(MediaPurpose.BrandingImage, "image/png", null);
            var signature = CreateSignature();
            var handler = new UploadSignedMediaCommandHandler(
                uploads, storage, signature, tenantContext, new FixedTimeProvider(Now));
            var command = CommandFor(upload, signature, Png) with { Signature = signature + "x" };

            var result = await handler.Handle(command, default);

            Assert.Equal(MediaErrors.UploadUrlInvalid(), result.Error);
            Assert.Equal(0, storage.Count);
        }

        [Fact]
        public async Task SignedUpload_WithAnExpiredUrl_IsRejected()
        {
            var upload = await SeedUploadAsync(MediaPurpose.BrandingImage, "image/png", null);
            var signature = CreateSignature();
            var handler = new UploadSignedMediaCommandHandler(
                uploads, storage, signature, tenantContext, new FixedTimeProvider(Now.Add(Lifetime)));

            var result = await handler.Handle(CommandFor(upload, signature, Png), default);

            Assert.Equal(MediaErrors.UploadUrlInvalid(), result.Error);
            Assert.Equal(0, storage.Count);
        }

        [Fact]
        public async Task SignedUpload_WithAChangedContentType_IsRejected()
        {
            var upload = await SeedUploadAsync(MediaPurpose.BrandingImage, "image/png", null);
            var signature = CreateSignature();
            var handler = new UploadSignedMediaCommandHandler(
                uploads, storage, signature, tenantContext, new FixedTimeProvider(Now));
            var command = CommandFor(upload, signature, Png) with { ContentType = "image/jpeg" };

            var result = await handler.Handle(command, default);

            Assert.Equal(MediaErrors.UploadUrlInvalid(), result.Error);
            Assert.Equal(0, storage.Count);
        }

        [Fact]
        public async Task SignedUpload_AfterConfirmation_IsRejected()
        {
            var upload = await SeedUploadAsync(MediaPurpose.BrandingImage, "image/png", Png);
            upload.Confirm(Png.Length, Convert.ToHexStringLower(SHA256.HashData(Png)), Now);
            var signature = CreateSignature();
            var handler = new UploadSignedMediaCommandHandler(
                uploads, storage, signature, tenantContext, new FixedTimeProvider(Now));

            var result = await handler.Handle(CommandFor(upload, signature, Png), default);

            Assert.Equal(MediaErrors.UploadUrlInvalid(), result.Error);
            Assert.False(await storage.ExistsAsync(Parse(upload.FinalMediaKey), default));
        }

        [Fact]
        public async Task BrandingConfirm_CopiesValidatesAppliesAndDeletesTemporaryAndOldLogo()
        {
            var oldKey = MediaKey.Create(MediaScope.ForTenant(TenantId));
            await storage.SaveAsync(oldKey, new MemoryStream([1]), default);
            var upload = await SeedUploadAsync(MediaPurpose.BrandingImage, "image/png", Png);
            var reader = new FakeCafeSettingsReader { Profile = Profile(oldKey.Value) };
            var writer = new FakeCafeSettingsWriter { Response = Profile(upload.FinalMediaKey) };

            var result = await BrandingHandler(reader, writer).Handle(
                new ConfirmCafeLogoUploadCommand(upload.Id), default);

            Assert.True(result.IsSuccess);
            Assert.Same(writer.Response, result.Value);
            var call = Assert.Single(writer.LogoUpdates);
            Assert.Equal(ActorId, call.ActorId);
            Assert.Equal(upload.FinalMediaKey, call.Reference);
            Assert.Equal(MediaUploadStatus.Confirmed, upload.Status);
            Assert.Equal(Png.Length, upload.ConfirmedSizeBytes);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Png)), upload.ConfirmedSha256);
            Assert.False(await storage.ExistsAsync(Parse(upload.TemporaryMediaKey), default));
            Assert.True(await storage.ExistsAsync(Parse(upload.FinalMediaKey), default));
            Assert.False(await storage.ExistsAsync(oldKey, default));
            Assert.Equal(Png, storage.ContentOf(Parse(upload.FinalMediaKey)));
        }

        [Fact]
        public async Task BrandingConfirm_WithWrongMagicBytes_RejectsAndDeletesBothObjects()
        {
            var oldKey = MediaKey.Create(MediaScope.ForTenant(TenantId));
            await storage.SaveAsync(oldKey, new MemoryStream([1]), default);
            var upload = await SeedUploadAsync(MediaPurpose.BrandingImage, "image/png", Pdf);
            var reader = new FakeCafeSettingsReader { Profile = Profile(oldKey.Value) };
            var writer = new FakeCafeSettingsWriter { Response = Profile(upload.FinalMediaKey) };

            var result = await BrandingHandler(reader, writer).Handle(
                new ConfirmCafeLogoUploadCommand(upload.Id), default);

            Assert.Equal(MediaErrors.InvalidFile(), result.Error);
            Assert.Equal(MediaUploadStatus.Pending, upload.Status);
            Assert.Empty(writer.LogoUpdates);
            Assert.True(await storage.ExistsAsync(oldKey, default));
            Assert.False(await storage.ExistsAsync(Parse(upload.TemporaryMediaKey), default));
            Assert.False(await storage.ExistsAsync(Parse(upload.FinalMediaKey), default));
        }

        [Fact]
        public async Task BrandingConfirm_WithOversizedUpload_RejectsAsTooLarge()
        {
            var upload = await SeedUploadAsync(MediaPurpose.BrandingImage, "image/png", Png);
            var oversized = new byte[MaxBytes + 1];
            Png.CopyTo(oversized, 0);
            storage.Put(Parse(upload.TemporaryMediaKey), oversized);
            var reader = new FakeCafeSettingsReader { Profile = Profile(null) };
            var writer = new FakeCafeSettingsWriter { Response = Profile(upload.FinalMediaKey) };

            var result = await BrandingHandler(reader, writer).Handle(
                new ConfirmCafeLogoUploadCommand(upload.Id), default);

            Assert.Equal(MediaErrors.TooLarge(), result.Error);
            Assert.Equal(MediaUploadStatus.Pending, upload.Status);
            Assert.Empty(writer.LogoUpdates);
            Assert.False(await storage.ExistsAsync(Parse(upload.FinalMediaKey), default));
        }

        [Fact]
        public async Task BrandingConfirm_WithDeclaredTypeMismatch_RejectsAndLeavesOldLogo()
        {
            var oldKey = MediaKey.Create(MediaScope.ForTenant(TenantId));
            await storage.SaveAsync(oldKey, new MemoryStream([1]), default);
            var upload = await SeedUploadAsync(MediaPurpose.BrandingImage, "image/png", Jpeg);
            var reader = new FakeCafeSettingsReader { Profile = Profile(oldKey.Value) };
            var writer = new FakeCafeSettingsWriter { Response = Profile(upload.FinalMediaKey) };

            var result = await BrandingHandler(reader, writer).Handle(
                new ConfirmCafeLogoUploadCommand(upload.Id), default);

            Assert.Equal(MediaErrors.InvalidFile(), result.Error);
            Assert.True(await storage.ExistsAsync(oldKey, default));
            Assert.Empty(writer.LogoUpdates);
        }

        [Fact]
        public async Task BrandingConfirm_WithoutUploadedContent_ReportsNotReadyAndStaysPending()
        {
            var upload = await SeedUploadAsync(MediaPurpose.BrandingImage, "image/png", null);
            var reader = new FakeCafeSettingsReader { Profile = Profile(null) };
            var writer = new FakeCafeSettingsWriter { Response = Profile(upload.FinalMediaKey) };

            var result = await BrandingHandler(reader, writer).Handle(
                new ConfirmCafeLogoUploadCommand(upload.Id), default);

            Assert.Equal(MediaErrors.UploadNotReady(), result.Error);
            Assert.Equal(MediaUploadStatus.Pending, upload.Status);
            Assert.Empty(writer.LogoUpdates);
        }

        [Fact]
        public async Task BrandingConfirm_WhenWriterFails_DeletesFinalButKeepsTemporaryAndOldLogo()
        {
            var oldKey = MediaKey.Create(MediaScope.ForTenant(TenantId));
            await storage.SaveAsync(oldKey, new MemoryStream([1]), default);
            var upload = await SeedUploadAsync(MediaPurpose.BrandingImage, "image/png", Png);
            var reader = new FakeCafeSettingsReader { Profile = Profile(oldKey.Value) };
            var writer = new FakeCafeSettingsWriter
            {
                Response = Profile(upload.FinalMediaKey),
                Failure = CafeProfileErrors.ConcurrencyConflict(),
            };

            var result = await BrandingHandler(reader, writer).Handle(
                new ConfirmCafeLogoUploadCommand(upload.Id), default);

            Assert.Equal(CafeProfileErrors.ConcurrencyConflict(), result.Error);
            Assert.Equal(MediaUploadStatus.Pending, upload.Status);
            Assert.True(await storage.ExistsAsync(oldKey, default));
            Assert.False(await storage.ExistsAsync(Parse(upload.FinalMediaKey), default));
            Assert.True(await storage.ExistsAsync(Parse(upload.TemporaryMediaKey), default));
        }

        [Fact]
        public async Task BrandingConfirm_AfterReuploadingTemporaryKey_CannotOverwriteConfirmedFinal()
        {
            var upload = await SeedUploadAsync(MediaPurpose.BrandingImage, "image/png", Png);
            var reader = new FakeCafeSettingsReader { Profile = Profile(null) };
            var writer = new FakeCafeSettingsWriter { Response = Profile(upload.FinalMediaKey) };
            var handler = BrandingHandler(reader, writer);
            Assert.True((await handler.Handle(new ConfirmCafeLogoUploadCommand(upload.Id), default)).IsSuccess);
            var finalKey = Parse(upload.FinalMediaKey);
            var originalFinal = storage.ContentOf(finalKey);

            await storage.SaveAsync(Parse(upload.TemporaryMediaKey), new MemoryStream(OtherPng), default);
            var replay = await handler.Handle(new ConfirmCafeLogoUploadCommand(upload.Id), default);

            Assert.Equal(MediaErrors.UploadAlreadyConfirmed(), replay.Error);
            Assert.Equal(originalFinal, storage.ContentOf(finalKey));
            Assert.Equal(Png, originalFinal);
        }

        [Fact]
        public async Task BrandingConfirm_WithAnotherPurposeOrActor_IsNotFound()
        {
            var upload = await SeedUploadAsync(MediaPurpose.MenuImport, "application/pdf", Pdf);
            var reader = new FakeCafeSettingsReader { Profile = Profile(null) };
            var writer = new FakeCafeSettingsWriter { Response = Profile(upload.FinalMediaKey) };

            var result = await BrandingHandler(reader, writer).Handle(
                new ConfirmCafeLogoUploadCommand(upload.Id), default);

            Assert.Equal(MediaErrors.UploadNotFound(), result.Error);
            Assert.Empty(writer.LogoUpdates);
        }

        [Fact]
        public async Task BrandingConfirm_AfterExpiry_RejectsAndDeletesTemporary()
        {
            var upload = await SeedUploadAsync(MediaPurpose.BrandingImage, "image/png", Png);
            var reader = new FakeCafeSettingsReader { Profile = Profile(null) };
            var writer = new FakeCafeSettingsWriter { Response = Profile(upload.FinalMediaKey) };

            var result = await BrandingHandler(reader, writer, Now.Add(Lifetime)).Handle(
                new ConfirmCafeLogoUploadCommand(upload.Id), default);

            Assert.Equal(MediaErrors.UploadExpired(), result.Error);
            Assert.Equal(MediaUploadStatus.Pending, upload.Status);
            Assert.False(await storage.ExistsAsync(Parse(upload.TemporaryMediaKey), default));
            Assert.Empty(writer.LogoUpdates);
        }

        [Fact]
        public async Task MenuImportConfirm_CreatesUploadedSessionWithFinalKey()
        {
            var upload = await SeedUploadAsync(MediaPurpose.MenuImport, "application/pdf", Pdf);
            var menuStore = new FakeMenuImportStore();
            var handler = new CreateMenuImportFromUploadCommandHandler(
                menuStore,
                new MediaUploadConfirmationService(uploads, storage, new FixedTimeProvider(Now)),
                currentUser,
                tenantContext,
                new FixedTimeProvider(Now));

            var result = await handler.Handle(new CreateMenuImportFromUploadCommand(upload.Id), default);

            Assert.True(result.IsSuccess);
            var session = Assert.Single(menuStore.Added);
            Assert.Equal(MenuImportSessionStatus.Uploaded, session.Status);
            Assert.Equal(ActorId, session.CreatedBy);
            Assert.Equal(Now, session.CreatedAt);
            Assert.Equal(upload.FinalMediaKey, session.MediaKey);
            Assert.Equal(MediaUploadStatus.Confirmed, upload.Status);
            Assert.False(await storage.ExistsAsync(Parse(upload.TemporaryMediaKey), default));
            Assert.True(await storage.ExistsAsync(Parse(upload.FinalMediaKey), default));
        }

        [Fact]
        public async Task Cleanup_RemovesExpiredUploadsAndResurrectedTemporaryObjectsButNeverFinalObjects()
        {
            var now = Now.AddHours(3);
            var expired = MediaUpload.Create(
                Guid.CreateVersion7(),
                MediaKey.Create(MediaScope.ForTenant(TenantId)).Value,
                MediaKey.Create(MediaScope.ForTenant(TenantId)).Value,
                nameof(MediaPurpose.BrandingImage),
                "image/png",
                MaxBytes,
                ActorId,
                now.AddHours(-2),
                now.AddHours(-1));
            var confirmedUnexpired = MediaUpload.Create(
                Guid.CreateVersion7(),
                MediaKey.Create(MediaScope.ForTenant(TenantId)).Value,
                MediaKey.Create(MediaScope.ForTenant(TenantId)).Value,
                nameof(MediaPurpose.BrandingImage),
                "image/png",
                MaxBytes,
                ActorId,
                now.AddMinutes(-5),
                now.AddMinutes(20));
            confirmedUnexpired.Confirm(Png.Length, Convert.ToHexStringLower(SHA256.HashData(Png)), now.AddMinutes(-4));
            var confirmedExpired = MediaUpload.Create(
                Guid.CreateVersion7(),
                MediaKey.Create(MediaScope.ForTenant(TenantId)).Value,
                MediaKey.Create(MediaScope.ForTenant(TenantId)).Value,
                nameof(MediaPurpose.BrandingImage),
                "image/png",
                MaxBytes,
                ActorId,
                now.AddHours(-2),
                now.AddHours(-1));
            confirmedExpired.Confirm(Png.Length, Convert.ToHexStringLower(SHA256.HashData(Png)), now.AddHours(-2));
            var rejectedResurrected = MediaUpload.Create(
                Guid.CreateVersion7(),
                MediaKey.Create(MediaScope.ForTenant(TenantId)).Value,
                MediaKey.Create(MediaScope.ForTenant(TenantId)).Value,
                nameof(MediaPurpose.BrandingImage),
                "image/png",
                MaxBytes,
                ActorId,
                now.AddMinutes(-5),
                now.AddMinutes(20));
            rejectedResurrected.Reject(now.AddMinutes(-4));

            foreach (var item in new[] { expired, confirmedUnexpired, confirmedExpired, rejectedResurrected })
            {
                uploads.Seed(item);
                await storage.SaveAsync(Parse(item.TemporaryMediaKey), new MemoryStream(Png), default);
            }

            await storage.SaveAsync(Parse(confirmedUnexpired.FinalMediaKey), new MemoryStream(OtherPng), default);
            await storage.SaveAsync(Parse(confirmedExpired.FinalMediaKey), new MemoryStream(OtherPng), default);

            var services = new ServiceCollection();
            services.AddSingleton<CafeHub.Application.Tenancy.ITenantRegistryReader>(
                new FakeTenantRegistryReader(new TenantRegistration(
                    TenantId,
                    "cafe-one",
                    TenantLifecycleStatus.Active,
                    "tenant-secret-reference")));
            var setter = new FakeTenantContextSetter();
            services.AddSingleton<CafeHub.Application.Tenancy.ITenantContextSetter>(setter);
            services.AddSingleton<IMediaUploadStore>(uploads);
            services.AddSingleton<IMediaStorage>(storage);
            using var provider = services.BuildServiceProvider();
            var cleanup = new MediaUploadCleanupService(
                new FakeMediaUploadCleanupTenantStore([TenantId]),
                provider.GetRequiredService<IServiceScopeFactory>(),
                new FixedTimeProvider(now),
                Policy,
                NullLogger<MediaUploadCleanupService>.Instance);

            await cleanup.RunOnceAsync(default);

            Assert.NotNull(setter.LastContext);
            Assert.Null(await uploads.FindAsync(expired.Id, default));
            Assert.Null(await uploads.FindAsync(confirmedExpired.Id, default));
            Assert.NotNull(await uploads.FindAsync(confirmedUnexpired.Id, default));
            Assert.NotNull(await uploads.FindAsync(rejectedResurrected.Id, default));

            Assert.False(await storage.ExistsAsync(Parse(expired.TemporaryMediaKey), default));
            Assert.False(await storage.ExistsAsync(Parse(confirmedUnexpired.TemporaryMediaKey), default));
            Assert.False(await storage.ExistsAsync(Parse(confirmedExpired.TemporaryMediaKey), default));
            Assert.False(await storage.ExistsAsync(Parse(rejectedResurrected.TemporaryMediaKey), default));
            Assert.True(await storage.ExistsAsync(Parse(confirmedUnexpired.FinalMediaKey), default));
            Assert.True(await storage.ExistsAsync(Parse(confirmedExpired.FinalMediaKey), default));
        }

        private async Task<MediaUpload> SeedUploadAsync(
            MediaPurpose purpose, string contentType, byte[]? content)
        {
            var temporaryKey = MediaKey.Create(MediaScope.ForTenant(TenantId));
            var finalKey = MediaKey.Create(MediaScope.ForTenant(TenantId));
            var upload = MediaUpload.Create(
                Guid.CreateVersion7(),
                temporaryKey.Value,
                finalKey.Value,
                purpose.ToString(),
                contentType,
                MaxBytes,
                ActorId,
                Now,
                Now.Add(Lifetime));
            uploads.Seed(upload);

            if (content is not null)
            {
                await storage.SaveAsync(temporaryKey, new MemoryStream(content), default);
            }

            return upload;
        }

        private ConfirmCafeLogoUploadCommandHandler BrandingHandler(
            FakeCafeSettingsReader reader,
            FakeCafeSettingsWriter writer,
            DateTimeOffset? now = null)
        {
            var clock = new FixedTimeProvider(now ?? Now);
            var confirmation = new MediaUploadConfirmationService(uploads, storage, clock);
            return new ConfirmCafeLogoUploadCommandHandler(
                reader, writer, confirmation, storage, currentUser, tenantContext);
        }

        private static HmacLocalMediaUploadSignature CreateSignature()
        {
            var options = new MediaOptions
            {
                Local = new MediaLocalOptions { SigningKey = "0123456789abcdef0123456789abcdef" },
            };
            return new HmacLocalMediaUploadSignature(options);
        }

        private UploadSignedMediaCommand CommandFor(
            MediaUpload upload, HmacLocalMediaUploadSignature signature, byte[] content)
        {
            var signed = signature.Sign(
                TenantId,
                upload.Id,
                upload.TemporaryMediaKey,
                "PUT",
                upload.ContentType,
                upload.MaxBytes,
                upload.ExpiresAt);
            return new UploadSignedMediaCommand(
                upload.Id,
                upload.ExpiresAt.ToUnixTimeSeconds(),
                signed,
                upload.ContentType,
                new MemoryStream(content, writable: false));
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
