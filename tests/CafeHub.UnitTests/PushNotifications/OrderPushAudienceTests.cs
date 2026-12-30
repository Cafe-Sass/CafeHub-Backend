using CafeHub.Application.PushNotifications;

namespace CafeHub.UnitTests.PushNotifications
{
    public sealed class OrderPushAudienceTests
    {
        private static readonly Guid Owner = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid AllBranchStaff = Guid.Parse("22222222-2222-2222-2222-222222222222");
        private static readonly Guid StationStaff = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly Guid StationOne = Guid.Parse("44444444-4444-4444-4444-444444444444");
        private static readonly Guid StationTwo = Guid.Parse("55555555-5555-5555-5555-555555555555");

        [Fact]
        public void OwnerAndStaffWithoutStationAssignmentsReceiveRoutedOrders()
        {
            var recipients = OrderPushAudience.Resolve(
                [
                    new PushRecipientCandidate(Owner, IsOwner: true, null),
                    new PushRecipientCandidate(AllBranchStaff, IsOwner: false, null),
                ],
                [StationOne],
                hasUnroutedItems: false);

            Assert.Equal([Owner, AllBranchStaff], recipients);
        }

        [Fact]
        public void StationScopedStaffReceiveOnlyMatchingOrUnroutedOrders()
        {
            var candidates = new[]
            {
                new PushRecipientCandidate(StationStaff, IsOwner: false, [StationOne]),
            };

            Assert.Equal([StationStaff], OrderPushAudience.Resolve(candidates, [StationOne], false));
            Assert.Empty(OrderPushAudience.Resolve(candidates, [StationTwo], false));
            Assert.Equal([StationStaff], OrderPushAudience.Resolve(candidates, [StationTwo], true));
        }

        [Fact]
        public void OwnerAlwaysReceivesEvenWhenNoStationMatches()
        {
            var recipients = OrderPushAudience.Resolve(
                [new PushRecipientCandidate(Owner, IsOwner: true, null)],
                [StationTwo],
                hasUnroutedItems: false);

            Assert.Equal([Owner], recipients);
        }

        [Fact]
        public void DuplicateCandidatesCollapseToDistinctUserIds()
        {
            var recipients = OrderPushAudience.Resolve(
                [
                    new PushRecipientCandidate(StationStaff, IsOwner: false, [StationOne]),
                    new PushRecipientCandidate(StationStaff, IsOwner: false, [StationTwo]),
                ],
                [StationOne],
                hasUnroutedItems: false);

            Assert.Equal([StationStaff], recipients);
        }
    }
}
