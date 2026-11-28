using CafeHub.Application.Abstractions.Results;

namespace CafeHub.Application.Menu.Extraction
{
    public interface IMenuExtractionProvider
    {
        Task<Result<MenuExtractionResult>> ExtractAsync(string mediaKey, CancellationToken cancellationToken);
    }
}
