using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Media;
using CafeHub.Application.Menu.Commands;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using CafeHub.UnitTests.Branches;
using CafeHub.UnitTests.Media;

namespace CafeHub.UnitTests.Menu.Commands
{
    public sealed class CreateMenuImportSessionCommandHandlerTests
    {
        private const long MaxBytes = 64;

        private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid ActorId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        private static readonly byte[] Jpeg =
            [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01];

        private static readonly byte[] Pdf = "%PDF-1.4"u8.ToArray();

        private readonly FakeMenuImportStore store = new();
        private readonly FakeMediaStorage storage = new();
        private readonly FakeCurrentTenantUser currentUser = new() { TenantId = TenantId, UserId = ActorId };
        private readonly StubTenantContextAccessor tenantContext = new(
            TenantContext.Create(TenantId, "tenant-secret-reference", true, "cafe-one"));

        [Theory]
        [InlineData("jpeg")]
        [InlineData("pdf")]
        public async Task ValidMenuFiles_CreateAnUploadedSessionForTheTenant(string kind)
        {
            var result = await Handler().Handle(Command(kind == "jpeg" ? Jpeg : Pdf), default);

            Assert.True(result.IsSuccess);
            var session = Assert.Single(store.Added);
            Assert.Equal(MenuImportSessionStatus.Uploaded, session.Status);
            Assert.Equal(ActorId, session.CreatedBy);
            Assert.Equal(Now, session.CreatedAt);
            Assert.StartsWith($"tenants/{TenantId:D}/", session.MediaKey);
            Assert.False(storage.IsEmpty);
            Assert.Equal(MenuImportSessionStatus.Uploaded.ToString(), result.Value.Status);
        }

        [Fact]
        public async Task WrongSignature_IsRefusedAndLeavesNothingBehind()
        {
            var result = await Handler().Handle(Command("not-a-real-menu-file"u8.ToArray()), default);

            Assert.Equal(MediaErrors.InvalidFile(), result.Error);
            Assert.Empty(store.Added);
            Assert.True(storage.IsEmpty);
        }

        [Fact]
        public async Task OversizedUpload_IsRefusedAndLeavesNothingBehind()
        {
            var oversized = new byte[MaxBytes + 1];
            Jpeg.CopyTo(oversized, 0);

            var result = await Handler().Handle(Command(oversized), default);

            Assert.Equal(MediaErrors.TooLarge(), result.Error);
            Assert.Empty(store.Added);
            Assert.True(storage.IsEmpty);
        }

        [Fact]
        public async Task EmptyUpload_IsRefusedUniformly()
        {
            var result = await Handler().Handle(Command([]), default);

            Assert.Equal(MediaErrors.InvalidFile(), result.Error);
            Assert.Empty(store.Added);
        }

        [Fact]
        public async Task MissingContent_IsRejectedBeforeTheUpload()
        {
            var result = await Handler().Handle(new CreateMenuImportSessionCommand(null), default);

            Assert.Equal("file", Assert.Single(Assert.IsType<ValidationError>(result.Error).Errors).Field);
            Assert.Empty(store.Added);
            Assert.True(storage.IsEmpty);
        }

        [Fact]
        public async Task UnavailableTenantActor_IsRejectedBeforeTheUpload()
        {
            currentUser.IsAuthenticated = false;

            var result = await Handler().Handle(Command(Jpeg), default);

            Assert.Equal(AuthErrors.CurrentTenantUserUnavailable(), result.Error);
            Assert.Empty(store.Added);
            Assert.True(storage.IsEmpty);
        }

        [Fact]
        public void Validator_RequiresAFile()
        {
            var validator = new CreateMenuImportSessionCommandValidator();

            Assert.False(validator.Validate(new CreateMenuImportSessionCommand(null)).IsValid);
            using var content = new MemoryStream(Jpeg);
            Assert.True(validator.Validate(new CreateMenuImportSessionCommand(content)).IsValid);
        }

        private CreateMenuImportSessionCommandHandler Handler() => new(
            store,
            new MediaUploadService(storage, MaxBytes),
            currentUser,
            tenantContext,
            new FixedTimeProvider(Now));

        private static CreateMenuImportSessionCommand Command(byte[] content) =>
            new(new MemoryStream(content, writable: false));
    }
}
