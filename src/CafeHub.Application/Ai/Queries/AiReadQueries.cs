using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Ai.Contracts;
using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.CafeProfile.Contracts;
using CafeHub.Application.Dashboard;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Tenants;
using FluentValidation;

namespace CafeHub.Application.Ai.Queries
{
    public sealed record GetAiBranchesQuery : IQuery<IReadOnlyList<AiBranchItem>>;

    public sealed class GetAiBranchesQueryHandler(IAiReadStore store)
        : IQueryHandler<GetAiBranchesQuery, IReadOnlyList<AiBranchItem>>
    {
        public async Task<Result<IReadOnlyList<AiBranchItem>>> Handle(
            GetAiBranchesQuery query,
            CancellationToken cancellationToken)
        {
            var branches = await store.ListBranchesAsync(cancellationToken);
            return Result.Success(branches);
        }
    }

    public sealed record GetAiMenuItemsQuery : IQuery<IReadOnlyList<AiMenuItem>>;

    public sealed class GetAiMenuItemsQueryHandler(IAiReadStore store)
        : IQueryHandler<GetAiMenuItemsQuery, IReadOnlyList<AiMenuItem>>
    {
        public async Task<Result<IReadOnlyList<AiMenuItem>>> Handle(
            GetAiMenuItemsQuery query,
            CancellationToken cancellationToken)
        {
            var items = await store.ListMenuItemsAsync(cancellationToken);
            return Result.Success(items);
        }
    }

    public sealed record GetAiOrdersQuery : IQuery<OffsetPage<AiOrderItem>>
    {
        public string? Status { get; init; }

        public DateOnly? From { get; init; }

        public DateOnly? To { get; init; }

        public Guid? BranchId { get; init; }

        public int Page { get; init; } = 1;

        public int? PageSize { get; init; }
    }

    public sealed class GetAiOrdersQueryValidator : AbstractValidator<GetAiOrdersQuery>
    {
        public const int MaximumRangeDays = 366;

        public GetAiOrdersQueryValidator(PaginationOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            RuleFor(query => query.Status)
                .Must(value => value is null || AiOrderStatusFilter.TryParse(value, out _))
                .WithMessage("The status filter must be Pending, Accepted, Rejected, or Expired.");

            RuleFor(query => query.From)
                .Must((query, from) => query.To is null || from is not null)
                .WithMessage("The from filter requires the to filter.");

            RuleFor(query => query.To)
                .Must((query, to) => query.From is null
                    || (to is not null
                        && to.Value > query.From.Value
                        && to.Value.DayNumber - query.From.Value.DayNumber <= MaximumRangeDays))
                .WithMessage($"The to filter must be after from and at most {MaximumRangeDays} days later.");

            RuleFor(query => query.Page)
                .GreaterThanOrEqualTo(1)
                .WithMessage("The page must start at 1.");

            RuleFor(query => query.PageSize)
                .Must(pageSize => pageSize is null || (pageSize >= 1 && pageSize <= options.MaxPageSize))
                .WithMessage($"The page size must be between 1 and {options.MaxPageSize}.");
        }
    }

    public sealed class GetAiOrdersQueryHandler(
        IAiReadStore store,
        ICafeSettingsReader settingsReader,
        PaginationOptions options)
        : IQueryHandler<GetAiOrdersQuery, OffsetPage<AiOrderItem>>
    {
        public async Task<Result<OffsetPage<AiOrderItem>>> Handle(
            GetAiOrdersQuery query,
            CancellationToken cancellationToken)
        {
            OrderStatus? status = null;
            if (query.Status is not null)
            {
                if (!AiOrderStatusFilter.TryParse(query.Status, out var parsed))
                {
                    return Result.Failure<OffsetPage<AiOrderItem>>(AiErrors.StatusInvalid());
                }

                status = parsed;
            }

            DateTimeOffset? from = null;
            DateTimeOffset? to = null;
            if (query.From is { } fromDate && query.To is { } toDate)
            {
                var settings = await settingsReader.GetAsync(cancellationToken);
                if (settings is null || string.IsNullOrWhiteSpace(settings.Timezone))
                {
                    return Result.Failure<OffsetPage<AiOrderItem>>(DashboardErrors.TimeZoneUnavailable());
                }

                TimeZoneInfo timeZone;
                try
                {
                    timeZone = TimeZoneInfo.FindSystemTimeZoneById(settings.Timezone);
                }
                catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
                {
                    return Result.Failure<OffsetPage<AiOrderItem>>(DashboardErrors.TimeZoneUnavailable());
                }

                var range = DashboardDateRange.Resolve(fromDate, toDate, timeZone);
                if (range.IsFailure)
                {
                    return Result.Failure<OffsetPage<AiOrderItem>>(range.Error!);
                }

                from = range.Value.From.ToUniversalTime();
                to = range.Value.To.ToUniversalTime();
            }

            var pageSize = options.ResolvePageSize(query.PageSize);
            var page = await store.ListOrdersAsync(
                new AiOrderListRequest(
                    query.BranchId,
                    status,
                    from,
                    to,
                    query.Page,
                    pageSize),
                cancellationToken);
            return Result.Success(page);
        }
    }

    internal static class AiOrderStatusFilter
    {
        public static bool TryParse(string value, out OrderStatus status)
        {
            status = default;
            var trimmed = value.Trim();
            if (trimmed.Length == 0 || int.TryParse(trimmed, out _))
            {
                return false;
            }

            return Enum.TryParse(trimmed, ignoreCase: true, out status)
                && Enum.IsDefined(status)
                && string.Equals(status.ToString(), trimmed, StringComparison.OrdinalIgnoreCase);
        }
    }
}
