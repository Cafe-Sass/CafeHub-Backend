using CafeHub.Application.Identity;
using CafeHub.Application.Roles;
using CafeHub.WebApi.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace CafeHub.UnitTests.Roles
{
    public sealed class TenantRolePresetsTests
    {
        private static readonly string[] Forbidden =
        [
            TenantPermissions.StaffManage,
            TenantPermissions.StaffRead,
            TenantPermissions.SubscriptionManage,
            TenantPermissions.RolesManage,
            TenantPermissions.BranchesManage,
            TenantPermissions.CafeProfileManage,
            TenantPermissions.PaymentsSettingsManage,
        ];

        [Fact]
        public void PresetsReturnManagerCaptainCashierAndBarista()
        {
            var presets = ReadPresets();

            Assert.Equal(["Manager", "Captain", "Cashier", "Barista"], presets.Select(preset => preset.Name));
        }

        [Fact]
        public void ManagerPresetIsUnchanged()
        {
            var manager = ReadPresets().Single(preset => preset.Name == "Manager");

            Assert.Equal([TenantPermissions.StaffRead, TenantPermissions.StaffManage], manager.PermissionCodes);
        }

        [Fact]
        public void CaptainPresetContainsTheIntendedFloorPermissions()
        {
            var captain = ReadPresets().Single(preset => preset.Name == "Captain");

            Assert.Equal(
                [
                    TenantPermissions.OrdersView,
                    TenantPermissions.OrdersDecide,
                    TenantPermissions.OrdersCaptain,
                    TenantPermissions.MissesView,
                    TenantPermissions.TablesManage,
                ],
                captain.PermissionCodes);
        }

        [Fact]
        public void CashierPresetContainsTheIntendedBillingAndPaymentPermissions()
        {
            var cashier = ReadPresets().Single(preset => preset.Name == "Cashier");

            Assert.Equal(
                [
                    TenantPermissions.OrdersView,
                    TenantPermissions.BillsView,
                    TenantPermissions.BillsClose,
                    TenantPermissions.PaymentsCashConfirm,
                    TenantPermissions.PaymentsOnlineReview,
                    TenantPermissions.RefundsView,
                    TenantPermissions.RefundsManage,
                ],
                cashier.PermissionCodes);
        }

        [Fact]
        public void BaristaPresetContainsTheIntendedPreparationAndAvailabilityPermissions()
        {
            var barista = ReadPresets().Single(preset => preset.Name == "Barista");

            Assert.Equal(
                [
                    TenantPermissions.OrdersView,
                    TenantPermissions.OrdersDecide,
                    TenantPermissions.MissesView,
                    TenantPermissions.MenuAvailability,
                ],
                barista.PermissionCodes);
        }

        [Fact]
        public void StaffPresetsCarryNoForbiddenPermissions()
        {
            var staffPresets = ReadPresets().Where(preset => preset.Name != "Manager");

            Assert.All(staffPresets, preset =>
            {
                Assert.NotEmpty(preset.PermissionCodes);
                Assert.All(Forbidden, forbidden =>
                    Assert.DoesNotContain(forbidden, preset.PermissionCodes, StringComparer.Ordinal));
                Assert.All(preset.PermissionCodes, code => Assert.False(TenantPermissions.IsOwnerOnly(code)));
            });
        }

        [Fact]
        public void EveryPresetPermissionExistsInTheCatalog()
        {
            var presets = ReadPresets();

            Assert.All(presets, preset =>
                Assert.All(preset.PermissionCodes, code =>
                    Assert.True(
                        TenantPermissions.All.Contains(code, StringComparer.Ordinal),
                        $"{preset.Name} uses unknown permission {code}.")));
        }

        [Fact]
        public void NoPresetContainsDuplicatePermissions()
        {
            var presets = ReadPresets();

            Assert.All(presets, preset =>
                Assert.Equal(preset.PermissionCodes.Count, preset.PermissionCodes.Distinct(StringComparer.Ordinal).Count()));
        }

        private static IReadOnlyList<TenantRolePreset> ReadPresets()
        {
            var controller = new TenantPermissionsController();
            var result = Assert.IsType<OkObjectResult>(controller.Presets().Result);
            return Assert.IsAssignableFrom<IReadOnlyList<TenantRolePreset>>(result.Value);
        }
    }
}
