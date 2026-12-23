using CafeHub.Application.Onboarding;
using Microsoft.AspNetCore.Identity;

namespace CafeHub.Infrastructure.Onboarding
{
    internal sealed class OwnerPasswordHasher : IOwnerPasswordHasher
    {
        private const string DummyPassword = "dummy-password-for-timing-parity";

        private static readonly object UnprovisionedOwner = new();
        private readonly PasswordHasher<object> hasher = new();
        private readonly string dummyHash;

        public OwnerPasswordHasher()
        {
            dummyHash = hasher.HashPassword(UnprovisionedOwner, DummyPassword);
        }

        public string Hash(string password)
        {
            return hasher.HashPassword(UnprovisionedOwner, password);
        }

        public bool Verify(string? password, string? storedHash)
        {
            var hash = string.IsNullOrEmpty(storedHash) ? dummyHash : storedHash;
            var verification = hasher.VerifyHashedPassword(UnprovisionedOwner, hash, password ?? string.Empty);
            return !string.IsNullOrEmpty(storedHash)
                && verification is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
        }
    }
}
