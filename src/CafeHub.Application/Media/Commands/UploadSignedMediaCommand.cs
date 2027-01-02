using CafeHub.Application.Abstractions.Messaging;

namespace CafeHub.Application.Media.Commands
{
    public sealed record UploadSignedMediaCommand(
        Guid UploadId,
        long? ExpiresUnixSeconds,
        string? Signature,
        string? ContentType,
        Stream? Content)
        : ICommand;
}
