using FluentValidation;

namespace CafeHub.Application.Promotions.Commands
{
    public sealed class DeactivatePromoBannerCommandValidator : AbstractValidator<DeactivatePromoBannerCommand>
    {
        public DeactivatePromoBannerCommandValidator()
        {
            RuleFor(command => command.Id).NotEmpty();
            RuleFor(command => command.ConcurrencyToken)
                .Must(value => uint.TryParse(value, out _))
                .WithMessage("The concurrency token is not a valid unsigned integer.");
        }
    }
}
