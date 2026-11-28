using FluentValidation;

namespace CafeHub.Application.CafeProfile.Commands
{
    public sealed class UpdateCafeLogoCommandValidator : AbstractValidator<UpdateCafeLogoCommand>
    {
        public UpdateCafeLogoCommandValidator()
        {
            RuleFor(command => command.Content).NotNull()
                .WithMessage("A logo image is required.");
        }
    }
}
