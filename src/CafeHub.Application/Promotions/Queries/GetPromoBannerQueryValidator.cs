using FluentValidation;

namespace CafeHub.Application.Promotions.Queries
{
    public sealed class GetPromoBannerQueryValidator : AbstractValidator<GetPromoBannerQuery>
    {
        public GetPromoBannerQueryValidator()
        {
            RuleFor(query => query.Id).NotEmpty();
        }
    }
}
