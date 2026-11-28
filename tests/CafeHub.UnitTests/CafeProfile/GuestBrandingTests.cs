using CafeHub.Application.CafeProfile.DTOs;
using CafeHub.Domain.Tenants;

namespace CafeHub.UnitTests.CafeProfile
{
    public sealed class GuestBrandingTests
    {
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        [Fact]
        public void From_MapsExactlyTheApprovedBrandingFields()
        {
            var settings = Settings("Cafe One", "tenants/a/logo", "#112233", "#445566", "#778899",
                "+1-555", "cafe@example.com", "1 Main St");

            var branding = GuestBranding.From(settings);

            Assert.Equal(
                ["Name", "LogoMediaReference", "PrimaryColor", "SecondaryColor", "AccentColor",
                    "ContactPhone", "ContactEmail", "ContactAddress"],
                typeof(GuestBranding).GetProperties().Select(property => property.Name));
            Assert.Equal("Cafe One", branding.Name);
            Assert.Equal("tenants/a/logo", branding.LogoMediaReference);
            Assert.Equal("#112233", branding.PrimaryColor);
            Assert.Equal("#445566", branding.SecondaryColor);
            Assert.Equal("#778899", branding.AccentColor);
            Assert.Equal("+1-555", branding.ContactPhone);
            Assert.Equal("cafe@example.com", branding.ContactEmail);
            Assert.Equal("1 Main St", branding.ContactAddress);
        }

        [Fact]
        public void From_NeverMixesBrandingBetweenCafes()
        {
            var first = GuestBranding.From(Settings("Cafe One", "tenants/a/logo", "#112233", null, null,
                "111", "one@example.com", "One St"));
            var second = GuestBranding.From(Settings("Cafe Two", "tenants/b/logo", "#aabbcc", null, null,
                "222", "two@example.com", "Two St"));

            Assert.Equal("Cafe One", first.Name);
            Assert.Equal("tenants/a/logo", first.LogoMediaReference);
            Assert.DoesNotContain("Cafe Two", first.Name);
            Assert.Equal("Cafe Two", second.Name);
            Assert.Equal("tenants/b/logo", second.LogoMediaReference);
        }

        private static CafeSettings Settings(
            string name,
            string? logo,
            string? primary,
            string? secondary,
            string? accent,
            string? phone,
            string? email,
            string? address) => CafeSettings.Create(
                Guid.NewGuid(), name, logo, primary, secondary, accent, phone, email, address, "UTC", Now);
    }
}
