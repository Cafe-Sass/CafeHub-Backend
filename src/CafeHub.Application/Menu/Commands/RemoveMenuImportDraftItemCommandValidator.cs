using FluentValidation;

namespace CafeHub.Application.Menu.Commands
{
    public sealed class RemoveMenuImportDraftItemCommandValidator
        : AbstractValidator<RemoveMenuImportDraftItemCommand>
    {
        public RemoveMenuImportDraftItemCommandValidator()
        {
            RuleFor(command => command.SessionId).NotEmpty();
            RuleFor(command => command.ItemId).NotEmpty();
        }
    }
}
