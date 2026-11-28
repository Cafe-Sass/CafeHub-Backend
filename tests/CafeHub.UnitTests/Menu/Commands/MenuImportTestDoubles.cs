using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu.Commands;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Menu.Extraction;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Tenants;
using MediatR;

namespace CafeHub.UnitTests.Menu.Commands
{
    internal sealed class FakeMenuImportStore : IMenuImportStore
    {
        private readonly Dictionary<Guid, List<MenuImportDraftItem>> draftsBySession = new();

        public List<MenuImportSession> Added { get; } = new();

        public List<ListImportCall> Listed { get; } = new();

        public List<Guid> Gotten { get; } = new();

        public List<Guid> Found { get; } = new();

        public HashSet<string> ActiveProductNames { get; } = new(StringComparer.Ordinal);

        public List<MenuImportSession> Saved { get; } = new();

        public List<ReplaceDraftsCall> Replaced { get; } = new();

        public List<MenuImportCategoryLookup> Categories { get; } = new();

        public List<MenuImportSession> Applied { get; } = new();

        public MenuImportSession? Session { get; set; }

        public MenuImportSessionResponse? Response { get; set; }

        public Error? Failure { get; set; }

        public Task<Result<MenuImportSessionResponse>> AddAsync(
            MenuImportSession session, CancellationToken cancellationToken)
        {
            Added.Add(session);
            return Task.FromResult(Result.Success(Response ?? ToResponse(session)));
        }

        public Task<OffsetPage<MenuImportSessionResponse>> ListAsync(
            int page, int pageSize, bool includeTotalCount, CancellationToken cancellationToken)
        {
            Listed.Add(new ListImportCall(page, pageSize, includeTotalCount));
            return Task.FromResult(OffsetPage<MenuImportSessionResponse>.Create([], page, pageSize, null));
        }

        public Task<MenuImportSessionResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
        {
            Gotten.Add(id);
            if (Response is not null)
            {
                return Task.FromResult<MenuImportSessionResponse?>(Response);
            }

            return Task.FromResult<MenuImportSessionResponse?>(
                Session is not null && Session.Id == id ? ToResponse(Session) : null);
        }

        public Task<MenuImportSession?> FindAsync(Guid id, CancellationToken cancellationToken)
        {
            Found.Add(id);
            return Task.FromResult(Session is not null && Session.Id == id ? Session : null);
        }

        public Task<IReadOnlySet<string>> ListActiveProductNamesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<string>>(ActiveProductNames);

        public Task<Result<MenuImportSessionResponse>> SaveAsync(
            MenuImportSession session, CancellationToken cancellationToken)
        {
            Saved.Add(session);
            return Task.FromResult(Result.Success(Response ?? ToResponse(session)));
        }

        public Task<Result<MenuImportSessionResponse>> ReplaceDraftsAsync(
            MenuImportSession session, IReadOnlyList<MenuImportDraftItem> drafts, CancellationToken cancellationToken)
        {
            Replaced.Add(new ReplaceDraftsCall(session.Id, drafts));
            draftsBySession[session.Id] = drafts.ToList();
            return Task.FromResult(Result.Success(Response ?? ToResponse(session)));
        }

        public void SeedDrafts(Guid sessionId, params MenuImportDraftItem[] drafts) =>
            draftsBySession[sessionId] = drafts.ToList();

        public IReadOnlyList<MenuImportDraftItem> DraftsFor(Guid sessionId) =>
            draftsBySession.TryGetValue(sessionId, out var drafts) ? drafts : [];

        public Task<IReadOnlyList<MenuImportDraftItem>> ListDraftItemsAsync(
            Guid sessionId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MenuImportDraftItem>>(
                DraftsFor(sessionId)
                    .Where(item => item.Status == MenuImportDraftItemStatus.Active)
                    .OrderBy(item => item.CreatedAt)
                    .ThenBy(item => item.Id)
                    .ToArray());

        public Task<MenuImportDraftItem?> FindDraftItemAsync(
            Guid sessionId, Guid itemId, CancellationToken cancellationToken) =>
            Task.FromResult(DraftsFor(sessionId).SingleOrDefault(item => item.Id == itemId));

        public Task<Result<MenuImportDraftItemResponse>> SaveDraftItemAsync(
            MenuImportDraftItem item, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success(MenuImportDraftItemResponse.From(item)));

        public Task<Result> RemoveDraftItemAsync(
            MenuImportDraftItem item, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success());

        public Task<IReadOnlyList<MenuImportCategoryLookup>> ListActiveCategoriesAsync(
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MenuImportCategoryLookup>>(Categories.ToArray());

        public Task<Result<MenuImportSessionResponse>> SaveAppliedAsync(
            MenuImportSession session, Guid actorId, CancellationToken cancellationToken)
        {
            Applied.Add(session);
            return Task.FromResult(Result.Success(ToResponse(session)));
        }

        public static MenuImportSessionResponse ToResponse(MenuImportSession session) => new(
            session.Id,
            session.Status.ToString(),
            session.FailureCode,
            session.CreatedBy,
            session.AppliedBy,
            session.AppliedAt,
            session.CreatedCategoryCount,
            session.CreatedProductCount,
            session.CreatedAt,
            session.UpdatedAt);
    }

    internal sealed record ListImportCall(int Page, int PageSize, bool IncludeTotalCount);

    internal sealed record ReplaceDraftsCall(Guid SessionId, IReadOnlyList<MenuImportDraftItem> Drafts);

    internal sealed class FakeMenuExtractionProvider : IMenuExtractionProvider
    {
        public Result<MenuExtractionResult> Extraction { get; set; } =
            Result.Success(new MenuExtractionResult([]));

        public List<string> MediaKeys { get; } = new();

        public Task<Result<MenuExtractionResult>> ExtractAsync(
            string mediaKey, CancellationToken cancellationToken)
        {
            MediaKeys.Add(mediaKey);
            return Task.FromResult(Extraction);
        }
    }

    internal sealed class FakeMenuApplySender : ISender
    {
        public List<CreateMenuCategoryCommand> Categories { get; } = new();

        public List<CreateProductCommand> Products { get; } = new();

        public Error? CategoryFailure { get; set; }

        public Error? ProductFailure { get; set; }

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            object result;
            switch (request)
            {
                case CreateMenuCategoryCommand command:
                    Categories.Add(command);
                    result = CategoryFailure is null
                        ? Result.Success(new MenuCategoryResponse(
                            Guid.CreateVersion7(), command.ParentId, command.Name, command.SortOrder, "Active", "1"))
                        : Result.Failure<MenuCategoryResponse>(CategoryFailure);
                    break;
                case CreateProductCommand command:
                    Products.Add(command);
                    result = ProductFailure is null
                        ? Result.Success(FakeProductStore.Product())
                        : Result.Failure<ProductResponse>(ProductFailure);
                    break;
                default:
                    throw new NotSupportedException($"Unexpected request {request.GetType().Name}.");
            }

            return Task.FromResult((TResponse)result);
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
            where TRequest : IRequest =>
            throw new NotSupportedException("The apply handler must send a request with a response.");

        public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The apply handler must send a typed request.");

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
            IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The apply handler does not create streams.");

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The apply handler does not create streams.");
    }
}
