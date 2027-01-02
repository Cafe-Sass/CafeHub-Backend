using CafeHub.Application.Media;
using CafeHub.Infrastructure.Media;

namespace CafeHub.UnitTests.Media
{
    public sealed class MediaUploadSigningTests
    {
        private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid UploadId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly DateTimeOffset ExpiresAt = new(2026, 12, 20, 10, 5, 0, TimeSpan.Zero);

        private static HmacLocalMediaUploadSignature Signature(string key = "0123456789abcdef0123456789abcdef")
        {
            return new HmacLocalMediaUploadSignature(new MediaOptions
            {
                Local = new MediaLocalOptions { SigningKey = key },
            });
        }

        private static string Sign(
            HmacLocalMediaUploadSignature signer,
            string key = "tenants/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/0123456789abcdef0123456789abcdef",
            string method = "PUT",
            string contentType = "image/png",
            long maxBytes = 1024,
            DateTimeOffset? expiresAt = null) =>
            signer.Sign(TenantId, UploadId, key, method, contentType, maxBytes, expiresAt ?? ExpiresAt);

        [Fact]
        public void Verify_AcceptsTheExactSignedValues()
        {
            var signer = Signature();
            var token = Sign(signer);

            Assert.True(signer.Verify(
                TenantId,
                UploadId,
                "tenants/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/0123456789abcdef0123456789abcdef",
                "PUT",
                "image/png",
                1024,
                ExpiresAt,
                token));
        }

        [Fact]
        public void Verify_RejectsEveryTamperedField()
        {
            var signer = Signature();
            var token = Sign(signer);
            const string key = "tenants/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/0123456789abcdef0123456789abcdef";

            Assert.False(signer.Verify(Guid.NewGuid(), UploadId, key, "PUT", "image/png", 1024, ExpiresAt, token));
            Assert.False(signer.Verify(TenantId, Guid.NewGuid(), key, "PUT", "image/png", 1024, ExpiresAt, token));
            Assert.False(signer.Verify(TenantId, UploadId, key + "0", "PUT", "image/png", 1024, ExpiresAt, token));
            Assert.False(signer.Verify(TenantId, UploadId, key, "POST", "image/png", 1024, ExpiresAt, token));
            Assert.False(signer.Verify(TenantId, UploadId, key, "PUT", "image/jpeg", 1024, ExpiresAt, token));
            Assert.False(signer.Verify(TenantId, UploadId, key, "PUT", "image/png", 1025, ExpiresAt, token));
            Assert.False(signer.Verify(TenantId, UploadId, key, "PUT", "image/png", 1024, ExpiresAt.AddSeconds(1), token));
        }

        [Fact]
        public void Verify_WithAnotherKeyOrMalformedToken_ReturnsFalse()
        {
            var token = Sign(Signature());

            Assert.False(Signature("abcdef0123456789abcdef0123456789").Verify(
                TenantId,
                UploadId,
                "tenants/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/0123456789abcdef0123456789abcdef",
                "PUT",
                "image/png",
                1024,
                ExpiresAt,
                token));
            Assert.False(Signature().Verify(
                TenantId,
                UploadId,
                "tenants/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/0123456789abcdef0123456789abcdef",
                "PUT",
                "image/png",
                1024,
                ExpiresAt,
                "not-base64!"));
            Assert.False(Signature().Verify(
                TenantId,
                UploadId,
                "tenants/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/0123456789abcdef0123456789abcdef",
                "PUT",
                "image/png",
                1024,
                ExpiresAt,
                null));
        }

        [Fact]
        public void Verify_WithAnUnconfiguredKey_ReturnsFalse()
        {
            var signer = Signature(string.Empty);

            Assert.False(signer.Verify(
                TenantId,
                UploadId,
                "tenants/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/0123456789abcdef0123456789abcdef",
                "PUT",
                "image/png",
                1024,
                ExpiresAt,
                "Zm9yZ2Vk"));
            Assert.Throws<InvalidOperationException>(() => Sign(signer));
        }

        [Fact]
        public void MediaContentTypes_ParsesKnownTypesAndRejectsOthers()
        {
            Assert.True(MediaContentTypes.TryParse(" IMAGE/PNG ", out var png));
            Assert.Equal(MediaContentType.Png, png);
            Assert.True(MediaContentTypes.TryParse("application/pdf", out var pdf));
            Assert.Equal(MediaContentType.Pdf, pdf);
            Assert.False(MediaContentTypes.TryParse("image/svg+xml", out _));
            Assert.False(MediaContentTypes.TryParse(null, out _));
        }

        [Fact]
        public void PreSignedPurposes_AreLimitedToBrandingAndMenuImport()
        {
            Assert.Equal(
                [MediaPurpose.BrandingImage, MediaPurpose.MenuImport],
                MediaPresignedPurposes.All);
            Assert.True(MediaPresignedPurposes.Supports(MediaPurpose.BrandingImage));
            Assert.True(MediaPresignedPurposes.Supports(MediaPurpose.MenuImport));
            Assert.False(MediaPresignedPurposes.Supports(MediaPurpose.PaymentProof));
            Assert.False(MediaPresignedPurposes.Supports(MediaPurpose.RefundEvidence));
        }
    }
}
