using CafeHub.Domain.Tenants;
using FluentValidation;

namespace CafeHub.Application.Ai.Commands
{
    public sealed class CreateAiServiceKeyCommandValidator : AbstractValidator<CreateAiServiceKeyCommand>
    {
        public CreateAiServiceKeyCommandValidator()
        {
            RuleFor(command => command.TenantKey).NotEmpty()
                .WithMessage("The tenant id is required.");
            RuleFor(command => command.Name).Must(AiServiceKey.IsValidName)
                .WithMessage(
                    $"The AI service key name must be 1 to {AiServiceKey.MaximumNameLength} characters without control characters.");
        }
    }

    public sealed class RotateAiServiceKeyCommandValidator : AbstractValidator<RotateAiServiceKeyCommand>
    {
        public RotateAiServiceKeyCommandValidator()
        {
            RuleFor(command => command.TenantKey).NotEmpty()
                .WithMessage("The tenant id is required.");
            RuleFor(command => command.KeyId).NotEmpty()
                .WithMessage("The key id is required.");
        }
    }

    public sealed class RevokeAiServiceKeyCommandValidator : AbstractValidator<RevokeAiServiceKeyCommand>
    {
        public RevokeAiServiceKeyCommandValidator()
        {
            RuleFor(command => command.TenantKey).NotEmpty()
                .WithMessage("The tenant id is required.");
            RuleFor(command => command.KeyId).NotEmpty()
                .WithMessage("The key id is required.");
        }
    }
}
