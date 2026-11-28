using CafeHub.Domain.Tenants;
using FluentValidation;

namespace CafeHub.Application.Promotions.Commands
{
    public sealed class UpdatePromoBannerCommandValidator : AbstractValidator<UpdatePromoBannerCommand>
    {
        public UpdatePromoBannerCommandValidator()
        {
            RuleFor(command => command.Id).NotEmpty();
            RuleFor(command => command.Title).Must(PromoBanner.IsValidTitle)
                .WithMessage("The title must contain 1 to 64 characters after trimming, with no control characters.");
            RuleFor(command => command.Text).Must(PromoBanner.IsValidText)
                .WithMessage("The text must contain 1 to 140 characters after trimming, with no control characters.");
            RuleFor(command => command.EndsAt)
                .Must((command, endsAt) => PromoBanner.IsValidWindow(command.StartsAt, endsAt))
                .WithMessage("The banner end must be after its start.");
            RuleFor(command => command.ConcurrencyToken)
                .Must(value => uint.TryParse(value, out _))
                .WithMessage("The concurrency token is not a valid unsigned integer.");
        }
    }
}
