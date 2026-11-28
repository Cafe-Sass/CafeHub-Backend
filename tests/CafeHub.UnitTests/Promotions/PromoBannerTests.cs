using CafeHub.Domain.Tenants;

namespace CafeHub.UnitTests.Promotions
{
    public sealed class PromoBannerTests
    {
        private static readonly Guid ActorId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
        private static readonly DateTimeOffset Start = Now.AddDays(1);
        private static readonly DateTimeOffset End = Now.AddDays(2);

        [Fact]
        public void Create_TrimsFieldsAndStartsActive()
        {
            var banner = PromoBanner.Create(
                Guid.NewGuid(), "  Offer  ", "  Half price  ", "tenants/a/image", Start, End, 3, Now, ActorId);

            Assert.Equal("Offer", banner.Title);
            Assert.Equal("Half price", banner.Text);
            Assert.Equal(Start, banner.StartsAt);
            Assert.Equal(End, banner.EndsAt);
            Assert.Equal(3, banner.SortOrder);
            Assert.Equal(PromoBannerStatus.Active, banner.Status);
            Assert.Equal(ActorId, banner.CreatedBy);
            Assert.Equal(10, PromoBanner.MaximumActiveBanners);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("a title with a \u0000 nul")]
        public void Create_RejectsAnInvalidTitle(string? title)
        {
            Assert.Throws<ArgumentException>(() => PromoBanner.Create(
                Guid.NewGuid(), title!, "Half price", "key", null, null, 0, Now, ActorId));
        }

        [Fact]
        public void Create_RejectsOversizedTitleAndText()
        {
            Assert.Throws<ArgumentException>(() => PromoBanner.Create(
                Guid.NewGuid(), new string('a', 65), "Half price", "key", null, null, 0, Now, ActorId));
            Assert.Throws<ArgumentException>(() => PromoBanner.Create(
                Guid.NewGuid(), "Offer", new string('a', 141), "key", null, null, 0, Now, ActorId));
        }

        [Fact]
        public void Create_RequiresAProperWindow()
        {
            Assert.Throws<ArgumentException>(() => PromoBanner.Create(
                Guid.NewGuid(), "Offer", "Half price", "key", End, Start, 0, Now, ActorId));
            Assert.Throws<ArgumentException>(() => PromoBanner.Create(
                Guid.NewGuid(), "Offer", "Half price", "key", Start, Start, 0, Now, ActorId));

            var unbounded = PromoBanner.Create(
                Guid.NewGuid(), "Offer", "Half price", "key", null, null, 0, Now, ActorId);
            Assert.Null(unbounded.StartsAt);
            Assert.Null(unbounded.EndsAt);
        }

        [Fact]
        public void Update_ChangesOnlyEditableFieldsAndReportsNoOp()
        {
            var banner = PromoBanner.Create(
                Guid.NewGuid(), "Offer", "Half price", "key", null, null, 2, Now, ActorId);

            Assert.True(banner.Update("New offer", "New text", Start, End, Now.AddMinutes(1), ActorId));
            Assert.Equal("New offer", banner.Title);
            Assert.Equal(Start, banner.StartsAt);
            Assert.Equal(2, banner.SortOrder);
            Assert.False(banner.Update("New offer", "New text", Start, End, Now.AddMinutes(2), ActorId));
        }

        [Fact]
        public void LifecycleAndReorderValidateTheirTransitions()
        {
            var banner = PromoBanner.Create(
                Guid.NewGuid(), "Offer", "Half price", "key", null, null, 0, Now, ActorId);

            Assert.False(banner.ChangeStatus(PromoBannerStatus.Active, Now, ActorId));
            Assert.True(banner.ChangeStatus(PromoBannerStatus.Inactive, Now, ActorId));
            Assert.Equal(PromoBannerStatus.Inactive, banner.Status);
            Assert.True(banner.SetSortOrder(4, Now, ActorId));
            Assert.False(banner.SetSortOrder(4, Now, ActorId));
            Assert.Throws<ArgumentOutOfRangeException>(() => banner.SetSortOrder(-1, Now, ActorId));
        }
    }
}
