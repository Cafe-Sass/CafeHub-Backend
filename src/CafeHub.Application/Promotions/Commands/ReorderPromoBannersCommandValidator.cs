using FluentValidation;

namespace CafeHub.Application.Promotions.Commands
{
    public sealed class ReorderPromoBannersCommandValidator : AbstractValidator<ReorderPromoBannersCommand>
    {
        public ReorderPromoBannersCommandValidator()
        {
            RuleFor(command => command.OrderedIds).NotNull().NotEmpty()
                .WithMessage("The order must list at least one banner.");
            RuleFor(command => command.OrderedIds)
                .Must(ids => ids is not null && ids.All(id => id != Guid.Empty))
                .WithMessage("The order contains an empty banner id.")
                .When(command => command.OrderedIds is { Count: > 0 });
            RuleFor(command => command.OrderedIds)
                .Must(ids => ids is not null && ids.Distinct().Count() == ids.Count)
                .WithMessage("The order contains a duplicate banner id.")
                .When(command => command.OrderedIds is { Count: > 0 });
        }
    }
}
