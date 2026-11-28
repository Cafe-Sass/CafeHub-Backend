using System.Globalization;
using CafeHub.Application.Audit;
using CafeHub.Domain.Tenants;

namespace CafeHub.Infrastructure.Audit
{
    internal static class MenuImportAuditChanges
    {
        internal static TenantAuditChanges Applied(MenuImportSession session) => TenantAuditChanges.Update(
        [
            new(nameof(MenuImportSession.Status),
                MenuImportSessionStatus.Extracted.ToString(), MenuImportSessionStatus.Applied.ToString()),
            new(nameof(MenuImportSession.CreatedCategoryCount), "0",
                session.CreatedCategoryCount.ToString(CultureInfo.InvariantCulture)),
            new(nameof(MenuImportSession.CreatedProductCount), "0",
                session.CreatedProductCount.ToString(CultureInfo.InvariantCulture)),
        ]);
    }
}
