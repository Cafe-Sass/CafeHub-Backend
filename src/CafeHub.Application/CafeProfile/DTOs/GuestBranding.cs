using CafeHub.Domain.Tenants;

namespace CafeHub.Application.CafeProfile.DTOs
{
    public sealed record GuestBranding(
        string Name,
        string? LogoMediaReference,
        string? PrimaryColor,
        string? SecondaryColor,
        string? AccentColor,
        string? ContactPhone,
        string? ContactEmail,
        string? ContactAddress)
    {
        public static GuestBranding From(CafeSettings settings) => new(
            settings.CafeName,
            settings.LogoMediaReference,
            settings.PrimaryColor,
            settings.SecondaryColor,
            settings.AccentColor,
            settings.ContactPhone,
            settings.ContactEmail,
            settings.ContactAddress);
    }
}
