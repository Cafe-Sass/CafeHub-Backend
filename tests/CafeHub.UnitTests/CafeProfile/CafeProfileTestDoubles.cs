using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.CafeProfile.Contracts;
using CafeHub.Application.CafeProfile.DTOs;

namespace CafeHub.UnitTests.CafeProfile
{
    internal sealed class FakeCafeSettingsReader : ICafeSettingsReader
    {
        public CafeProfileResponse? Profile { get; set; }

        public Task<CafeProfileResponse?> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Profile);
    }

    internal sealed class FakeCafeSettingsWriter : ICafeSettingsWriter
    {
        public List<LogoUpdateCall> LogoUpdates { get; } = new();

        public CafeProfileResponse? Response { get; set; }

        public Error? Failure { get; set; }

        public Task<Result<CafeProfileResponse>> UpdateAsync(
            string cafeName,
            string? logoMediaReference,
            string? primaryColor,
            string? secondaryColor,
            string? accentColor,
            string? contactPhone,
            string? contactEmail,
            string? contactAddress,
            string timezone,
            Guid actorUserId,
            string concurrencyToken,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException("The logo handler must use the logo update.");

        public Task<Result<CafeProfileResponse>> UpdateLogoAsync(
            string logoMediaReference, Guid actorUserId, CancellationToken cancellationToken)
        {
            LogoUpdates.Add(new LogoUpdateCall(logoMediaReference, actorUserId));
            return Task.FromResult(Failure is null
                ? Result.Success(Response!)
                : Result.Failure<CafeProfileResponse>(Failure));
        }
    }

    internal sealed record LogoUpdateCall(string Reference, Guid ActorId);
}
