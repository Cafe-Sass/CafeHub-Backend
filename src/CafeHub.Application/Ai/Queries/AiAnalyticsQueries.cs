using System.Globalization;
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
    public sealed record GetAiSalesSummaryQuery : IQuery<AiSalesSummary>, IAiDateRangeQuery
    {
        public DateOnly? From { get; init; }

        public DateOnly? To { get; init; }

        public Guid? BranchId { get; init; }

        public string? GroupBy { get; init; }
    }

    public sealed class GetAiSalesSummaryQueryValidator : AiDateRangeQueryValidator<GetAiSalesSummaryQuery>
    {
        public GetAiSalesSummaryQueryValidator()
        {
            RuleFor(query => query.GroupBy)
                .Must(value => value is not null && AiSalesGroupBy.TryParse(value, out _))
                .WithMessage("The group_by filter must be day or hour.");
        }
    }

    public sealed class GetAiSalesSummaryQueryHandler(
        IAiReadStore store,
        ICafeSettingsReader settingsReader)
        : IQueryHandler<GetAiSalesSummaryQuery, AiSalesSummary>
    {
        public async Task<Result<AiSalesSummary>> Handle(
            GetAiSalesSummaryQuery query,
            CancellationToken cancellationToken)
        {
            if (query.GroupBy is null || !AiSalesGroupBy.TryParse(query.GroupBy, out var groupBy))
            {
                return Result.Failure<AiSalesSummary>(AiErrors.GroupByInvalid());
            }

            if (query.From is not { } fromDate || query.To is not { } toDate)
            {
                return Result.Failure<AiSalesSummary>(
                    DashboardErrors.InvalidRange("The from and to filters are required."));
            }

            var range = await AiQueryRangeResolver.ResolveRequiredAsync(
                settingsReader,
                fromDate,
                toDate,
                cancellationToken);
            if (range.IsFailure)
            {
                return Result.Failure<AiSalesSummary>(range.Error!);
            }

            var snapshot = await store.GetSalesSummaryAsync(
                new AiSalesSummaryRequest(
                    query.BranchId,
                    range.Value.From,
                    range.Value.To,
                    groupBy,
                    range.Value.TimeZoneId),
                cancellationToken);
            var buckets = FillBuckets(fromDate, toDate, groupBy, snapshot.Buckets);
            return Result.Success(new AiSalesSummary(
                fromDate,
                toDate,
                query.BranchId,
                groupBy,
                buckets.Sum(bucket => bucket.Sales),
                snapshot.Collected,
                buckets.Sum(bucket => bucket.Orders),
                buckets));
        }

        private static List<AiSalesBucket> FillBuckets(
            DateOnly from,
            DateOnly to,
            string groupBy,
            IReadOnlyList<AiSalesBucket> stored)
        {
            var byBucket = stored.ToDictionary(bucket => bucket.Bucket, StringComparer.Ordinal);
            if (groupBy == AiSalesGroupBy.Hour)
            {
                return Enumerable.Range(0, 24)
                    .Select(hour =>
                    {
                        var key = hour.ToString("00", CultureInfo.InvariantCulture);
                        return byBucket.TryGetValue(key, out var bucket)
                            ? bucket
                            : new AiSalesBucket(key, 0m, 0);
                    })
                    .ToList();
            }

            var days = new List<AiSalesBucket>();
            for (var date = from; date < to; date = date.AddDays(1))
            {
                var key = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                days.Add(byBucket.TryGetValue(key, out var bucket)
                    ? bucket
                    : new AiSalesBucket(key, 0m, 0));
            }

            return days;
        }
    }

    public sealed record GetAiSalesItemsQuery : IQuery<OffsetPage<AiSalesItem>>, IAiDateRangeQuery
    {
        public DateOnly? From { get; init; }

        public DateOnly? To { get; init; }

        public Guid? BranchId { get; init; }

        public int Page { get; init; } = 1;

        public int? PageSize { get; init; }
    }

    public sealed class GetAiSalesItemsQueryValidator : AiDateRangeQueryValidator<GetAiSalesItemsQuery>
    {
        public GetAiSalesItemsQueryValidator(PaginationOptions options)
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

    public sealed class GetAiSalesItemsQueryHandler(
        IAiReadStore store,
        ICafeSettingsReader settingsReader,
        PaginationOptions options)
        : IQueryHandler<GetAiSalesItemsQuery, OffsetPage<AiSalesItem>>
    {
        public async Task<Result<OffsetPage<AiSalesItem>>> Handle(
            GetAiSalesItemsQuery query,
            CancellationToken cancellationToken)
        {
            if (query.From is not { } fromDate || query.To is not { } toDate)
            {
                return Result.Failure<OffsetPage<AiSalesItem>>(
                    DashboardErrors.InvalidRange("The from and to filters are required."));
            }

            var range = await AiQueryRangeResolver.ResolveRequiredAsync(
                settingsReader,
                fromDate,
                toDate,
                cancellationToken);
            if (range.IsFailure)
            {
                return Result.Failure<OffsetPage<AiSalesItem>>(range.Error!);
            }

            var page = await store.ListSalesItemsAsync(
                new AiSalesItemsRequest(
                    query.BranchId,
                    range.Value.From,
                    range.Value.To,
                    query.Page,
                    options.ResolvePageSize(query.PageSize)),
                cancellationToken);
            return Result.Success(page);
        }
    }

    public sealed record GetAiPaymentExceptionsQuery : IQuery<OffsetPage<AiPaymentExceptionItem>>, IAiDateRangeQuery
    {
        public DateOnly? From { get; init; }

        public DateOnly? To { get; init; }

        public Guid? BranchId { get; init; }

        public string? Status { get; init; }

        public int Page { get; init; } = 1;

        public int? PageSize { get; init; }
    }

    public sealed class GetAiPaymentExceptionsQueryValidator : AiDateRangeQueryValidator<GetAiPaymentExceptionsQuery>
    {
        public GetAiPaymentExceptionsQueryValidator(PaginationOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            RuleFor(query => query.Status)
                .Must(value => value is null || AiPaymentExceptionStatusFilter.TryParse(value, out _))
                .WithMessage("The status filter must be OpenBill, PendingProof, RejectedProof, or RejectedOrder.");

            RuleFor(query => query.Page)
                .GreaterThanOrEqualTo(1)
                .WithMessage("The page must start at 1.");

            RuleFor(query => query.PageSize)
                .Must(pageSize => pageSize is null || (pageSize >= 1 && pageSize <= options.MaxPageSize))
                .WithMessage($"The page size must be between 1 and {options.MaxPageSize}.");
        }
    }

    public sealed class GetAiPaymentExceptionsQueryHandler(
        IAiReadStore store,
        ICafeSettingsReader settingsReader,
        PaginationOptions options)
        : IQueryHandler<GetAiPaymentExceptionsQuery, OffsetPage<AiPaymentExceptionItem>>
    {
        public async Task<Result<OffsetPage<AiPaymentExceptionItem>>> Handle(
            GetAiPaymentExceptionsQuery query,
            CancellationToken cancellationToken)
        {
            string? status = null;
            if (query.Status is not null)
            {
                if (!AiPaymentExceptionStatusFilter.TryParse(query.Status, out var parsed))
                {
                    return Result.Failure<OffsetPage<AiPaymentExceptionItem>>(AiErrors.ExceptionStatusInvalid());
                }

                status = parsed;
            }

            if (query.From is not { } fromDate || query.To is not { } toDate)
            {
                return Result.Failure<OffsetPage<AiPaymentExceptionItem>>(
                    DashboardErrors.InvalidRange("The from and to filters are required."));
            }

            var range = await AiQueryRangeResolver.ResolveRequiredAsync(
                settingsReader,
                fromDate,
                toDate,
                cancellationToken);
            if (range.IsFailure)
            {
                return Result.Failure<OffsetPage<AiPaymentExceptionItem>>(range.Error!);
            }

            var page = await store.ListPaymentExceptionsAsync(
                new AiPaymentExceptionsRequest(
                    query.BranchId,
                    range.Value.From,
                    range.Value.To,
                    status,
                    query.Page,
                    options.ResolvePageSize(query.PageSize)),
                cancellationToken);
            return Result.Success(page);
        }
    }

    public sealed record GetAiWifiSummaryQuery : IQuery<AiWifiSummary>, IAiDateRangeQuery
    {
        public DateOnly? From { get; init; }

        public DateOnly? To { get; init; }

        public Guid? BranchId { get; init; }
    }

    public sealed class GetAiWifiSummaryQueryValidator : AiDateRangeQueryValidator<GetAiWifiSummaryQuery>
    {
    }

    public sealed class GetAiWifiSummaryQueryHandler(
        IAiReadStore store,
        ICafeSettingsReader settingsReader)
        : IQueryHandler<GetAiWifiSummaryQuery, AiWifiSummary>
    {
        public async Task<Result<AiWifiSummary>> Handle(
            GetAiWifiSummaryQuery query,
            CancellationToken cancellationToken)
        {
            if (query.From is not { } fromDate || query.To is not { } toDate)
            {
                return Result.Failure<AiWifiSummary>(
                    DashboardErrors.InvalidRange("The from and to filters are required."));
            }

            var range = await AiQueryRangeResolver.ResolveRequiredAsync(
                settingsReader,
                fromDate,
                toDate,
                cancellationToken);
            if (range.IsFailure)
            {
                return Result.Failure<AiWifiSummary>(range.Error!);
            }

            var summary = await store.GetWifiSummaryAsync(
                new AiWifiSummaryRequest(query.BranchId, range.Value.From, range.Value.To),
                cancellationToken);
            return Result.Success(summary);
        }
    }

    public interface IAiDateRangeQuery
    {
        DateOnly? From { get; }

        DateOnly? To { get; }
    }

    public abstract class AiDateRangeQueryValidator<T> : AbstractValidator<T>
        where T : IAiDateRangeQuery
    {
        private const int MaximumRangeDays = DashboardDateRange.MaximumDays;

        protected AiDateRangeQueryValidator()
        {
            RuleFor(query => query.From)
                .NotNull()
                .WithMessage("The from filter is required.");

            RuleFor(query => query.To)
                .Must((query, to) =>
                    to is not null
                    && query.From is not null
                    && to.Value > query.From.Value
                    && to.Value.DayNumber - query.From.Value.DayNumber <= MaximumRangeDays)
                .WithMessage(
                    $"The from and to filters are required, to must be after from, and the range must be at most {MaximumRangeDays} days.");
        }
    }

    internal sealed record AiQueryRange(DateTimeOffset From, DateTimeOffset To, string TimeZoneId);

    internal static class AiQueryRangeResolver
    {
        public static async Task<Result<AiQueryRange>> ResolveRequiredAsync(
            ICafeSettingsReader settingsReader,
            DateOnly from,
            DateOnly to,
            CancellationToken cancellationToken)
        {
            var resolved = await ResolveTimeZoneAsync(settingsReader, cancellationToken);
            if (resolved.IsFailure)
            {
                return Result.Failure<AiQueryRange>(resolved.Error!);
            }

            var timeZone = resolved.Value;
            var range = DashboardDateRange.Resolve(from, to, timeZone);
            if (range.IsFailure)
            {
                return Result.Failure<AiQueryRange>(range.Error!);
            }

            var timeZoneId = TimeZoneInfo.TryConvertWindowsIdToIanaId(timeZone.Id, out var ianaId)
                && !string.IsNullOrWhiteSpace(ianaId)
                    ? ianaId
                    : timeZone.Id;
            return Result.Success(new AiQueryRange(
                range.Value.From.ToUniversalTime(),
                range.Value.To.ToUniversalTime(),
                timeZoneId));
        }

        public static async Task<Result<DateOnly>> ResolveLocalDateAsync(
            ICafeSettingsReader settingsReader,
            TimeProvider timeProvider,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(timeProvider);

            var resolved = await ResolveTimeZoneAsync(settingsReader, cancellationToken);
            if (resolved.IsFailure)
            {
                return Result.Failure<DateOnly>(resolved.Error!);
            }

            var local = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), resolved.Value);
            return Result.Success(DateOnly.FromDateTime(local.DateTime));
        }

        private static async Task<Result<TimeZoneInfo>> ResolveTimeZoneAsync(
            ICafeSettingsReader settingsReader,
            CancellationToken cancellationToken)
        {
            var settings = await settingsReader.GetAsync(cancellationToken);
            if (settings is null || string.IsNullOrWhiteSpace(settings.Timezone))
            {
                return Result.Failure<TimeZoneInfo>(DashboardErrors.TimeZoneUnavailable());
            }

            try
            {
                return Result.Success(TimeZoneInfo.FindSystemTimeZoneById(settings.Timezone));
            }
            catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                return Result.Failure<TimeZoneInfo>(DashboardErrors.TimeZoneUnavailable());
            }
        }
    }

    internal static class AiSalesGroupBy
    {
        public const string Day = "day";
        public const string Hour = "hour";

        public static bool TryParse(string value, out string groupBy)
        {
            var trimmed = value.Trim();
            if (string.Equals(trimmed, Day, StringComparison.OrdinalIgnoreCase))
            {
                groupBy = Day;
                return true;
            }

            if (string.Equals(trimmed, Hour, StringComparison.OrdinalIgnoreCase))
            {
                groupBy = Hour;
                return true;
            }

            groupBy = string.Empty;
            return false;
        }
    }

    internal static class AiPaymentExceptionStatusFilter
    {
        public const string OpenBill = "OpenBill";
        public const string PendingProof = "PendingProof";
        public const string RejectedProof = "RejectedProof";
        public const string RejectedOrder = "RejectedOrder";

        private static readonly string[] Values = [OpenBill, PendingProof, RejectedProof, RejectedOrder];

        public static bool TryParse(string value, out string status)
        {
            var trimmed = value.Trim();
            foreach (var candidate in Values)
            {
                if (string.Equals(candidate, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    status = candidate;
                    return true;
                }
            }

            status = string.Empty;
            return false;
        }
    }
}
