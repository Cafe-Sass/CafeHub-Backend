using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Media;
using CafeHub.Application.Promotions;
using CafeHub.Application.Promotions.Commands;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using CafeHub.UnitTests.Branches;
using CafeHub.UnitTests.Media;

namespace CafeHub.UnitTests.Promotions
{
    public sealed class CreatePromoBannerCommandHandlerTests
    {
        private const long MaxBytes = 64;

        private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid ActorId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        private static readonly byte[] Png =
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];

        private readonly FakePromoBannerStore store = new();
        private readonly FakeMediaStorage storage = new();
        private readonly FakeCurrentTenantUser currentUser = new() { TenantId = TenantId, UserId = ActorId };
        private readonly StubTenantContextAccessor tenantContext = new(
            TenantContext.Create(TenantId, "tenant-secret-reference", true, "cafe-one"));

        [Fact]
        public async Task ValidImage_CreatesAnActiveBannerWithTheTenantImageKey()
        {
            var result = await Handler().Handle(Command(Png), default);

            Assert.True(result.IsSuccess);
            var banner = Assert.Single(store.Created);
            Assert.Equal("Offer", banner.Title);
            Assert.Equal("Half price", banner.Text);
            Assert.StartsWith($"tenants/{TenantId:D}/", banner.ImageMediaKey);
            Assert.Equal(PromoBannerStatus.Active, banner.Status);
            Assert.False(storage.IsEmpty);
        }

        [Theory]
        [InlineData("wrong-signature")]
        [InlineData("oversized")]
        public async Task InvalidImage_IsRefusedAndCreatesNothing(string condition)
        {
            var content = condition == "oversized"
                ? new byte[MaxBytes + 1]
                : "not-an-image"u8.ToArray();

            var result = await Handler().Handle(Command(content), default);

            Assert.True(result.IsFailure);
            Assert.Empty(store.Created);
            Assert.True(storage.IsEmpty);
        }

        [Fact]
        public async Task MissingImage_IsRejectedBeforeTheUpload()
        {
            var result = await Handler().Handle(new CreatePromoBannerCommand(
                "Offer", "Half price", null, null, 0, null), default);

            Assert.Equal("image", Assert.Single(Assert.IsType<ValidationError>(result.Error).Errors).Field);
            Assert.True(storage.IsEmpty);
            Assert.Empty(store.Created);
        }

        [Fact]
        public async Task ActiveBannerLimit_RefusesAnotherBanner()
        {
            store.ActiveCount = PromoBanner.MaximumActiveBanners;

            var result = await Handler().Handle(Command(Png), default);

            Assert.Equal(PromotionsErrors.LimitReached(), result.Error);
            Assert.True(storage.IsEmpty);
            Assert.Empty(store.Created);
        }

        [Fact]
        public async Task StoreFailure_DeletesTheUploadedImage()
        {
            store.Failure = PromotionsErrors.ConcurrencyConflict();

            var result = await Handler().Handle(Command(Png), default);

            Assert.Equal(PromotionsErrors.ConcurrencyConflict(), result.Error);
            Assert.True(storage.IsEmpty);
        }

        [Fact]
        public async Task UnavailableActor_IsRejectedBeforeTheUpload()
        {
            currentUser.IsAuthenticated = false;

            var result = await Handler().Handle(Command(Png), default);

            Assert.Equal(AuthErrors.CurrentTenantUserUnavailable(), result.Error);
            Assert.True(storage.IsEmpty);
            Assert.Empty(store.Created);
        }

        private CreatePromoBannerCommandHandler Handler() => new(
            store,
            new MediaUploadService(storage, MaxBytes),
            storage,
            currentUser,
            tenantContext,
            new FixedTimeProvider(Now));

        private static CreatePromoBannerCommand Command(byte[] content) => new(
            "Offer", "Half price", null, null, 0, new MemoryStream(content, writable: false));
    }
}
