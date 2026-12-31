using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Ai.Contracts;
using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.CafeProfile.Contracts;
using CafeHub.Application.Dashboard;
using CafeHub.Application.Pagination;
using FluentValidation;

namespace CafeHub.Application.Ai.Queries
{
    public sealed record GetAiInventoryStockQuery : IQuery<OffsetPage<AiInventoryStockItem>>
    {
        public Guid? BranchId { get; init; }

        public int Page { get; init; } = 1;

        public int? PageSize { get; init; }
    }

    public sealed class GetAiInventoryStockQueryValidator : AbstractValidator<GetAiInventoryStockQuery>
    {
        public GetAiInventoryStockQueryValidator(PaginationOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            RuleFor(query => query.Page)
                .GreaterThanOrEqualTo(1)
                .WithMessage("The page must start at 1.");

            RuleFor(query => query.PageSize)
                .Must(pageSize => pageSize is null || (pageSize >= 1 && pageSize <= options.MaxPageSize))
                .WithMessage($"The page size must be between 1 and {options.MaxPageSize}.");
        }
    }

    public sealed class GetAiInventoryStockQueryHandler(
        IAiReadStore store,
        ICafeSettingsReader settingsReader,
        TimeProvider timeProvider,
        PaginationOptions options)
        : IQueryHandler<GetAiInventoryStockQuery, OffsetPage<AiInventoryStockItem>>
    {
        public async Task<Result<OffsetPage<AiInventoryStockItem>>> Handle(
            GetAiInventoryStockQuery query,
            CancellationToken cancellationToken)
        {
            var today = await AiQueryRangeResolver.ResolveLocalDateAsync(
                settingsReader,
                timeProvider,
                cancellationToken);
            if (today.IsFailure)
            {
                return Result.Failure<OffsetPage<AiInventoryStockItem>>(today.Error!);
            }

            var page = await store.ListInventoryStockAsync(
                new AiInventoryStockRequest(
                    query.BranchId,
                    today.Value,
                    query.Page,
                    options.ResolvePageSize(query.PageSize)),
                cancellationToken);
            return Result.Success(page);
        }
    }

    public sealed record GetAiInventoryMovementsQuery : IQuery<OffsetPage<AiInventoryMovement>>, IAiDateRangeQuery
    {
        public DateOnly? From { get; init; }

        public DateOnly? To { get; init; }

        public Guid? BranchId { get; init; }

        public int Page { get; init; } = 1;

        public int? PageSize { get; init; }
    }

    public sealed class GetAiInventoryMovementsQueryValidator : AiDateRangeQueryValidator<GetAiInventoryMovementsQuery>
    {
        public GetAiInventoryMovementsQueryValidator(PaginationOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            RuleFor(query => query.Page)
                .GreaterThanOrEqualTo(1)
                .WithMessage("The page must start at 1.");

            RuleFor(query => query.PageSize)
                .Must(pageSize => pageSize is null || (pageSize >= 1 && pageSize <= options.MaxPageSize))
                .WithMessage($"The page size must be between 1 and {options.MaxPageSize}.");
        }
    }

    public sealed class GetAiInventoryMovementsQueryHandler(
        IAiReadStore store,
        ICafeSettingsReader settingsReader,
        PaginationOptions options)
        : IQueryHandler<GetAiInventoryMovementsQuery, OffsetPage<AiInventoryMovement>>
    {
        public async Task<Result<OffsetPage<AiInventoryMovement>>> Handle(
            GetAiInventoryMovementsQuery query,
            CancellationToken cancellationToken)
        {
            if (query.From is not { } fromDate || query.To is not { } toDate)
            {
                return Result.Failure<OffsetPage<AiInventoryMovement>>(
                    DashboardErrors.InvalidRange("The from and to filters are required."));
            }

            var range = await AiQueryRangeResolver.ResolveRequiredAsync(
                settingsReader,
                fromDate,
                toDate,
                cancellationToken);
            if (range.IsFailure)
            {
                return Result.Failure<OffsetPage<AiInventoryMovement>>(range.Error!);
            }

            var page = await store.ListInventoryMovementsAsync(
                new AiInventoryMovementsRequest(
                    query.BranchId,
                    range.Value.From,
                    range.Value.To,
                    query.Page,
                    options.ResolvePageSize(query.PageSize)),
                cancellationToken);
            return Result.Success(page);
        }
    }

    public sealed record GetAiStaffAttendanceQuery : IQuery<OffsetPage<AiStaffAttendanceItem>>
    {
        public DateOnly? Date { get; init; }

        public Guid? BranchId { get; init; }

        public int Page { get; init; } = 1;

        public int? PageSize { get; init; }
    }

    public sealed class GetAiStaffAttendanceQueryValidator : AbstractValidator<GetAiStaffAttendanceQuery>
    {
        public GetAiStaffAttendanceQueryValidator(PaginationOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            RuleFor(query => query.Date)
                .NotNull()
                .WithMessage("The date filter is required.");

            RuleFor(query => query.Page)
                .GreaterThanOrEqualTo(1)
                .WithMessage("The page must start at 1.");

            RuleFor(query => query.PageSize)
                .Must(pageSize => pageSize is null || (pageSize >= 1 && pageSize <= options.MaxPageSize))
                .WithMessage($"The page size must be between 1 and {options.MaxPageSize}.");
        }
    }

    public sealed class GetAiStaffAttendanceQueryHandler(
        IAiReadStore store,
        ICafeSettingsReader settingsReader,
        PaginationOptions options)
        : IQueryHandler<GetAiStaffAttendanceQuery, OffsetPage<AiStaffAttendanceItem>>
    {
        public async Task<Result<OffsetPage<AiStaffAttendanceItem>>> Handle(
            GetAiStaffAttendanceQuery query,
            CancellationToken cancellationToken)
        {
            if (query.Date is not { } date)
            {
                return Result.Failure<OffsetPage<AiStaffAttendanceItem>>(
                    DashboardErrors.InvalidRange("The date filter is required."));
            }

            var range = await AiQueryRangeResolver.ResolveRequiredAsync(
                settingsReader,
                date,
                date.AddDays(1),
                cancellationToken);
            if (range.IsFailure)
            {
                return Result.Failure<OffsetPage<AiStaffAttendanceItem>>(range.Error!);
            }

            var page = await store.ListStaffAttendanceAsync(
                new AiStaffAttendanceRequest(
                    query.BranchId,
                    range.Value.From,
                    range.Value.To,
                    query.Page,
                    options.ResolvePageSize(query.PageSize)),
                cancellationToken);
            return Result.Success(page);
        }
    }
}
