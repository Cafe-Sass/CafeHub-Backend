using System.Reflection;
using CafeHub.Application.Abstractions.Behaviors;
using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Persistence;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.Audit;
using CafeHub.Application.Identity;
using CafeHub.Application.Insights;
using CafeHub.Application.Insights.Commands;
using CafeHub.Application.Insights.Contracts;
using CafeHub.Application.Insights.DTOs;
using CafeHub.Application.Tenancy;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Controllers;
using CafeHub.WebApi.Hubs;
using FluentValidation.TestHelper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests.Insights
{
    public sealed class AiInsightIngestionTests
    {
        private static readonly Guid BranchA = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid BranchB = Guid.Parse("22222222-2222-2222-2222-222222222222");
        private static readonly Guid UserId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly Guid CardId = Guid.Parse("44444444-4444-4444-4444-444444444444");
        private static readonly Guid RunEntityId = Guid.Parse("55555555-5555-5555-5555-555555555555");
        private static readonly Guid TenantId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        private static readonly Guid KeyId = Guid.Parse("88888888-8888-8888-8888-888888888888");
        private static readonly DateTimeOffset Now = new(2026, 11, 28, 9, 30, 0, TimeSpan.Zero);

        [Fact]
        public void Validator_AcceptsAValidRunAndAnEmptyRun()
        {
            var validator = Validator();

            validator.TestValidate(Command(ValidCard())).ShouldNotHaveAnyValidationErrors();
            validator.TestValidate(new IngestAiInsightsCommand { RunId = "run-1", Cards = [] })
                .ShouldNotHaveAnyValidationErrors();
            validator.TestValidate(new IngestAiInsightsCommand { RunId = "run-1" })
                .ShouldNotHaveAnyValidationErrors();
            validator.TestValidate(Command(ValidCard() with
            {
                CardKey = " card-a ",
                Title = "  Title  ",
                Observation = "  Observation\n  ",
                WhyItMatters = "  Why  ",
                SuggestedAction = "  Action  ",
                Link = " dashboard ",
                Evidence = [new AiInsightEvidenceInput { Key = " key ", Value = 1m }],
            })).ShouldNotHaveAnyValidationErrors();
        }

        [Theory]
        [InlineData("emptyRunId")]
        [InlineData("longRunId")]
        [InlineData("tooManyCards")]
        [InlineData("duplicateCardKeys")]
        [InlineData("badCardKey")]
        [InlineData("emptyTitle")]
        [InlineData("longObservation")]
        [InlineData("controlCharacter")]
        [InlineData("noEvidence")]
        [InlineData("tooManyEvidenceRows")]
        [InlineData("emptyEvidenceKey")]
        [InlineData("missingEvidenceValue")]
        [InlineData("badStrength")]
        [InlineData("badSeverity")]
        [InlineData("badLink")]
        [InlineData("pastValidUntil")]
        public void Validator_RejectsInvalidPayloadsWithFieldPaths(string invalidCase)
        {
            var command = invalidCase switch
            {
                "emptyRunId" => Command(ValidCard()) with { RunId = " " },
                "longRunId" => Command(ValidCard()) with { RunId = new string('r', 65) },
                "tooManyCards" => Command([.. Enumerable.Range(0, 21).Select(index =>
                {
                    var card = ValidCard();
                    return card with { CardKey = $"card-{index}" };
                })]),
                "duplicateCardKeys" => Command(ValidCard(), ValidCard() with { CardKey = " card-a " }),
                "badCardKey" => Command(ValidCard() with { CardKey = "Bad Key!" }),
                "emptyTitle" => Command(ValidCard() with { Title = " " }),
                "longObservation" => Command(ValidCard() with { Observation = new string('o', 1001) }),
                "controlCharacter" => Command(ValidCard() with { Title = "bad\u0007title" }),
                "noEvidence" => Command(ValidCard() with { Evidence = [] }),
                "tooManyEvidenceRows" => Command(ValidCard() with
                {
                    Evidence = [.. Enumerable.Range(0, 11).Select(index => new AiInsightEvidenceInput
                    {
                        Key = $"key-{index}",
                        Value = index,
                    })],
                }),
                "emptyEvidenceKey" => Command(ValidCard() with
                {
                    Evidence = [new AiInsightEvidenceInput { Key = " ", Value = 1m }],
                }),
                "missingEvidenceValue" => Command(ValidCard() with
                {
                    Evidence = [new AiInsightEvidenceInput { Key = "key" }],
                }),
                "badStrength" => Command(ValidCard() with { EvidenceStrength = "VeryHigh" }),
                "badSeverity" => Command(ValidCard() with { Severity = "Urgent" }),
                "badLink" => Command(ValidCard() with { Link = "https://evil.example" }),
                "pastValidUntil" => Command(ValidCard()) with { ValidUntil = Now.AddMinutes(-1) },
                _ => throw new InvalidOperationException(invalidCase),
            };

            var result = Validator().TestValidate(command);

            Assert.False(result.IsValid);
            Assert.All(result.Errors, error =>
                Assert.True(
                    error.PropertyName.StartsWith("RunId", StringComparison.Ordinal)
                    || error.PropertyName.StartsWith("ValidUntil", StringComparison.Ordinal)
                    || error.PropertyName.StartsWith("Cards", StringComparison.Ordinal),
                    error.PropertyName));
        }

        [Fact]
        public async Task Handler_NormalizesExpiryAndAuditsWithoutCardText()
        {
            var store = new FakeStore
            {
                Outcome = Outcome(received: 2, created: 1) with
                {
                    ChangedCards = [new AiInsightChangedCard(CardId, BranchA)],
                },
            };
            var auditWriter = new RecordingAuditWriter();
            var queue = new InsightChangeQueue();
            var handler = Handler(store, auditWriter, queue);
            var card = ValidCard() with
            {
                CardKey = " card-a ",
                Title = "  Stored title  ",
                Evidence = [new AiInsightEvidenceInput { Key = " key ", Value = 40m }],
                Link = " dashboard ",
                EvidenceStrength = "high",
                Severity = "critical",
            };

            var result = await handler.Handle(
                Command(card) with { RunId = " run-1 ", ValidUntil = Now.AddDays(90) },
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(Now.AddDays(30), store.LastData!.Cards[0].ValidUntil);
            Assert.Equal("run-1", store.LastData.RunId);
            Assert.Equal("card-a", store.LastData.Cards[0].CardKey);
            Assert.Equal("Stored title", store.LastData.Cards[0].Title);
            Assert.Equal("key", store.LastData.Cards[0].Evidence[0].Key);
            Assert.Equal("dashboard", store.LastData.Cards[0].LinkTarget);
            Assert.Equal("High", store.LastData.Cards[0].EvidenceStrength);
            Assert.Equal("Critical", store.LastData.Cards[0].Severity);
            Assert.Equal(new AiInsightIngestResponse("run-1", 2, 1, 0, 0, 0), result.Value);

            var entry = Assert.Single(auditWriter.Entries);
            Assert.Equal("ai.insights.ingested", entry.Action);
            Assert.Equal("ai_insight_runs", entry.TargetType);
            Assert.Equal(RunEntityId, entry.TargetId);
            Assert.Null(entry.ActorUserId);
            Assert.True(entry.SystemActor);
            var serialized = string.Join(
                '|',
                entry.Changes!.Fields.Select(field => $"{field.Name}={field.After}"));
            Assert.Contains($"RunId=run-1", serialized, StringComparison.Ordinal);
            Assert.Contains($"ServiceKeyId={KeyId:D}", serialized, StringComparison.Ordinal);
            Assert.Contains($"CardIds={CardId:D}", serialized, StringComparison.Ordinal);
            Assert.Contains("Received=2", serialized, StringComparison.Ordinal);
            Assert.Contains("Created=1", serialized, StringComparison.Ordinal);
            Assert.DoesNotContain("Stored title", serialized, StringComparison.Ordinal);
            Assert.DoesNotContain("Stored observation", serialized, StringComparison.Ordinal);
            Assert.DoesNotContain("Stored why", serialized, StringComparison.Ordinal);
            Assert.DoesNotContain("Stored action", serialized, StringComparison.Ordinal);
            Assert.DoesNotContain("card-a", serialized, StringComparison.Ordinal);

            var change = Assert.Single(queue.Drain());
            Assert.Equal("run-1", change.RunId);
            Assert.Equal(CardId, Assert.Single(change.Cards).Id);
        }

        [Fact]
        public async Task Handler_DefaultValidUntilIsTwentyFourHours()
        {
            var store = new FakeStore { Outcome = Outcome(received: 1, created: 1) };
            var handler = Handler(store, new RecordingAuditWriter(), new InsightChangeQueue());

            await handler.Handle(Command(ValidCard()), CancellationToken.None);

            Assert.Equal(Now.AddHours(24), store.LastData!.Cards[0].ValidUntil);
        }

        [Fact]
        public async Task Handler_UnknownBranch_FailsWithTheCardFieldPath()
        {
            var store = new FakeStore { BranchIds = [BranchA] };
            var handler = Handler(store, new RecordingAuditWriter(), new InsightChangeQueue());

            var result = await handler.Handle(Command(ValidCard() with { BranchId = BranchB }), CancellationToken.None);

            Assert.True(result.IsFailure);
            var validation = Assert.IsType<ValidationError>(result.Error);
            var error = Assert.Single(validation.Errors);
            Assert.Equal("Cards[0].BranchId", error.Field);
            Assert.Null(store.LastData);
        }

        [Fact]
        public async Task Handler_RepeatedRun_ReturnsStoredCountsWithoutAuditOrPublish()
        {
            var store = new FakeStore
            {
                Outcome = Outcome(received: 2, created: 2) with { IsReplay = true },
            };
            var auditWriter = new RecordingAuditWriter();
            var queue = new InsightChangeQueue();
            var handler = Handler(store, auditWriter, queue);

            var result = await handler.Handle(Command(ValidCard()), CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(2, result.Value.Created);
            Assert.Empty(auditWriter.Entries);
            Assert.Empty(queue.Drain());
        }

        [Fact]
        public async Task DismissHandler_DismissesOnceAndPublishesIdsOnly()
        {
            var store = new FakeStore
            {
                Dismissal = new AiInsightDismissal(true, false, BranchA, "card-a"),
            };
            var auditWriter = new RecordingAuditWriter();
            var queue = new InsightChangeQueue();
            var handler = DismissHandler(
                store,
                auditWriter,
                queue,
                new TenantAccountAccess(true, "1", true) { BranchId = BranchA });

            var result = await handler.Handle(new DismissInsightCommand(CardId), CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(new DismissInsightResponse(CardId, "Dismissed"), result.Value);
            Assert.Equal(BranchA, store.LastDismissScope);
            Assert.False(store.LastDismissIsOwner);
            Assert.Equal(UserId, store.LastDismissUserId);
            var entry = Assert.Single(auditWriter.Entries);
            Assert.Equal("ai.insight.dismissed", entry.Action);
            Assert.Equal(UserId, entry.ActorUserId);
            Assert.False(entry.SystemActor);
            Assert.Equal("ai_insight_cards", entry.TargetType);
            Assert.Equal(CardId, entry.TargetId);
            var change = Assert.Single(queue.Drain());
            Assert.Null(change.RunId);
            Assert.Equal(CardId, Assert.Single(change.Cards).Id);
        }

        [Fact]
        public async Task DismissHandler_AlreadyDismissed_DoesNotAuditOrPublishAgain()
        {
            var store = new FakeStore
            {
                Dismissal = new AiInsightDismissal(true, true, BranchA, "card-a"),
            };
            var auditWriter = new RecordingAuditWriter();
            var queue = new InsightChangeQueue();
            var handler = DismissHandler(
                store,
                auditWriter,
                queue,
                new TenantAccountAccess(false, "1", false));

            var result = await handler.Handle(new DismissInsightCommand(CardId), CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Empty(auditWriter.Entries);
            Assert.Empty(queue.Drain());
            Assert.True(store.LastDismissIsOwner);
        }

        [Fact]
        public async Task DismissHandler_MissingCard_ReturnsUniformNotFound()
        {
            var store = new FakeStore { Dismissal = new AiInsightDismissal(false, false, null, string.Empty) };
            var handler = DismissHandler(
                store,
                new RecordingAuditWriter(),
                new InsightChangeQueue(),
                new TenantAccountAccess(true, "1", true) { BranchId = BranchA });

            var result = await handler.Handle(new DismissInsightCommand(CardId), CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(InsightsErrors.NotFoundCode, result.Error!.Code);
        }

        [Fact]
        public async Task TransactionBehavior_PublishesInsightChangesOnlyAfterCommit()
        {
            var steps = new List<string>();
            var queue = new InsightChangeQueue();
            queue.Enqueue(new InsightCardsChange(
                "run-7",
                [new AiInsightChangedCard(CardId, BranchA)],
                Now));
            var publisher = new RecordingPublisher(steps);
            using var provider = new ServiceCollection()
                .AddSingleton<ITenantUnitOfWork>(new StepsUnitOfWork(steps))
                .AddSingleton<CafeHub.Application.Insights.Contracts.IInsightChangeQueue>(queue)
                .AddSingleton<CafeHub.Application.Insights.Contracts.IInsightChangePublisher>(publisher)
                .BuildServiceProvider();
            var behavior = new TenantTransactionBehavior<TestInsightCommand, Result>(provider);

            var result = await behavior.Handle(
                new TestInsightCommand(),
                _ => Task.FromResult(Result.Success()),
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(["begin", "commit", "publish"], steps);
            Assert.Equal("run-7", Assert.Single(publisher.Changes).RunId);
        }

        [Fact]
        public async Task TransactionBehavior_ClearsInsightChangesOnFailureAndRollback()
        {
            var steps = new List<string>();
            var queue = new InsightChangeQueue();
            queue.Enqueue(new InsightCardsChange(
                "run-7",
                [new AiInsightChangedCard(CardId, BranchA)],
                Now));
            var publisher = new RecordingPublisher(steps);
            using var provider = new ServiceCollection()
                .AddSingleton<ITenantUnitOfWork>(new StepsUnitOfWork(steps))
                .AddSingleton<CafeHub.Application.Insights.Contracts.IInsightChangeQueue>(queue)
                .AddSingleton<CafeHub.Application.Insights.Contracts.IInsightChangePublisher>(publisher)
                .BuildServiceProvider();
            var behavior = new TenantTransactionBehavior<TestInsightCommand, Result>(provider);

            var result = await behavior.Handle(
                new TestInsightCommand(),
                _ => Task.FromResult(Result.Failure(InsightsErrors.NotFound())),
                CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(["begin", "rollback"], steps);
            Assert.Empty(publisher.Changes);
            Assert.Empty(queue.Drain());
        }

        [Fact]
        public async Task Publisher_SendsAllIdsToOwnerAndBranchIdsToTheBranchGroup()
        {
            var hub = new FakeHubContext();
            var accessor = new StubTenantContextAccessor(TenantContext.Create(TenantId, "secret", true, "cafe"));
            var publisher = new SignalRInsightChangePublisher(hub, accessor);
            var change = new InsightCardsChange(
                "run-7",
                [
                    new AiInsightChangedCard(CardId, BranchA),
                    new AiInsightChangedCard(Guid.Parse("77777777-7777-7777-7777-777777777777"), null),
                ],
                Now);

            await publisher.PublishAsync(change, CancellationToken.None);

            Assert.Equal(2, hub.Sent.Count);
            Assert.Equal($"tenant:{TenantId:D}:insights:all", InsightsHubGroups.Owner(TenantId));
            var ownerCall = Assert.Single(hub.Sent, call => call.Group == InsightsHubGroups.Owner(TenantId));
            var ownerPayload = Assert.IsType<InsightCardsChangedEvent>(Assert.Single(ownerCall.Args!));
            Assert.Equal("run-7", ownerPayload.RunId);
            Assert.Equal(2, ownerPayload.CardIds.Count);
            Assert.Equal(Now, ownerPayload.ChangedAt);
            var branchCall = Assert.Single(hub.Sent, call => call.Group == InsightsHubGroups.Branch(TenantId, BranchA));
            var branchPayload = Assert.IsType<InsightCardsChangedEvent>(Assert.Single(branchCall.Args!));
            Assert.Equal([CardId], branchPayload.CardIds);
        }

        [Fact]
        public void Groups_MapOwnerStaffAndMissingBranch()
        {
            var owner = new TenantAccountAccess(false, "1", false);
            var staff = new TenantAccountAccess(true, "1", true) { BranchId = BranchA };
            var staffWithoutBranch = new TenantAccountAccess(true, "1", false);

            Assert.Equal([InsightsHubGroups.Owner(TenantId)], InsightsHubGroups.ForConnection(TenantId, owner, null));
            Assert.Equal(
                [InsightsHubGroups.Branch(TenantId, BranchA)],
                InsightsHubGroups.ForConnection(TenantId, staff, BranchA));
            Assert.Empty(InsightsHubGroups.ForConnection(TenantId, staffWithoutBranch, null));
        }

        [Fact]
        public void AuditSnapshot_AllowsOnlyCountsKeysAndIdsForInsightTargets()
        {
            var runFields = CafeHub.Infrastructure.Audit.TenantAuditSnapshotSerializer.Create(
                "ai_insight_runs",
                TenantAuditChanges.Create(
                [
                    new TenantAuditChanges.FieldChange("RunId", null, "run-1", BeforePresent: false),
                    new TenantAuditChanges.FieldChange("ServiceKeyId", null, KeyId.ToString("D"), BeforePresent: false),
                    new TenantAuditChanges.FieldChange("CardIds", null, CardId.ToString("D"), BeforePresent: false),
                    new TenantAuditChanges.FieldChange("Title", null, "secret title", BeforePresent: false),
                ]));
            var cardFields = CafeHub.Infrastructure.Audit.TenantAuditSnapshotSerializer.Create(
                "ai_insight_cards",
                TenantAuditChanges.Create(
                [
                    new TenantAuditChanges.FieldChange("CardKey", null, "card-a", BeforePresent: false),
                    new TenantAuditChanges.FieldChange("Status", null, "Dismissed", BeforePresent: false),
                ]));

            Assert.True(runFields.IsSuccess);
            Assert.Contains("RunId", runFields.Value.AfterState, StringComparison.Ordinal);
            Assert.Contains(KeyId.ToString("D"), runFields.Value.AfterState, StringComparison.Ordinal);
            Assert.Contains(CardId.ToString("D"), runFields.Value.AfterState, StringComparison.Ordinal);
            Assert.DoesNotContain("secret title", runFields.Value.AfterState, StringComparison.Ordinal);
            Assert.True(cardFields.IsSuccess);
            Assert.Contains("CardKey", cardFields.Value.AfterState, StringComparison.Ordinal);
            Assert.Contains("Dismissed", cardFields.Value.AfterState, StringComparison.Ordinal);
        }

        [Fact]
        public void Controller_UsesTheExistingAiKeyFilterAndRoutes()
        {
            var type = typeof(TenantAiInsightsController);
            Assert.Equal("t/{slug}/api/v1/ai/insights", type.GetCustomAttributes(typeof(RouteAttribute), false)
                .Cast<RouteAttribute>().Single().Template);
            Assert.NotNull(type.GetCustomAttributes(typeof(AllowAnonymousAttribute), false).SingleOrDefault());
            Assert.NotNull(type.GetCustomAttributes(typeof(ServiceFilterAttribute), false)
                .Cast<ServiceFilterAttribute>()
                .SingleOrDefault(attribute => attribute.ServiceType == typeof(AiServiceKeyAuthorizationFilter)));
            var method = type.GetMethod(nameof(TenantAiInsightsController.Ingest))!;
            Assert.NotNull(method.GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(method.GetCustomAttribute<Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute>());
            Assert.NotNull(method.GetCustomAttribute<CafeHub.WebApi.Filters.MaximumRequestBytesAttribute>());
        }

        [Fact]
        public void DismissAction_RequiresInsightsView()
        {
            var action = typeof(TenantInsightsController).GetMethod(nameof(TenantInsightsController.Dismiss))!;

            Assert.Equal("{id:guid}/dismiss", action.GetCustomAttribute<HttpPostAttribute>()!.Template);
            var authorize = Assert.IsType<TenantAuthorizeAttribute>(
                action.GetCustomAttribute<TenantAuthorizeAttribute>());
            Assert.Equal(TenantPermissions.InsightsView, authorize.Policy);
            Assert.Null(action.GetCustomAttribute<AllowAnonymousAttribute>());
        }

        private static IngestAiInsightsCommandValidator Validator() => new(new FixedTimeProvider(Now));

        private static IngestAiInsightsCommand Command(params AiInsightCardInput[] cards) =>
            new() { RunId = "run-1", Cards = cards, ServiceKeyId = KeyId };

        private static AiInsightCardInput ValidCard() => new()
        {
            CardKey = "card-a",
            BranchId = BranchA,
            Title = "Stored title",
            Observation = "Stored observation",
            WhyItMatters = "Stored why",
            SuggestedAction = "Stored action",
            Evidence = [new AiInsightEvidenceInput { Key = "salesCollectedGap", Value = 40m }],
            EvidenceStrength = "High",
            Severity = "High",
            Link = "dashboard",
        };

        private static AiInsightIngestOutcome Outcome(int received, int created) =>
            new(
                RunEntityId,
                "run-1",
                received,
                created,
                0,
                0,
                0,
                [new AiInsightChangedCard(CardId, BranchA)],
                IsReplay: false);

        private static IngestAiInsightsCommandHandler Handler(
            FakeStore store,
            ITenantAuditWriter auditWriter,
            CafeHub.Application.Insights.Contracts.IInsightChangeQueue queue) =>
            new(store, auditWriter, queue, new FixedTimeProvider(Now));

        private static DismissInsightCommandHandler DismissHandler(
            FakeStore store,
            ITenantAuditWriter auditWriter,
            CafeHub.Application.Insights.Contracts.IInsightChangeQueue queue,
            TenantAccountAccess access) =>
            new(
                store,
                auditWriter,
                queue,
                new FakeCurrentUser(access),
                new FixedTimeProvider(Now));

        private sealed record TestInsightCommand : ICommand, ITenantTransactionalCommand;

        private sealed class FakeStore : IAiInsightStore
        {
            public IReadOnlyList<Guid> BranchIds { get; init; } = [BranchA];

            public AiInsightIngestOutcome Outcome { get; init; } = Outcome(0, 0);

            public AiInsightDismissal Dismissal { get; init; } = new(false, false, null, string.Empty);

            public AiInsightIngestData? LastData { get; private set; }

            public Guid? LastDismissScope { get; private set; }

            public bool LastDismissIsOwner { get; private set; }

            public Guid LastDismissUserId { get; private set; }

            public Task<IReadOnlyList<Guid>> ListBranchIdsAsync(CancellationToken cancellationToken) =>
                Task.FromResult(BranchIds);

            public Task<AiInsightIngestOutcome> IngestAsync(
                AiInsightIngestData data,
                DateTimeOffset now,
                CancellationToken cancellationToken)
            {
                LastData = data;
                return Task.FromResult(Outcome);
            }

            public Task<IReadOnlyList<StoredAiInsightCard>> ListActiveAsync(
                Guid? scopeBranchId,
                bool isOwner,
                DateTimeOffset now,
                CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<StoredAiInsightCard>>([]);

            public Task<AiInsightDismissal> DismissAsync(
                Guid id,
                Guid? scopeBranchId,
                bool isOwner,
                Guid userId,
                DateTimeOffset now,
                CancellationToken cancellationToken)
            {
                LastDismissScope = scopeBranchId;
                LastDismissIsOwner = isOwner;
                LastDismissUserId = userId;
                return Task.FromResult(Dismissal);
            }
        }

        private sealed class RecordingAuditWriter : ITenantAuditWriter
        {
            public List<TenantAuditEntry> Entries { get; } = [];

            public Task<Result> WriteAsync(TenantAuditEntry entry, CancellationToken cancellationToken)
            {
                Entries.Add(entry);
                return Task.FromResult(Result.Success());
            }
        }

        private sealed class StepsUnitOfWork(List<string> steps) : ITenantUnitOfWork
        {
            public bool HasActiveTransaction => false;

            public Task BeginTransactionAsync(CancellationToken cancellationToken)
            {
                steps.Add("begin");
                return Task.CompletedTask;
            }

            public Task CommitTransactionAsync(CancellationToken cancellationToken)
            {
                steps.Add("commit");
                return Task.CompletedTask;
            }

            public Task RollbackTransactionAsync(CancellationToken cancellationToken)
            {
                steps.Add("rollback");
                return Task.CompletedTask;
            }
        }

        private sealed class RecordingPublisher(List<string>? steps = null) : IInsightChangePublisher
        {
            public List<InsightCardsChange> Changes { get; } = [];

            public Task PublishAsync(InsightCardsChange change, CancellationToken cancellationToken)
            {
                steps?.Add("publish");
                Changes.Add(change);
                return Task.CompletedTask;
            }
        }

        private sealed class FakeCurrentUser(TenantAccountAccess access) : ICurrentTenantUser
        {
            public bool IsAuthenticated => true;

            public Guid? UserId => AiInsightIngestionTests.UserId;

            public Guid? TenantId => AiInsightIngestionTests.TenantId;

            public IReadOnlyCollection<string> Roles => ["Owner"];

            public Guid? BranchId => access.BranchId;

            public TenantAccountAccess? AccountAccess => access;
        }

        private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
        {
            public override DateTimeOffset GetUtcNow() => now;
        }

        private sealed class StubTenantContextAccessor(TenantContext context) : ITenantContextAccessor
        {
            public TenantContext GetRequired() => context;
        }

        private sealed class FakeHubContext : IHubContext<InsightsHub>
        {
            public List<SentCall> Sent { get; } = [];

            public IHubClients Clients => new FakeHubClients(this);

            public IGroupManager Groups => throw new NotSupportedException();

            private sealed class FakeHubClients(FakeHubContext owner) : IHubClients
            {
                public IClientProxy All => Proxy("all");

                public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => Proxy("all-except");

                public IClientProxy Client(string connectionId) => Proxy("client");

                public IClientProxy Clients(IReadOnlyList<string> connectionIds) => Proxy("clients");

                public IClientProxy Group(string groupName) => Proxy("group", groupName);

                public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) =>
                    Proxy("group-except", groupName);

                public IClientProxy Groups(IReadOnlyList<string> groupNames) => Proxy("groups");

                public IClientProxy User(string userId) => Proxy("user");

                public IClientProxy Users(IReadOnlyList<string> userIds) => Proxy("users");

                private FakeClientProxy Proxy(string kind, string? group = null) =>
                    new FakeClientProxy(owner, group);
            }

            private sealed class FakeClientProxy(FakeHubContext owner, string? group) : IClientProxy
            {
                public Task SendCoreAsync(string method, object?[]? args, CancellationToken cancellationToken = default)
                {
                    owner.Sent.Add(new SentCall(method, group, args));
                    return Task.CompletedTask;
                }
            }
        }

        private sealed record SentCall(string Method, string? Group, object?[]? Args);
    }
}
