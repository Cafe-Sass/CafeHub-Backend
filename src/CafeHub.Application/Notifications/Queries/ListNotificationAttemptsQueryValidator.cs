using CafeHub.Application.Pagination;
using FluentValidation;
using FluentValidation.Results;

namespace CafeHub.Application.Notifications.Queries
{
    public sealed class ListNotificationAttemptsQueryValidator : AbstractValidator<ListNotificationAttemptsQuery>
    {
        public ListNotificationAttemptsQueryValidator(PaginationOptions paginationOptions)
        {
            ArgumentNullException.ThrowIfNull(paginationOptions);

            var pageValidator = new OffsetPageRequestValidator(paginationOptions);

            RuleFor(query => query)
                .Custom((query, context) =>
                {
                    foreach (var failure in pageValidator.Validate(new OffsetPageRequest
                    {
                        Page = query.Page,
                        PageSize = query.PageSize,
                        IncludeTotalCount = query.IncludeTotalCount,
                    }).Errors)
                    {
                        context.AddFailure(failure);
                    }

                    if (query.State is { } state && !Enum.IsDefined(state))
                    {
                        context.AddFailure(new ValidationFailure(
                            "state",
                            NotificationErrors.InvalidStateFilter().Message)
                        {
                            ErrorCode = NotificationErrors.InvalidStateFilterCode,
                        });
                    }
                });
        }
    }
}
