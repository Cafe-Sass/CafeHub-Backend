using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu;
using CafeHub.Application.Menu.Commands;
using CafeHub.Application.Menu.Extraction;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Menu;
using CafeHub.UnitTests.Branches;
using Microsoft.Extensions.Logging;

namespace CafeHub.UnitTests.Menu.Commands
{
    public sealed class ExtractMenuImportCommandHandlerTests
    {
        private static readonly Guid TenantId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid ActorId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

        private readonly FakeMenuImportStore store = new();
        private readonly FakeMenuExtractionProvider provider = new();

        [Fact]
        public async Task SuccessfulExtraction_CreatesValidatedDraftsAndMarksTheSessionExtracted()
        {
            var session = UploadedSession();
            store.Session = session;
            store.ActiveProductNames.Add("latte");
            provider.Extraction = Success(
                new MenuExtractionItem("Drinks", null, "Mocha", "Regular", 5.50m),
                new MenuExtractionItem("Drinks", null, "Latte", "Regular", 4.00m),
                new MenuExtractionItem("Drinks", null, "  ", "Regular", null),
                new MenuExtractionItem("Drinks", null, "Tea", "Regular", -1m));

            var result = await Handler().Handle(new ExtractMenuImportCommand(session.Id), default);

            Assert.True(result.IsSuccess);
            Assert.Equal(MenuImportSessionStatus.Extracted.ToString(), result.Value.Status);
            Assert.Equal(session.MediaKey, Assert.Single(provider.MediaKeys));
            Assert.Empty(store.Saved);
            var drafts = store.DraftsFor(session.Id);
            Assert.Equal(4, drafts.Count);
            Assert.Null(drafts[0].ValidationErrors);
            Assert.Equal(5.50m, drafts[0].Price);
            Assert.Contains("A product with this name already exists.", drafts[1].ValidationErrors);
            Assert.Contains("The product name is required.", drafts[2].ValidationErrors);
            Assert.Contains("The price is required.", drafts[2].ValidationErrors);
            Assert.Contains("The price is invalid.", drafts[3].ValidationErrors);
            Assert.Null(drafts[3].Price);
        }

        [Fact]
        public async Task ReRunningExtraction_ReplacesThePreviousDrafts()
        {
            var session = UploadedSession();
            session.MarkExtracted(Now);
            store.Session = session;
            store.SeedDrafts(session.Id, OldDraft(session.Id));
            provider.Extraction = Success(new MenuExtractionItem("Drinks", "Menu", "New item", "Large", 2.00m));

            var result = await Handler().Handle(new ExtractMenuImportCommand(session.Id), default);

            Assert.True(result.IsSuccess);
            var call = Assert.Single(store.Replaced);
            Assert.Equal(session.Id, call.SessionId);
            var draft = Assert.Single(store.DraftsFor(session.Id));
            Assert.Equal("New item", draft.ProductName);
            Assert.Equal("Menu", draft.ParentCategoryName);
            Assert.Equal("Large", draft.SizeName);
        }

        [Fact]
        public async Task ProviderFailure_MarksTheSessionFailedWithTheClosedCode()
        {
            var session = UploadedSession();
            store.Session = session;
            provider.Extraction = Result.Failure<MenuExtractionResult>(
                Error.Failure("MenuExtraction.Upstream", "The provider rejected the request."));

            var result = await Handler().Handle(new ExtractMenuImportCommand(session.Id), default);

            Assert.Equal(MenuImportErrors.ExtractionUnavailable(), result.Error);
            Assert.Equal(ErrorType.ServiceUnavailable, result.Error!.Type);
            Assert.Equal(MenuImportSessionStatus.Failed, session.Status);
            Assert.Equal(MenuImportErrors.ExtractionUnavailableCode, session.FailureCode);
            Assert.Single(store.Saved);
            Assert.Empty(store.Replaced);
        }

        [Fact]
        public async Task ProviderException_MapsToUnavailable_MarksRetryableFailed_AndHidesDetails()
        {
            const string secretDetail = "https://ocr.internal/v1/menus/extract?key=super-secret-key";
            var session = UploadedSession();
            store.Session = session;
            var logger = new RecordingLogger<ExtractMenuImportCommandHandler>();
            var throwing = new ThrowingMenuExtractionProvider(new InvalidOperationException(secretDetail));

            var result = await Handler(throwing, logger).Handle(new ExtractMenuImportCommand(session.Id), default);

            Assert.Equal(MenuImportErrors.ExtractionUnavailable(), result.Error);
            Assert.Equal(ErrorType.ServiceUnavailable, result.Error!.Type);
            Assert.DoesNotContain(secretDetail, result.Error.Message, StringComparison.Ordinal);
            Assert.Equal(MenuImportSessionStatus.Failed, session.Status);
            Assert.Equal(MenuImportErrors.ExtractionUnavailableCode, session.FailureCode);
            Assert.Single(store.Saved);
            Assert.Contains(logger.Entries, entry => entry.Exception is InvalidOperationException);
            Assert.Contains(
                logger.Entries,
                entry => entry.Exception?.Message.Contains(secretDetail, StringComparison.Ordinal) == true);

            provider.Extraction = Success(new MenuExtractionItem("Drinks", null, "Tea", "Regular", 2.00m));
            var retried = await Handler().Handle(new ExtractMenuImportCommand(session.Id), default);

            Assert.True(retried.IsSuccess);
            Assert.Equal(MenuImportSessionStatus.Extracted, session.Status);
            Assert.Single(store.DraftsFor(session.Id));
        }

