using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Media.DTOs;

namespace CafeHub.Application.Media.Commands
{
    public sealed record InitiateMediaUploadCommand(MediaPurpose Purpose, string? ContentType)
        : ICommand<MediaUploadInitiationResponse>, ITenantTransactionalCommand;
}
