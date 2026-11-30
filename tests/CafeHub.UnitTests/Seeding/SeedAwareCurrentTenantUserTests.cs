using System.Security.Claims;
using CafeHub.Application.Identity;
using CafeHub.Application.Seeding;
using CafeHub.WebApi.Authorization;
using Microsoft.AspNetCore.Http;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class SeedAwareCurrentTenantUserTests
    {
        [Fact]
        public void WithoutASeedIdentity_ItDelegatesToTheHttpUser()
        {
            var userId = Guid.NewGuid();
            var tenantId = Guid.NewGuid();
            var branchId = Guid.NewGuid();
            var context = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[]
                    {
                        new Claim("sub", userId.ToString()),
                        new Claim("tid", tenantId.ToString()),
                        new Claim(ClaimTypes.Role, "Manager"),
                    },
                    "test")),
            };
            context.Items[typeof(TenantAccountAccess)] =
                new TenantAccountAccess(IsStaff: true, SessionVersion: "v1", HasActiveBranch: true)
                {
                    BranchId = branchId,
                };
            var httpUser = new HttpContextCurrentTenantUser(new HttpContextAccessor { HttpContext = context });
            var user = new SeedAwareCurrentTenantUser(httpUser, new SeedTenantSession());

            Assert.True(user.IsAuthenticated);
            Assert.Equal(userId, user.UserId);
            Assert.Equal(tenantId, user.TenantId);
            Assert.Equal(new[] { "Manager" }, user.Roles);
            Assert.Equal(branchId, user.BranchId);
            Assert.True(user.AccountAccess!.IsStaff);
        }

        [Fact]
        public void WithASeedStaffIdentity_ItReportsTheStaffBranch()
        {
            var context = new DefaultHttpContext();
            var httpUser = new HttpContextCurrentTenantUser(new HttpContextAccessor { HttpContext = context });
            var session = new SeedTenantSession();
            var user = new SeedAwareCurrentTenantUser(httpUser, session);
            var branchId = Guid.NewGuid();

            using (session.Begin(new SeedTenantIdentity(
                Guid.NewGuid(),
                Guid.NewGuid(),
                new[] { "Barista" },
                branchId,
                IsStaff: true)))
            {
                Assert.True(user.IsAuthenticated);
                Assert.Equal(branchId, user.BranchId);
                Assert.True(user.AccountAccess!.IsStaff);
                Assert.True(user.AccountAccess.HasActiveBranch);
            }
        }

        [Fact]
        public void WithASeedIdentity_ItReportsTheSeededOwnerAndRestoresTheHttpUser()
        {
            var context = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim("sub", Guid.NewGuid().ToString()) },
                    "test")),
            };
            var httpUser = new HttpContextCurrentTenantUser(new HttpContextAccessor { HttpContext = context });
            var session = new SeedTenantSession();
            var user = new SeedAwareCurrentTenantUser(httpUser, session);
            var seedTenantId = Guid.NewGuid();
            var seedUserId = Guid.NewGuid();

            using (session.Begin(new SeedTenantIdentity(
                seedTenantId,
                seedUserId,
                new[] { "Owner" },
                BranchId: null)))
            {
                Assert.True(user.IsAuthenticated);
                Assert.Equal(seedUserId, user.UserId);
                Assert.Equal(seedTenantId, user.TenantId);
                Assert.Equal(new[] { "Owner" }, user.Roles);
                Assert.Null(user.BranchId);
                Assert.False(user.AccountAccess!.IsStaff);
                Assert.False(user.AccountAccess.HasActiveBranch);
            }

            Assert.NotEqual(seedUserId, user.UserId);
        }
    }
}