        [Fact]
        public async Task ProviderTimeout_MapsToUnavailable_AndMarksRetryableFailed()
        {
            var session = UploadedSession();
            store.Session = session;
            var timingOut = new ThrowingMenuExtractionProvider(new TaskCanceledException("timed out"));

            var result = await Handler(timingOut).Handle(new ExtractMenuImportCommand(session.Id), default);

            Assert.Equal(MenuImportErrors.ExtractionUnavailable(), result.Error);
            Assert.Equal(MenuImportSessionStatus.Failed, session.Status);
            Assert.Equal(MenuImportErrors.ExtractionUnavailableCode, session.FailureCode);
            Assert.Single(store.Saved);
        }

        [Fact]
        public async Task ProviderUnavailableResult_MapsToUnavailable_AndMarksRetryableFailed()
        {
            var session = UploadedSession();
            store.Session = session;
            provider.Extraction = Result.Failure<MenuExtractionResult>(MenuImportErrors.ExtractionUnavailable());

            var result = await Handler().Handle(new ExtractMenuImportCommand(session.Id), default);

            Assert.Equal(MenuImportErrors.ExtractionUnavailable(), result.Error);
            Assert.Equal(MenuImportSessionStatus.Failed, session.Status);
            Assert.Equal(MenuImportErrors.ExtractionUnavailableCode, session.FailureCode);
            Assert.Single(store.Saved);
        }

        [Fact]
        public async Task CallerCancellation_IsNotSwallowedByTheHandler()
        {
            var session = UploadedSession();
            store.Session = session;
            using var cts = new CancellationTokenSource();
            await cts.CancelAsync();
            var cancelling = new ThrowingMenuExtractionProvider(new OperationCanceledException(cts.Token));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => Handler(cancelling).Handle(new ExtractMenuImportCommand(session.Id), cts.Token));

            Assert.Equal(MenuImportSessionStatus.Uploaded, session.Status);
            Assert.Empty(store.Saved);
        }

        [Fact]
        public async Task NotConfiguredProvider_ReturnsTheBusinessErrorAndLeavesTheSessionUntouched()
        {
            var session = UploadedSession();
            store.Session = session;

            var result = await new ExtractMenuImportCommandHandler(
                    store, new NotConfiguredMenuExtractionProvider(), new FixedTimeProvider(Now))
                .Handle(new ExtractMenuImportCommand(session.Id), default);

            Assert.Equal(MenuImportErrors.ProviderNotConfigured(), result.Error);
            Assert.Equal(MenuImportSessionStatus.Uploaded, session.Status);
            Assert.Empty(store.Saved);
            Assert.Empty(store.Replaced);
        }

        [Theory]
        [InlineData(nameof(MenuImportSessionStatus.Applied))]
        [InlineData(nameof(MenuImportSessionStatus.Discarded))]
        public async Task NonReviewableSession_IsRefusedBeforeTheProvider(string status)
        {
            var session = UploadedSession();
            if (status == nameof(MenuImportSessionStatus.Applied))
            {
                session.MarkExtracted(Now);
                session.Apply(ActorId, 0, 0, Now);
            }
            else
            {
                session.Discard(Now);
            }

            store.Session = session;
            var result = await Handler().Handle(new ExtractMenuImportCommand(session.Id), default);

            Assert.Equal(MenuImportErrors.NotReviewable(), result.Error);
            Assert.Empty(provider.MediaKeys);
            Assert.Empty(store.Replaced);
        }

        [Fact]
        public async Task MissingSession_ReturnsNotFound()
        {
            var result = await Handler().Handle(new ExtractMenuImportCommand(Guid.NewGuid()), default);

            Assert.Equal(MenuImportErrors.NotFound(), result.Error);
            Assert.Empty(provider.MediaKeys);
        }

        [Fact]
        public async Task EmptyExtraction_MarksTheSessionExtractedWithNoDrafts()
        {
            var session = UploadedSession();
            store.Session = session;

            var result = await Handler().Handle(new ExtractMenuImportCommand(session.Id), default);

            Assert.True(result.IsSuccess);
            Assert.Empty(store.DraftsFor(session.Id));
            Assert.Single(store.Replaced);
        }

        private ExtractMenuImportCommandHandler Handler(
            IMenuExtractionProvider? extractionProvider = null,
            ILogger<ExtractMenuImportCommandHandler>? logger = null) =>
            new(store, extractionProvider ?? provider, new FixedTimeProvider(Now), logger);

        private static MenuImportSession UploadedSession() => MenuImportSession.Create(
            Guid.NewGuid(), $"tenants/{TenantId:D}/menu-import", ActorId, Now);

        private static MenuImportDraftItem OldDraft(Guid sessionId) => MenuImportDraftItem.Create(
            Guid.NewGuid(), sessionId, "Drinks", null, "Old item", "Regular", 1.00m, null, Now);

        private static Result<MenuExtractionResult> Success(params MenuExtractionItem[] items) =>
            Result.Success(new MenuExtractionResult(items));

        private sealed class ThrowingMenuExtractionProvider(Exception exception) : IMenuExtractionProvider
        {
            public Task<Result<MenuExtractionResult>> ExtractAsync(
                string mediaKey, CancellationToken cancellationToken) =>
                Task.FromException<Result<MenuExtractionResult>>(exception);
        }

        private sealed class RecordingLogger<T> : ILogger<T>
        {
            public List<LogEntry> Entries { get; } = new();

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                Entries.Add(new LogEntry(formatter(state, exception), exception));
        }

        private sealed record LogEntry(string Message, Exception? Exception);
    }
}
