using FluentValidation;

namespace CafeHub.Application.Menu.Commands
{
    public sealed class CreateMenuImportSessionCommandValidator : AbstractValidator<CreateMenuImportSessionCommand>
    {
        public CreateMenuImportSessionCommandValidator()
        {
            RuleFor(command => command.Content).NotNull()
                .WithMessage("A menu image or PDF is required.");
        }
    }
}
