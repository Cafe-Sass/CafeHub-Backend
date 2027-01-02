using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Media;
using CafeHub.Application.Media.Contracts;

namespace CafeHub.UnitTests.Menu.Infrastructure
{
    internal sealed class StubMediaStorage : IMediaStorage
    {
        public byte[]? Content { get; set; }

        public List<MediaKey> Opened { get; } = new();

        public Task<Result<MediaStorageResult>> SaveAsync(
            MediaKey key, Stream content, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Stream?> OpenAsync(MediaKey key, CancellationToken cancellationToken)
        {
            Opened.Add(key);
            Stream? stream = Content is null ? null : new MemoryStream(Content);
            return Task.FromResult(stream);
        }

        public Task<bool> ExistsAsync(MediaKey key, CancellationToken cancellationToken) =>
            Task.FromResult(Content is not null);

        public Task<bool> DeleteAsync(MediaKey key, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<MediaUploadUrl>> CreateUploadUrlAsync(
            MediaUploadUrlRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> CopyAsync(
            MediaKey sourceKey, MediaKey destinationKey, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
