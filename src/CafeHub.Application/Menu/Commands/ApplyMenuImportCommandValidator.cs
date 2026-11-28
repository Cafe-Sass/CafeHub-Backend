using CafeHub.Application.Idempotency;
using FluentValidation;

namespace CafeHub.Application.Menu.Commands
{
    public sealed class ApplyMenuImportCommandValidator : AbstractValidator<ApplyMenuImportCommand>
    {
        public ApplyMenuImportCommandValidator()
        {
            RuleFor(command => command.SessionId).NotEmpty();
            RuleFor(command => command.IdempotencyKey).MustHaveValidIdempotencyKey();
        }
    }
}
