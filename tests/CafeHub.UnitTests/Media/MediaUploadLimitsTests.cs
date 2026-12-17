using CafeHub.Application.Media;
using CafeHub.Infrastructure.Media;

namespace CafeHub.UnitTests.Media
{
    public sealed class MediaUploadLimitsTests
    {
        [Fact]
        public void MediaOptionsDefault_MatchesTheSharedUploadLimit()
        {
            Assert.Equal(MediaUploadLimits.MaxFileBytes, MediaOptions.DefaultMaxBytes);
            Assert.Equal(5242880, MediaUploadLimits.MaxFileBytes);
        }

        [Fact]
        public void AllPurposes_UseTheSharedAllowedContentTypes()
        {
            foreach (var purpose in Enum.GetValues<MediaPurpose>())
            {
                Assert.Equal(
                    MediaUploadLimits.AllowedContentTypes(purpose),
                    MediaPurposes.AllowedContentTypes(purpose));

                foreach (var contentType in Enum.GetValues<MediaContentType>())
                {
                    Assert.Equal(
                        MediaUploadLimits.AllowedContentTypes(purpose).Contains(contentType),
                        MediaPurposes.Allows(purpose, contentType));
                }
            }
        }

        [Fact]
        public void Describe_StatesTheSharedMaximumAndAcceptedContentTypes()
        {
            var description = MediaUploadLimits.Describe(
                MediaPurpose.RefundEvidence,
                MediaUploadLimits.MaxFileBytes);

            Assert.Contains(MediaUploadLimits.MaxFileBytes.ToString(), description, StringComparison.Ordinal);
            Assert.Contains("image/jpeg", description, StringComparison.Ordinal);
            Assert.Contains("image/png", description, StringComparison.Ordinal);
            Assert.Contains("image/webp", description, StringComparison.Ordinal);
            Assert.Contains("application/pdf", description, StringComparison.Ordinal);
        }

        [Fact]
        public void Describe_ForImages_OmitsPdf()
        {
            var description = MediaUploadLimits.Describe(
                MediaPurpose.BrandingImage,
                MediaUploadLimits.MaxFileBytes);

            Assert.DoesNotContain("application/pdf", description, StringComparison.Ordinal);
        }
    }
}
