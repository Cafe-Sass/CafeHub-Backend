using System.Text;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.CafeProfile;
using CafeHub.Application.CafeProfile.Commands;
using CafeHub.Application.CafeProfile.DTOs;
using CafeHub.Application.Identity;
using CafeHub.Application.Media;
using CafeHub.Application.Tenancy;
using CafeHub.UnitTests.Branches;
using CafeHub.UnitTests.Media;

namespace CafeHub.UnitTests.CafeProfile
{
    public sealed class UpdateCafeLogoCommandHandlerTests
    {
        private const long MaxBytes = 64;

        private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid ActorId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

        private static readonly byte[] Png =
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];

        private readonly FakeCafeSettingsReader reader = new();
        private readonly FakeCafeSettingsWriter writer = new();
        private readonly FakeMediaStorage storage = new();
        private readonly FakeCurrentTenantUser currentUser = new() { TenantId = TenantId, UserId = ActorId };
        private readonly StubTenantContextAccessor tenantContext = new(
            TenantContext.Create(TenantId, "tenant-secret-reference", true, "cafe-one"));

        [Fact]
        public async Task ValidImage_StoresTheLogoReplacesTheOldFileAndReturnsTheProfile()
        {
            var oldKey = MediaKey.Create(MediaScope.ForTenant(TenantId));
            await storage.SaveAsync(oldKey, new MemoryStream([1]), default);
            reader.Profile = Profile(oldKey.Value);
            var updated = Profile("tenants/new/logo");
            writer.Response = updated;

            var result = await Handler().Handle(Command(Png), default);

            Assert.True(result.IsSuccess);
            Assert.Same(updated, result.Value);
            var call = Assert.Single(writer.LogoUpdates);
            Assert.Equal(ActorId, call.ActorId);
            Assert.StartsWith($"tenants/{TenantId:D}/", call.Reference);
            Assert.False(await storage.ExistsAsync(oldKey, default));
            Assert.True(MediaKey.TryParse(call.Reference, out var newKey));
            Assert.True(await storage.ExistsAsync(newKey!, default));
        }

        [Fact]
        public async Task WrongSignature_IsRefusedAndLeavesTheOldFileAndProfileUntouched()
        {
            var oldKey = MediaKey.Create(MediaScope.ForTenant(TenantId));
            await storage.SaveAsync(oldKey, new MemoryStream([1]), default);
            reader.Profile = Profile(oldKey.Value);

            var result = await Handler().Handle(Command(Encoding.ASCII.GetBytes("not-an-image")), default);

            Assert.Equal(MediaErrors.InvalidFile(), result.Error);
            Assert.Empty(writer.LogoUpdates);
            Assert.True(await storage.ExistsAsync(oldKey, default));
            Assert.Equal(1, storage.Count);
        }

        [Fact]
        public async Task OversizedImage_IsRefusedBeforeStoringAnything()
        {
            reader.Profile = Profile(null);

            var result = await Handler().Handle(Command(new byte[MaxBytes + 1]), default);

            Assert.Equal(MediaErrors.TooLarge(), result.Error);
            Assert.Empty(writer.LogoUpdates);
            Assert.True(storage.IsEmpty);
        }

        [Fact]
        public async Task MissingContent_IsRejectedWithoutUploading()
        {
            reader.Profile = Profile(null);

            var result = await Handler().Handle(new UpdateCafeLogoCommand(null), default);

            Assert.Equal("file", Assert.Single(Assert.IsType<ValidationError>(result.Error).Errors).Field);
            Assert.True(storage.IsEmpty);
            Assert.Empty(writer.LogoUpdates);
        }

        [Fact]
        public async Task UnavailableActor_IsRejectedBeforeTheUpload()
        {
            currentUser.IsAuthenticated = false;
            reader.Profile = Profile(null);

            var result = await Handler().Handle(Command(Png), default);

            Assert.Equal(AuthErrors.CurrentTenantUserUnavailable(), result.Error);
            Assert.True(storage.IsEmpty);
            Assert.Empty(writer.LogoUpdates);
        }

        [Fact]
        public async Task MissingProfile_IsNotFound()
        {
            var result = await Handler().Handle(Command(Png), default);

            Assert.Equal(CafeProfileErrors.NotFound(), result.Error);
            Assert.True(storage.IsEmpty);
        }

        [Fact]
        public async Task WriterFailure_KeepsThePreviousLogo()
        {
            var oldKey = MediaKey.Create(MediaScope.ForTenant(TenantId));
            await storage.SaveAsync(oldKey, new MemoryStream([1]), default);
            reader.Profile = Profile(oldKey.Value);
            writer.Failure = CafeProfileErrors.ConcurrencyConflict();

            var result = await Handler().Handle(Command(Png), default);

            Assert.Equal(CafeProfileErrors.ConcurrencyConflict(), result.Error);
            Assert.True(await storage.ExistsAsync(oldKey, default));
            Assert.Equal(2, storage.Count);
        }

        [Fact]
        public void Validator_RequiresAFile()
        {
            var validator = new UpdateCafeLogoCommandValidator();

            Assert.False(validator.Validate(new UpdateCafeLogoCommand(null)).IsValid);
            using var content = new MemoryStream(Png);
            Assert.True(validator.Validate(new UpdateCafeLogoCommand(content)).IsValid);
        }

        private UpdateCafeLogoCommandHandler Handler() => new(
            reader,
            writer,
            new MediaUploadService(storage, MaxBytes),
            storage,
            currentUser,
            tenantContext);

        private static UpdateCafeLogoCommand Command(byte[] content) =>
            new(new MemoryStream(content, writable: false));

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
