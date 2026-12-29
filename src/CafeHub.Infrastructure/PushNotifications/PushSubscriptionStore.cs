using CafeHub.Application.Identity;
using CafeHub.Application.PushNotifications;
using CafeHub.Application.PushNotifications.Contracts;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Persistence.Tenant;
using Microsoft.EntityFrameworkCore;

namespace CafeHub.Infrastructure.PushNotifications
{
    internal sealed class PushSubscriptionStore(TenantDbContext context) : IPushSubscriptionStore
    {
        public async Task<Guid> UpsertAsync(
            Guid userId,
            string endpoint,
            string p256dh,
            string auth,
            DateTimeOffset? expiresAt,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            var subscription = await context.PushSubscriptions
                .FirstOrDefaultAsync(row => row.Endpoint == endpoint, cancellationToken);
            if (subscription is null)
            {
                subscription = PushSubscription.Create(
                    Guid.CreateVersion7(),
                    userId,
                    endpoint,
                    p256dh,
                    auth,
                    expiresAt,
                    now);
                context.PushSubscriptions.Add(subscription);
            }
            else
            {
                subscription.Update(userId, p256dh, auth, expiresAt, now);
            }

            await context.SaveChangesAsync(cancellationToken);
            return subscription.Id;
        }

        public async Task<bool> DeleteOwnAsync(Guid id, Guid userId, CancellationToken cancellationToken)
        {
            var deleted = await context.PushSubscriptions
                .Where(subscription => subscription.Id == id && subscription.UserId == userId)
                .ExecuteDeleteAsync(cancellationToken);
            return deleted > 0;
        }

        public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
        {
            var deleted = await context.PushSubscriptions
                .Where(subscription => subscription.Id == id)
                .ExecuteDeleteAsync(cancellationToken);
            return deleted > 0;
        }

        public async Task<IReadOnlyList<PushDeliverySubscription>> ListDeliverableAsync(
            Guid branchId,
            IReadOnlyList<Guid> stationIds,
            bool hasUnroutedItems,
            DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(stationIds);

            await context.PushSubscriptions
                .Where(subscription => subscription.ExpiresAt != null && subscription.ExpiresAt <= now)
                .ExecuteDeleteAsync(cancellationToken);

            var ownerIds = await context.TenantUsers
                .Where(user => user.UserKind == TenantUserKind.Owner && user.DeletedAt == null)
                .Select(user => user.Id)
                .ToListAsync(cancellationToken);

            var staffIds = await ListOrdersViewStaffIdsAsync(branchId, cancellationToken);
            var assignments = staffIds.Count == 0
                ? []
                : await context.TenantUserStations
                    .Where(assignment => staffIds.Contains(assignment.TenantUserId)
                        && context.Stations.Any(station =>
                            station.Id == assignment.StationId
                            && station.Status == StationStatus.Active
                            && station.BranchId == branchId))
                    .Select(assignment => new { assignment.TenantUserId, assignment.StationId })
                    .ToListAsync(cancellationToken);

            var candidates = new List<PushRecipientCandidate>();
            candidates.AddRange(ownerIds.Select(userId => new PushRecipientCandidate(userId, IsOwner: true, null)));
            foreach (var userId in staffIds)
            {
                var visible = assignments
                    .Where(assignment => assignment.TenantUserId == userId)
                    .Select(assignment => assignment.StationId)
                    .Distinct()
                    .ToList();
                candidates.Add(new PushRecipientCandidate(userId, IsOwner: false, visible.Count > 0 ? visible : null));
            }

            var recipientIds = OrderPushAudience.Resolve(candidates, stationIds, hasUnroutedItems);
            if (recipientIds.Count == 0)
            {
                return [];
            }

            var requested = recipientIds.ToArray();
            var subscriptions = await context.PushSubscriptions
                .AsNoTracking()
                .Where(subscription => requested.Contains(subscription.UserId)
                    && (subscription.ExpiresAt == null || subscription.ExpiresAt > now))
                .Select(subscription => new PushDeliverySubscription(
                    subscription.Id,
                    subscription.Endpoint,
                    subscription.P256dh,
                    subscription.Auth))
                .ToListAsync(cancellationToken);

            return [.. subscriptions.Where(subscription => PushEndpointValidator.IsAllowed(subscription.Endpoint))];
        }

        private async Task<List<Guid>> ListOrdersViewStaffIdsAsync(Guid branchId, CancellationToken cancellationToken)
        {
            var staff = context.TenantUsers
                .Where(user => user.DeletedAt == null
                    && user.UserKind == TenantUserKind.Staff
                    && user.BranchId == branchId
                    && context.Branches.Any(branch =>
                        branch.Id == user.BranchId && branch.LifecycleStatus == BranchLifecycleStatus.Active));

            var roleView =
                from user in staff
                join membership in context.TenantUserRoles on user.Id equals membership.TenantUserId
                join role in context.TenantRoles on membership.RoleId equals role.Id
                where role.DeletedAt == null && role.NormalizedName != TenantRole.NormalizedOwnerName
                join claim in context.TenantRoleClaims on role.Id equals claim.RoleId
                where claim.ClaimType == TenantPermissions.ClaimType
                    && claim.ClaimValue == TenantPermissions.OrdersView
                select user.Id;

            var personalView =
                from user in staff
                join claim in context.TenantUserClaims on user.Id equals claim.TenantUserId
                where claim.ClaimType == TenantPermissions.ClaimType
                    && claim.ClaimValue == TenantPermissions.OrdersView
                select user.Id;

            return await roleView.Union(personalView).ToListAsync(cancellationToken);
        }
    }
}
