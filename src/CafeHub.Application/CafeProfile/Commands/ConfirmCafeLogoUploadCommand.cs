using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.CafeProfile.DTOs;

namespace CafeHub.Application.CafeProfile.Commands
{
    public sealed record ConfirmCafeLogoUploadCommand(Guid UploadId)
        : ICommand<CafeProfileResponse>, ITenantTransactionalCommand;
}
