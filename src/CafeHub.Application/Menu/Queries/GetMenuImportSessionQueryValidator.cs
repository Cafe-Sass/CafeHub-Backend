using FluentValidation;

namespace CafeHub.Application.Menu.Queries
{
    public sealed class GetMenuImportSessionQueryValidator : AbstractValidator<GetMenuImportSessionQuery>
    {
        public GetMenuImportSessionQueryValidator()
        {
            RuleFor(query => query.Id).NotEmpty();
        }
    }
}
