using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu.Extraction;

namespace CafeHub.Infrastructure.Menu
{
    public sealed class FakeMenuExtractionProvider : IMenuExtractionProvider
    {
        public Task<Result<MenuExtractionResult>> ExtractAsync(
            string mediaKey, CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(mediaKey);

            return Task.FromResult(Result.Success(new MenuExtractionResult(
            [
                new MenuExtractionItem("Imported menu", null, "Imported item", "Regular", 1.00m),
            ])));
        }
    }
}
