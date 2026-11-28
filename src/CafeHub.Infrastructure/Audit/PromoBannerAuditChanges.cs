using System.Globalization;
using CafeHub.Application.Audit;
using CafeHub.Domain.Tenants;

namespace CafeHub.Infrastructure.Audit
{
    internal sealed record PromoBannerAuditValues(
        string Title,
        string Text,
        DateTimeOffset? StartsAt,
        DateTimeOffset? EndsAt,
        int SortOrder,
        PromoBannerStatus Status)
    {
        internal static PromoBannerAuditValues From(PromoBanner banner) => new(
            banner.Title,
            banner.Text,
            banner.StartsAt,
            banner.EndsAt,
            banner.SortOrder,
            banner.Status);
    }

    internal static class PromoBannerAuditChanges
    {
        internal static TenantAuditChanges Created(PromoBanner banner) => TenantAuditChanges.Create(
        [
            new("Title", null, banner.Title),
            new("Text", null, banner.Text),
            new("Image", null, "present"),
            new("StartsAt", null, Format(banner.StartsAt)),
            new("EndsAt", null, Format(banner.EndsAt)),
            new("SortOrder", null, banner.SortOrder.ToString(CultureInfo.InvariantCulture)),
            new("Status", null, banner.Status.ToString()),
        ]);

        internal static TenantAuditChanges Updated(PromoBannerAuditValues before, PromoBanner banner) =>
            TenantAuditChanges.Update(
            [
                new("Title", before.Title, banner.Title),
                new("Text", before.Text, banner.Text),
                new("StartsAt", Format(before.StartsAt), Format(banner.StartsAt)),
                new("EndsAt", Format(before.EndsAt), Format(banner.EndsAt)),
            ]);

        internal static TenantAuditChanges StatusChanged(PromoBannerStatus before, PromoBanner banner) =>
            TenantAuditChanges.Update([new("Status", before.ToString(), banner.Status.ToString())]);

        internal static TenantAuditChanges Reordered(int before, PromoBanner banner) =>
            TenantAuditChanges.Update(
                [new("SortOrder", before.ToString(CultureInfo.InvariantCulture),
                    banner.SortOrder.ToString(CultureInfo.InvariantCulture))]);

        private static string? Format(DateTimeOffset? value) =>
            value?.ToString("O", CultureInfo.InvariantCulture);
    }
}
