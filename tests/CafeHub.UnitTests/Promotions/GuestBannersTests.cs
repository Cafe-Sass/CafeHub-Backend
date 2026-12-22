using System.Text.Json;
using CafeHub.Application.CafeProfile.Contracts;
using CafeHub.Application.CafeProfile.DTOs;
using CafeHub.Application.Media;
using CafeHub.Application.Media.Queries;
using CafeHub.Application.Promotions.Contracts;
using CafeHub.Application.Promotions.DTOs;
using CafeHub.Application.Promotions.Queries;
using CafeHub.Application.Tables;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using CafeHub.UnitTests.Branches;
using CafeHub.UnitTests.Media;

namespace CafeHub.UnitTests.Promotions
{
    public sealed class GuestBannersTests
    {
        private const string Code = "Abcdefghijklmnopqrstuv";
        private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid ActorId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

        [Fact]
        public async Task GuestBanners_ReturnOnlyActiveBannersInsideTheirWindowInStableOrder()
        {
            var store = new FakeGuestPromoStore
            {
                Banners =
                [
                    Banner("Second", 2),
                    Banner("First", 1),
                    Banner("Future", 0, startsAt: Now.AddMinutes(1)),
                    Banner("Ended", 3, endsAt: Now),
                    Banner("Last", 4, endsAt: Now.AddMinutes(1)),
                    Banner("Inactive", 0, status: PromoBannerStatus.Inactive),
                    Banner("Starting", 5, startsAt: Now),
                ],
            };

            var result = await Handler(store).Handle(new GetGuestBannersQuery(Code), default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            Assert.Equal(
                new[] { "First", "Second", "Last", "Starting" },
                result.Value.Select(banner => banner.Title));
            Assert.All(result.Value, banner => Assert.False(string.IsNullOrWhiteSpace(banner.ImageMediaKey)));
        }

        [Fact]
        public async Task GuestBanners_NeverExposeInternalIdentifiersOrAuditValues()
        {
            var store = new FakeGuestPromoStore { Banners = [Banner("Offer", 0)] };

            var result = await Handler(store).Handle(new GetGuestBannersQuery(Code), default);

            var json = JsonSerializer.Serialize(result.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.DoesNotContain("id", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("status", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("sortOrder", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("concurrency", json, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task GuestBanners_AnInvalidOrUnknownCodeIsTheUniformNotFoundWithoutAStoreRead()
        {
            foreach (var code in new[] { null, string.Empty, "short", "Abcdefghijklmnopqrstu+" })
            {
                var store = new FakeGuestPromoStore();
                var result = await Handler(store).Handle(new GetGuestBannersQuery(code), default);

                Assert.False(result.IsSuccess);
                Assert.Equal(GuestQrErrors.NotFoundCode, result.Error!.Code);
                Assert.Equal(0, store.ListReads);
            }

            var unknownStore = new FakeGuestPromoStore { Banners = null };
            var unknown = await Handler(unknownStore).Handle(new GetGuestBannersQuery(Code), default);

            Assert.Equal(GuestQrErrors.NotFoundCode, unknown.Error!.Code);
        }

        [Fact]
        public async Task GuestBanners_AnInactiveTenantContextIsTheUniformNotFound()
        {
            var store = new FakeGuestPromoStore { Banners = [Banner("Offer", 0)] };

            var result = await new GetGuestBannersQueryHandler(
                    store,
                    new StubTenantContextAccessor(TenantContext.Create(TenantId, "reference", false)),
                    new FixedTimeProvider(Now))
                .Handle(new GetGuestBannersQuery(Code), default);

            Assert.Equal(GuestQrErrors.NotFoundCode, result.Error!.Code);
            Assert.Equal(0, store.ListReads);
        }

        [Fact]
        public async Task GuestMedia_ServesTheLogoAndAnActiveBannerOfTheResolvedTenant()
        {
            var storage = new FakeMediaStorage();
            var logoKey = await SaveAsync(storage, PngBytes);
            var bannerKey = await SaveAsync(storage, JpegBytes);
            var store = new FakeGuestPromoStore();
            store.PublicKeys.Add(bannerKey.Value);
            var handler = MediaHandler(storage, store, Profile(logoKey.Value));

            var logo = await handler.Handle(new GetGuestMediaQuery(logoKey.Value), default);
            var banner = await handler.Handle(new GetGuestMediaQuery(bannerKey.Value), default);

            Assert.True(logo.IsSuccess, logo.Error?.Code);
            Assert.Equal("image/png", logo.Value.ContentType);
            Assert.True(banner.IsSuccess, banner.Error?.Code);
            Assert.Equal("image/jpeg", banner.Value.ContentType);
        }

        [Fact]
        public async Task GuestMedia_NeverServesAnotherTenantAProofOrANonPublicKey()
        {
            var storage = new FakeMediaStorage();
            var foreignKey = await SaveAsync(storage, PngBytes, tenantId: Guid.NewGuid());
            var proofKey = await SaveAsync(storage, PngBytes);
            var inactiveKey = await SaveAsync(storage, PngBytes);
            var endedKey = await SaveAsync(storage, PngBytes);
            var store = new FakeGuestPromoStore();
            store.PublicKeys.Add(foreignKey.Value);
            var handler = MediaHandler(storage, store, Profile(null));

            foreach (var reference in new[] { foreignKey.Value, proofKey.Value, inactiveKey.Value, endedKey.Value })
            {
                var result = await handler.Handle(new GetGuestMediaQuery(reference), default);

                Assert.False(result.IsSuccess);
                Assert.Equal(GuestQrErrors.NotFoundCode, result.Error!.Code);
            }

            var malformed = await handler.Handle(new GetGuestMediaQuery("tenants/not-a-tenant/file"), default);
            Assert.Equal(GuestQrErrors.NotFoundCode, malformed.Error!.Code);
        }

        [Fact]
        public async Task GuestMedia_AMissingFileOrNonImageContentIsNotFound()
        {
            var storage = new FakeMediaStorage();
            var missingKey = MediaKey.Create(MediaScope.ForTenant(TenantId));
            var pdfKey = await SaveAsync(storage, PdfBytes);
            var store = new FakeGuestPromoStore();
            store.PublicKeys.Add(pdfKey.Value);
            var handler = MediaHandler(storage, store, Profile(missingKey.Value));

            var missing = await handler.Handle(new GetGuestMediaQuery(missingKey.Value), default);
            var pdf = await handler.Handle(new GetGuestMediaQuery(pdfKey.Value), default);

            Assert.Equal(GuestQrErrors.NotFoundCode, missing.Error!.Code);
            Assert.Equal(GuestQrErrors.NotFoundCode, pdf.Error!.Code);
        }

        [Fact]
        public async Task GuestMedia_ReturnedStreamStartsAtTheBeginning()
        {
            var storage = new FakeMediaStorage();
            var key = await SaveAsync(storage, PngBytes);
            var handler = MediaHandler(storage, new FakeGuestPromoStore(), Profile(key.Value));

            var result = await handler.Handle(new GetGuestMediaQuery(key.Value), default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            await using var content = result.Value!.Content;
            Assert.Equal(0, content.Position);
            using var copy = new MemoryStream();
            await content.CopyToAsync(copy);
            Assert.Equal(PngBytes, copy.ToArray());
        }

        [Fact]
        public async Task GuestMedia_AnInactiveTenantContextIsTheUniformNotFound()
        {
            var storage = new FakeMediaStorage();
            var key = await SaveAsync(storage, PngBytes);
            var store = new FakeGuestPromoStore();
            var handler = new GetGuestMediaQueryHandler(
                storage,
                new StubCafeSettingsReader { Profile = Profile(key.Value) },
                store,
                new StubTenantContextAccessor(TenantContext.Create(TenantId, "reference", false)),
                new FixedTimeProvider(Now));

            var result = await handler.Handle(new GetGuestMediaQuery(key.Value), default);

            Assert.Equal(GuestQrErrors.NotFoundCode, result.Error!.Code);
            Assert.Equal(0, store.KeyReads);
        }

        private static readonly byte[] PngBytes =
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02, 0x03, 0x04];

        private static readonly byte[] JpegBytes = [0xFF, 0xD8, 0xFF, 0xE0, 0x01, 0x02, 0x03, 0x04];

        private static readonly byte[] PdfBytes = [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34];

        private static GetGuestBannersQueryHandler Handler(FakeGuestPromoStore store) =>
            new(store, new StubTenantContextAccessor(TenantContext.Create(TenantId, "reference", true)), new FixedTimeProvider(Now));

        private static GetGuestMediaQueryHandler MediaHandler(
            FakeMediaStorage storage, FakeGuestPromoStore store, CafeProfileResponse? profile) =>
            new(
                storage,
                new StubCafeSettingsReader { Profile = profile },
                store,
                new StubTenantContextAccessor(TenantContext.Create(TenantId, "reference", true)),
                new FixedTimeProvider(Now));

        private static async Task<MediaKey> SaveAsync(FakeMediaStorage storage, byte[] bytes, Guid? tenantId = null)
        {
            var key = MediaKey.Create(MediaScope.ForTenant(tenantId ?? TenantId));
            using var content = new MemoryStream(bytes);
            var saved = await storage.SaveAsync(key, content, default);
            Assert.True(saved.IsSuccess, saved.Error?.Code);
            return key;
        }

        private static CafeProfileResponse Profile(string? logoMediaReference) => new()
        {
            CafeName = "Cafe",
            LogoMediaReference = logoMediaReference,
            PrimaryColor = "#111111",
            SecondaryColor = "#222222",
            AccentColor = "#333333",
            ContactPhone = "+1-555",
            ContactEmail = "cafe@example.com",
            ContactAddress = "Street 1",
            Timezone = "Africa/Cairo",
            Currency = "EGP",
            ConcurrencyToken = "1",
        };

        private static PromoBanner Banner(
            string title,
            int sortOrder,
            DateTimeOffset? startsAt = null,
            DateTimeOffset? endsAt = null,
            PromoBannerStatus status = PromoBannerStatus.Active)
        {
            var banner = PromoBanner.Create(
                Guid.CreateVersion7(),
                title,
                $"{title} text",
                $"tenants/{TenantId:D}/{Guid.NewGuid():N}",
                startsAt,
                endsAt,
                sortOrder,
                Now,
                ActorId);
            if (status != PromoBannerStatus.Active)
            {
                banner.ChangeStatus(status, Now, ActorId);
            }

            return banner;
        }

        private sealed class FakeGuestPromoStore : IGuestPromoStore
        {
            public IReadOnlyList<PromoBanner>? Banners { get; set; } = [];

            public HashSet<string> PublicKeys { get; } = new(StringComparer.Ordinal);

            public int ListReads { get; private set; }

            public int KeyReads { get; private set; }

            public Task<IReadOnlyList<PromoBanner>?> ListByQrCodeAsync(
                string qrCode, CancellationToken cancellationToken)
            {
                ListReads++;
                return Task.FromResult(Banners);
            }

            public Task<bool> IsPublicImageKeyAsync(
                string mediaKey, DateTimeOffset now, CancellationToken cancellationToken)
            {
                KeyReads++;
                return Task.FromResult(PublicKeys.Contains(mediaKey));
            }
        }

        private sealed class StubCafeSettingsReader : ICafeSettingsReader
        {
            public CafeProfileResponse? Profile { get; set; }

            public Task<CafeProfileResponse?> GetAsync(CancellationToken cancellationToken) =>
                Task.FromResult(Profile);
        }
    }
}
