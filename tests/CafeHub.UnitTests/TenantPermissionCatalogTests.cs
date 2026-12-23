using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Roles;

namespace CafeHub.UnitTests
{
    public sealed class TenantPermissionCatalogTests
    {
        [Fact]
        public void CatalogPartitionsPermissionsIntoDisjointBranchCafeAndOwnerOnlyScopes()
        {
            var branch = TenantPermissions.All.Where(code => TenantPermissions.ScopeOf(code) == TenantPermissionScope.Branch).ToArray();
            var cafe = TenantPermissions.All.Where(code => TenantPermissions.ScopeOf(code) == TenantPermissionScope.Cafe).ToArray();
            var ownerOnly = TenantPermissions.All.Where(code => TenantPermissions.ScopeOf(code) == TenantPermissionScope.OwnerOnly).ToArray();

            Assert.Equal(TenantPermissions.All.Count, TenantPermissions.All.Distinct(StringComparer.Ordinal).Count());
            Assert.Equal(TenantPermissions.All.Count, branch.Length + cafe.Length + ownerOnly.Length);
            Assert.Empty(branch.Intersect(cafe, StringComparer.Ordinal));
            Assert.Empty(branch.Intersect(ownerOnly, StringComparer.Ordinal));
            Assert.Empty(cafe.Intersect(ownerOnly, StringComparer.Ordinal));
            Assert.All(cafe, code => Assert.StartsWith("cafe.", code, StringComparison.Ordinal));
            Assert.DoesNotContain(branch, code => code.StartsWith("cafe.", StringComparison.Ordinal));
        }

        [Fact]
        public void ExistingPermissionCodesStayBranchScoped()
        {
            var existingBranchCodes = new[]
            {
                TenantPermissions.AttendanceManage,
                TenantPermissions.AttendanceQrManage,
                TenantPermissions.AttendanceView,
                TenantPermissions.MenuAvailability,
                TenantPermissions.MenuImport,
                TenantPermissions.MenuManage,
                TenantPermissions.PromotionsManage,
                TenantPermissions.InventoryManage,
                TenantPermissions.WifiManage,
            };

            Assert.All(existingBranchCodes, code =>
            {
                Assert.Equal(TenantPermissionScope.Branch, TenantPermissions.ScopeOf(code));
                Assert.True(TenantPermissions.IsStaffGrant(code));
            });
        }

        [Fact]
        public void CafeWideAreasHaveDelegableCafeScopedCodes()
        {
            var expected = new Dictionary<string, string>
            {
                ["menu catalogue"] = TenantPermissions.CafeMenuManage,
                ["menu imports"] = TenantPermissions.CafeMenuImport,
                ["promotions"] = TenantPermissions.CafePromotionsManage,
                ["inventory catalogue"] = TenantPermissions.CafeInventoryManage,
                ["wifi"] = TenantPermissions.CafeWifiManage,
                ["attendance settings"] = TenantPermissions.CafeAttendanceManage,
            };

            Assert.Equal(expected.Values.Order(StringComparer.Ordinal), TenantPermissions.All
                .Where(code => TenantPermissions.ScopeOf(code) == TenantPermissionScope.Cafe)
                .Order(StringComparer.Ordinal));
            Assert.All(expected.Values, code =>
            {
                Assert.Equal(TenantPermissionScope.Cafe, TenantPermissions.ScopeOf(code));
                Assert.True(TenantPermissions.IsStaffGrant(code));
                Assert.False(TenantPermissions.IsOwnerOnly(code));
                Assert.Equal([code], TenantPermissions.StaffUnion([code]));
            });
        }

        [Fact]
        public void OwnerOnlyCodesIncludePaymentSettingsAndCannotBeGrantedToStaff()
        {
            var ownerOnly = new[]
            {
                TenantPermissions.RolesManage,
                TenantPermissions.BranchesManage,
                TenantPermissions.CafeProfileManage,
                TenantPermissions.SubscriptionManage,
                TenantPermissions.PaymentsSettingsManage,
            };

            Assert.All(ownerOnly, code =>
            {
                Assert.Equal(TenantPermissionScope.OwnerOnly, TenantPermissions.ScopeOf(code));
                Assert.True(TenantPermissions.IsOwnerOnly(code));
                Assert.False(TenantPermissions.IsStaffGrant(code));
                Assert.Empty(TenantPermissions.StaffUnion([code]));
            });
        }

