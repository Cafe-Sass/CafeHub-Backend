using CafeHub.Infrastructure.Onboarding;

namespace CafeHub.UnitTests.Onboarding.Infrastructure
{
    public sealed class OwnerPasswordHasherTests
    {
        private const string Password = "Str0ngP@ssw0rd!";

        [Fact]
        public void Verify_WithCorrectPassword_ReturnsTrue()
        {
            var hasher = new OwnerPasswordHasher();
            var hash = hasher.Hash(Password);

            Assert.True(hasher.Verify(Password, hash));
        }

        [Fact]
        public void Verify_WithWrongPassword_ReturnsFalse()
        {
            var hasher = new OwnerPasswordHasher();
            var hash = hasher.Hash(Password);

            Assert.False(hasher.Verify("Wr0ngP@ssw0rd!", hash));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void Verify_WithMissingStoredHash_ReturnsFalse(string? storedHash)
        {
            var hasher = new OwnerPasswordHasher();

            Assert.False(hasher.Verify(Password, storedHash));
        }

        [Fact]
        public void Verify_WithMissingPassword_ReturnsFalse()
        {
            var hasher = new OwnerPasswordHasher();
            var hash = hasher.Hash(Password);

            Assert.False(hasher.Verify(null, hash));
            Assert.False(hasher.Verify("", hash));
        }
    }
}
