using FluentValidation;

namespace CafeHub.Application.Menu.Queries
{
    public sealed class GetMenuImportDraftItemsQueryValidator : AbstractValidator<GetMenuImportDraftItemsQuery>
    {
        public GetMenuImportDraftItemsQueryValidator()
        {
            RuleFor(query => query.SessionId).NotEmpty();
        }
    }
}