        [Fact]
        public async Task RoleAndPersonalGrantValidationAcceptsCafeCodesAndRejectsOwnerOnlyCodes()
        {
            var roles = new RecordingRoleAdministration();
            var handler = new TenantRoleAdministrationHandler(roles, new FakeTenantPermissionReader(), new FakeTask42Access());
            var cafeCodes = new[]
            {
                TenantPermissions.CafeMenuManage,
                TenantPermissions.CafeWifiManage,
            };

            var created = await handler.Handle(new CreateTenantRole("Cafe Manager", cafeCodes), default);
            var updated = await handler.Handle(new UpdateTenantRole(Guid.NewGuid(), "Cafe Manager", cafeCodes, "1"), default);
            var personal = await handler.Handle(new ReplaceStaffPermissions(Guid.NewGuid(), cafeCodes), default);
            var ownerOnlyRole = await handler.Handle(new CreateTenantRole("Payments", [TenantPermissions.PaymentsSettingsManage]), default);
            var ownerOnlyPersonal = await handler.Handle(new ReplaceStaffPermissions(Guid.NewGuid(), [TenantPermissions.PaymentsSettingsManage]), default);

            Assert.True(created.IsSuccess);
            Assert.True(updated.IsSuccess);
            Assert.True(personal.IsSuccess);
            Assert.Equal(cafeCodes, roles.RolePermissions);
            Assert.Equal(cafeCodes, roles.PersonalPermissions);
            Assert.IsType<ValidationError>(ownerOnlyRole.Error);
            Assert.IsType<ValidationError>(ownerOnlyPersonal.Error);
        }

        private sealed class RecordingRoleAdministration : ITenantRoleAdministration
        {
            public IReadOnlyList<string>? RolePermissions { get; private set; }
            public IReadOnlyList<string>? PersonalPermissions { get; private set; }

            public Task<Result<TenantRoleResponse>> CreateRoleAsync(
                string name, IReadOnlyList<string> permissions, Guid actorId, CancellationToken cancellationToken)
            {
                RolePermissions = permissions;
                return Task.FromResult(Result.Success(new TenantRoleResponse(Guid.NewGuid(), name, permissions, "1")));
            }

            public Task<Result<TenantRoleResponse>> UpdateRoleAsync(
                Guid roleId, string name, IReadOnlyList<string> permissions, uint version, Guid actorId, CancellationToken cancellationToken)
            {
                RolePermissions = permissions;
                return Task.FromResult(Result.Success(new TenantRoleResponse(roleId, name, permissions, version.ToString())));
            }

            public Task<Result> ReplacePersonalPermissionsAsync(
                Guid staffId, IReadOnlyList<string> permissions, Guid actorId, CancellationToken cancellationToken)
            {
                PersonalPermissions = permissions;
                return Task.FromResult(Result.Success());
            }

            public Task<Result> RetireRoleAsync(Guid roleId, Guid actorId, CancellationToken cancellationToken) =>
                throw new NotSupportedException();

            public Task<IReadOnlyList<TenantRoleResponse>> ListRolesAsync(CancellationToken cancellationToken) =>
                throw new NotSupportedException();

            public Task<TenantRoleResponse?> GetRoleAsync(Guid roleId, CancellationToken cancellationToken) =>
                throw new NotSupportedException();

            public Task<Result> ReplaceMembershipsAsync(
                Guid staffId, IReadOnlyList<Guid> roleIds, Guid actorId, CancellationToken cancellationToken) =>
                throw new NotSupportedException();

            public Task<bool> StaffExistsAsync(Guid staffId, CancellationToken cancellationToken) =>
                throw new NotSupportedException();
        }
    }
}
