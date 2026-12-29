using System.Security.Claims;
using CafeHub.Application.Identity;
using CafeHub.Application.Stations.Contracts;
using CafeHub.Application.Tenancy;
using CafeHub.WebApi.Authentication;
using CafeHub.WebApi.Hubs;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests.Orders
{
    public sealed class OrderHubMembershipTests
    {
        private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly Guid BranchA = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid StationA = Guid.Parse("44444444-4444-4444-4444-444444444444");
        private static readonly Guid StationB = Guid.Parse("55555555-5555-5555-5555-555555555555");

        [Fact]
        public async Task AnOwnerJoinsOnlyTheirOwnTenantsGroup()
        {
            var groups = await ResolveAsync(
                new TenantAccountAccess(false, null, false),
                ["orders.view"],
                null);

            Assert.Equal([OrderHubGroups.Owner(TenantA)], groups);
            Assert.DoesNotContain(groups!, group => group.Contains(TenantB.ToString("D"), StringComparison.Ordinal));
        }

        [Fact]
        public async Task AStationScopedStaffMemberJoinsOnlyTheirBranchUnroutedAndAssignedStationGroups()
        {
            var groups = await ResolveAsync(
                new TenantAccountAccess(true, "current", true) { BranchId = BranchA },
                ["orders.view"],
                [StationA]);

            Assert.Equal(
                [OrderHubGroups.BranchUnrouted(TenantA, BranchA), OrderHubGroups.Station(TenantA, BranchA, StationA)],
                groups);
            Assert.DoesNotContain(OrderHubGroups.BranchAll(TenantA, BranchA), groups!);
            Assert.DoesNotContain(OrderHubGroups.Station(TenantA, BranchA, StationB), groups!);
        }

        [Fact]
        public async Task AStaffMemberWithoutTheOrdersViewPermissionIsRejected()
        {
            var groups = await ResolveAsync(
                new TenantAccountAccess(true, "current", true) { BranchId = BranchA },
                [],
                null);

            Assert.Null(groups);
        }

        private static async Task<IReadOnlyList<string>?> ResolveAsync(
            TenantAccountAccess account,
            IReadOnlyList<string> permissions,
            IReadOnlyList<Guid>? stationIds)
        {
            var services = new ServiceCollection()
                .AddSingleton<ITenantContextAccessor>(
                    new StubTenantContextAccessor(TenantContext.Create(TenantA, "ref-a", true)))
                .AddSingleton<ITenantPermissionReader>(new FakeTenantPermissionReader(permissions))
                .AddSingleton<IStationScope>(new FakeStationScope(stationIds))
                .BuildServiceProvider();
            var httpContext = new DefaultHttpContext
            {
                RequestServices = services,
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim("sub", Guid.Parse("33333333-3333-3333-3333-333333333333").ToString())],
                    TenantAuthenticationSchemes.Bearer)),
            };
            httpContext.Items[typeof(TenantAccountAccess)] = account;

            return await OrderHubMembership.ResolveAsync(httpContext, default);
        }

        private sealed class StubTenantContextAccessor(TenantContext context) : ITenantContextAccessor
        {
            public TenantContext GetRequired() => context;
        }

        private sealed class FakeTenantPermissionReader(IReadOnlyList<string> codes) : ITenantPermissionReader
        {
            public Task<IReadOnlyList<string>> ReadAsync(
                Guid userId,
                CancellationToken cancellationToken,
                Guid? expectedBranchId = null) =>
                Task.FromResult(codes);
        }

        private sealed class FakeStationScope(IReadOnlyList<Guid>? stationIds) : IStationScope
        {
            public Task<IReadOnlyList<Guid>?> GetVisibleStationIdsAsync(
                Guid userId,
                CancellationToken cancellationToken) =>
                Task.FromResult(stationIds);
        }
    }
}
