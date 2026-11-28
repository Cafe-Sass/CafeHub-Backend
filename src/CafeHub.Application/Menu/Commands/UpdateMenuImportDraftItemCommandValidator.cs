using FluentValidation;

namespace CafeHub.Application.Menu.Commands
{
    public sealed class UpdateMenuImportDraftItemCommandValidator
        : AbstractValidator<UpdateMenuImportDraftItemCommand>
    {
        public UpdateMenuImportDraftItemCommandValidator()
        {
            RuleFor(command => command.SessionId).NotEmpty();
            RuleFor(command => command.ItemId).NotEmpty();
        }
    }
}
