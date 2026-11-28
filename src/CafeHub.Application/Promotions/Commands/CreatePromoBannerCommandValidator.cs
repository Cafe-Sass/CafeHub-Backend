using CafeHub.Domain.Tenants;
using FluentValidation;

namespace CafeHub.Application.Promotions.Commands
{
    public sealed class CreatePromoBannerCommandValidator : AbstractValidator<CreatePromoBannerCommand>
    {
        public CreatePromoBannerCommandValidator()
        {
            RuleFor(command => command.Title).Must(PromoBanner.IsValidTitle)
                .WithMessage("The title must contain 1 to 64 characters after trimming, with no control characters.");
            RuleFor(command => command.Text).Must(PromoBanner.IsValidText)
                .WithMessage("The text must contain 1 to 140 characters after trimming, with no control characters.");
            RuleFor(command => command.EndsAt)
                .Must((command, endsAt) => PromoBanner.IsValidWindow(command.StartsAt, endsAt))
                .WithMessage("The banner end must be after its start.");
            RuleFor(command => command.SortOrder).GreaterThanOrEqualTo(0);
            RuleFor(command => command.Image).NotNull().WithMessage("A banner image is required.");
        }
    }
}
