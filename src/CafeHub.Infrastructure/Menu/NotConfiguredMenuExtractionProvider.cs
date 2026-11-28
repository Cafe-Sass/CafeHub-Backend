using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu;
using CafeHub.Application.Menu.Extraction;

namespace CafeHub.Infrastructure.Menu
{
    public sealed class NotConfiguredMenuExtractionProvider : IMenuExtractionProvider
    {
        public Task<Result<MenuExtractionResult>> ExtractAsync(
            string mediaKey, CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(mediaKey);

            return Task.FromResult(Result.Failure<MenuExtractionResult>(MenuImportErrors.ProviderNotConfigured()));
        }
    }
}
