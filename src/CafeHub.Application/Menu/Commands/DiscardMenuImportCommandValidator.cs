using FluentValidation;

namespace CafeHub.Application.Menu.Commands
{
    public sealed class DiscardMenuImportCommandValidator : AbstractValidator<DiscardMenuImportCommand>
    {
        public DiscardMenuImportCommandValidator()
        {
            RuleFor(command => command.SessionId).NotEmpty();
        }
    }
}
