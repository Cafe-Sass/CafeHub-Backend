using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CafeHub.Application.Identity;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using CafeHub.Infrastructure.Persistence.Tenant;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.IntegrationTests
{
    [Collection(IntegrationTestCollection.Name)]
    public sealed class AiInsightIngestionApiTests(CafeHubAppFixture fixture)
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            Converters = { new JsonStringEnumConverter() },
        };

        private static readonly DateOnly From = new(2026, 11, 1);
        private static readonly DateOnly To = new(2026, 12, 1);

        [Fact]
        public async Task IngestUpsertsReadsMapsAndIsolatesTenantsAndBranches()
        {
            var tenant = fixture.Tenants[0];
            var otherTenant = fixture.Tenants[1];
            var label = NewLabel();
            var otherLabel = NewLabel();
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);
            using var otherFlow = await CriticalFlowScenario.CreateAsync(fixture, otherTenant, otherLabel);
            try
            {
                using var otherBranchResponse = await flow.PostAsync(
                    "/branches",
                    new
                    {
                        name = $"Insight Branch B {label}",
                        address = "Other Street",
                        contactPhone = "01000000002",
                        openingHoursSummary = "Daily",
                    });
                var otherBranch = await ReadAsync<CriticalFlowScenario.BranchDto>(
                    otherBranchResponse,
                    HttpStatusCode.Created);
                using var admin = await CreateAdminClientAsync();
                var key = await IssueKeyAsync(admin, tenant.TenantId, $"Ingest {label}");
                var otherKey = await IssueKeyAsync(admin, otherTenant.TenantId, $"Ingest {otherLabel}");
                using var aiClient = fixture.CreateClient();
                var validUntil = DateTimeOffset.UtcNow.AddHours(6);
                var cards = new[]
                {
                    Card(
                        $"{label}-a",
                        flow.BranchId,
                        "  Rejected orders increased  ",
                        "  Twelve orders were rejected.  ",
                        [new EvidenceBody("rejected", 12m), new EvidenceBody("previous", 4m)],
                        "  Slow response loses guests.  ",
                        "  Check rejected orders.  ",
                        "high",
                        "Critical",
                        "orders?status=Rejected"),
                    Card(
                        $"{label}-wide",
                        null,
                        "Tenant wide card",
                        "Tenant observation",
                        [new EvidenceBody("orders", 3m)],
                        "Tenant why",
                        "Tenant action",
                        "Medium",
                        "High",
                        "dashboard"),
                    Card(
                        $"{label}-b",
                        otherBranch.Id,
                        "Other branch card",
                        "Other branch observation",
                        [new EvidenceBody("stock", 1.5m)],
                        "Other why",
                        "Other action",
                        "Low",
                        "Low",
                        "inventory/stock"),
                };

                using var ingestResponse = await SendIngestAsync(
                    aiClient,
                    tenant.Slug,
                    new IngestBody($"{label}-run1", validUntil, cards),
                    key.Key);
                var ingest = await ReadAsync<IngestDto>(ingestResponse, HttpStatusCode.OK);
                Assert.Equal(new IngestDto($"{label}-run1", 3, 3, 0, 0, 0), ingest);

                using var ownerAllResponse = await flow.GetAsync(InsightsPath(null));
                var ownerAll = await ReadAsync<InsightsDto>(ownerAllResponse, HttpStatusCode.OK);
                Assert.Equal("ai", ownerAll.Source);
                Assert.Equal(3, ownerAll.Cards.Count);
                var cardA = Assert.Single(ownerAll.Cards, card => card.CardKey == $"{label}-a");
                Assert.Equal("Rejected orders increased", cardA.Title);
                Assert.Equal("Twelve orders were rejected.", cardA.Observation);
                Assert.Equal("Slow response loses guests.", cardA.WhyItMatters);
                Assert.Equal("Check rejected orders.", cardA.SuggestedAction);
                Assert.Equal("Check rejected orders.", cardA.Recommendation);
                Assert.Equal("High", cardA.EvidenceStrength);
                Assert.Equal("Critical", cardA.Severity);
                Assert.Equal(0.9, cardA.Confidence);
                Assert.Equal("orders?status=Rejected", cardA.Link);
                Assert.Equal(flow.BranchId, cardA.BranchId);
                Assert.NotNull(cardA.ValidUntil);
                Assert.InRange(
                    (cardA.ValidUntil!.Value - validUntil).Duration(),
                    TimeSpan.Zero,
                    TimeSpan.FromMilliseconds(1));
                Assert.Equal("Open", cardA.Status);
                Assert.NotEqual(Guid.Empty, cardA.Id);
                Assert.Equal(2, cardA.Evidence.Count);
                Assert.Contains(cardA.Evidence, item => item.Key == "rejected" && item.Value == 12m);
                var cardWide = Assert.Single(ownerAll.Cards, card => card.CardKey == $"{label}-wide");
                Assert.Equal(0.7, cardWide.Confidence);
                Assert.Null(cardWide.BranchId);
                var cardB = Assert.Single(ownerAll.Cards, card => card.CardKey == $"{label}-b");
                Assert.Equal(0.4, cardB.Confidence);

                using var ownerBranchResponse = await flow.GetAsync(InsightsPath(flow.BranchId));
                var ownerBranch = await ReadAsync<InsightsDto>(ownerBranchResponse, HttpStatusCode.OK);
                Assert.Equal("ai", ownerBranch.Source);
                Assert.Equal(2, ownerBranch.Cards.Count);
                Assert.Contains(ownerBranch.Cards, card => card.CardKey == $"{label}-a");
                Assert.Contains(ownerBranch.Cards, card => card.CardKey == $"{label}-wide");
                Assert.DoesNotContain(ownerBranch.Cards, card => card.CardKey == $"{label}-b");

                using var staffA = await CreateStaffClientAsync(flow, tenant.Slug, flow.BranchId, "Insight Staff A");
                using var staffB = await CreateStaffClientAsync(flow, tenant.Slug, otherBranch.Id, "Insight Staff B");
                using var staffAResponse = await GetAsync(staffA.Client, tenant.Slug, InsightsPath(null));
                var staffACards = await ReadAsync<InsightsDto>(staffAResponse, HttpStatusCode.OK);
                Assert.Equal("ai", staffACards.Source);
                var onlyStaffACard = Assert.Single(staffACards.Cards);
                Assert.Equal($"{label}-a", onlyStaffACard.CardKey);
                using var staffBResponse = await GetAsync(staffB.Client, tenant.Slug, InsightsPath(null));
                var staffBCards = await ReadAsync<InsightsDto>(staffBResponse, HttpStatusCode.OK);
                var onlyStaffBCard = Assert.Single(staffBCards.Cards);
                Assert.Equal($"{label}-b", onlyStaffBCard.CardKey);

                using var otherIngestResponse = await SendIngestAsync(
                    aiClient,
                    otherTenant.Slug,
                    new IngestBody(
                        $"{otherLabel}-run1",
                        validUntil,
                        [Card(
                            $"{label}-a",
                            null,
                            "Other cafe title",
                            "Other cafe observation",
                            [new EvidenceBody("orders", 1m)],
                            "Other cafe why",
                            "Other cafe action",
                            "High",
                            "High",
                            "dashboard")]),
                    otherKey.Key);
                await ReadAsync<IngestDto>(otherIngestResponse, HttpStatusCode.OK);
                using var otherOwner = await CriticalFlowScenario.LoginAsync(fixture, otherTenant);
                using var otherInsightsResponse = await GetAsync(otherOwner, otherTenant.Slug, InsightsPath(null));
                var otherInsights = await ReadAsync<InsightsDto>(otherInsightsResponse, HttpStatusCode.OK);
                Assert.Equal("ai", otherInsights.Source);
                var otherCard = Assert.Single(otherInsights.Cards);
                Assert.Equal("Other cafe title", otherCard.Title);
                Assert.Equal($"{label}-a", otherCard.CardKey);

                using var crossTenantResponse = await SendIngestAsync(
                    aiClient,
                    otherTenant.Slug,
                    new IngestBody($"{otherLabel}-run-cross", validUntil, cards),
                    key.Key);
                Assert.Equal(HttpStatusCode.Unauthorized, crossTenantResponse.StatusCode);

                using var ownerAfterOtherResponse = await flow.GetAsync(InsightsPath(null));
                var ownerAfterOther = await ReadAsync<InsightsDto>(ownerAfterOtherResponse, HttpStatusCode.OK);
                Assert.Equal("Rejected orders increased",
                    Assert.Single(ownerAfterOther.Cards, card => card.CardKey == $"{label}-a").Title);

                var audits = await ReadTenantAuditsAsync(tenant.Slug, "ai.insights.ingested");
                var audit = Assert.Single(audits, record =>
                    record.AfterState is not null && record.AfterState.Contains($"{label}-run1", StringComparison.Ordinal));
                Assert.Equal(TenantAuditRecordKind.System, audit.ActorKind);
                Assert.Null(audit.ActorUserId);
                var auditText = string.Join('|', audits.Select(record => record.AfterState));
                Assert.Contains(key.Id.ToString("D"), auditText, StringComparison.Ordinal);
                Assert.Contains(cardA.Id!.Value.ToString("D"), auditText, StringComparison.Ordinal);
                Assert.DoesNotContain("Rejected orders increased", auditText, StringComparison.Ordinal);
                Assert.DoesNotContain("Twelve orders were rejected", auditText, StringComparison.Ordinal);
                Assert.DoesNotContain("Slow response loses guests", auditText, StringComparison.Ordinal);
                Assert.DoesNotContain("Check rejected orders", auditText, StringComparison.Ordinal);
            }
            finally
            {
                await CleanupAsync(tenant.Slug, label);
                await CleanupAsync(otherTenant.Slug, otherLabel);
            }
        }

        [Fact]
        public async Task StaffAndOwnerScopesDismissAndRepeatedRunSkipsDismissed()
        {
            var tenant = fixture.Tenants[0];
            var label = NewLabel();
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);
            try
            {
                using var otherBranchResponse = await flow.PostAsync(
                    "/branches",
                    new
                    {
                        name = $"Dismiss Branch B {label}",
                        address = "Other Street",
                        contactPhone = "01000000002",
                        openingHoursSummary = "Daily",
                    });
                var otherBranch = await ReadAsync<CriticalFlowScenario.BranchDto>(
                    otherBranchResponse,
                    HttpStatusCode.Created);
                using var admin = await CreateAdminClientAsync();
                var key = await IssueKeyAsync(admin, tenant.TenantId, $"Dismiss {label}");
                using var aiClient = fixture.CreateClient();
                var cards = new[]
                {
                    Card($"{label}-a", flow.BranchId, "Branch A", "Obs A", [new("orders", 1m)], "Why A", "Act A", "High", "High", "dashboard"),
                    Card($"{label}-b", otherBranch.Id, "Branch B", "Obs B", [new("orders", 2m)], "Why B", "Act B", "Medium", "Medium", "dashboard"),
                    Card($"{label}-wide", null, "Wide", "Obs W", [new("orders", 3m)], "Why W", "Act W", "Low", "Low", "dashboard"),
                };
                using var ingestResponse = await SendIngestAsync(
                    aiClient,
                    tenant.Slug,
                    new IngestBody($"{label}-run1", DateTimeOffset.UtcNow.AddHours(6), cards),
                    key.Key);
                await ReadAsync<IngestDto>(ingestResponse, HttpStatusCode.OK);

                using var ownerResponse = await flow.GetAsync(InsightsPath(null));
                var ownerInsights = await ReadAsync<InsightsDto>(ownerResponse, HttpStatusCode.OK);
                var cardA = Assert.Single(ownerInsights.Cards, card => card.CardKey == $"{label}-a");
                var cardB = Assert.Single(ownerInsights.Cards, card => card.CardKey == $"{label}-b");
                var cardWide = Assert.Single(ownerInsights.Cards, card => card.CardKey == $"{label}-wide");

                using var staffA = await CreateStaffClientAsync(flow, tenant.Slug, flow.BranchId, "Dismiss Staff A");
                using var staffB = await CreateStaffClientAsync(flow, tenant.Slug, otherBranch.Id, "Dismiss Staff B");
                using var foreignBranchDismiss = await PostAsync(staffA.Client, tenant.Slug, $"/insights/{cardB.Id}/dismiss");
                Assert.Equal(HttpStatusCode.NotFound, foreignBranchDismiss.StatusCode);
                using var wideDismissByStaff = await PostAsync(staffA.Client, tenant.Slug, $"/insights/{cardWide.Id}/dismiss");
                Assert.Equal(HttpStatusCode.NotFound, wideDismissByStaff.StatusCode);

                using var firstStaffDismiss = await PostAsync(staffB.Client, tenant.Slug, $"/insights/{cardB.Id}/dismiss");
                var dismissed = await ReadAsync<DismissDto>(firstStaffDismiss, HttpStatusCode.OK);
                Assert.Equal(new DismissDto(cardB.Id!.Value, "Dismissed"), dismissed);
                using var repeatStaffDismiss = await PostAsync(staffB.Client, tenant.Slug, $"/insights/{cardB.Id}/dismiss");
                await ReadAsync<DismissDto>(repeatStaffDismiss, HttpStatusCode.OK);

                using var ownerDismissWide = await flow.PostAsync($"/insights/{cardWide.Id}/dismiss", body: null);
                await ReadAsync<DismissDto>(ownerDismissWide, HttpStatusCode.OK);
                using var ownerDismissA = await flow.PostAsync($"/insights/{cardA.Id}/dismiss", body: null);
                await ReadAsync<DismissDto>(ownerDismissA, HttpStatusCode.OK);
                using var ownerDismissARepeat = await flow.PostAsync($"/insights/{cardA.Id}/dismiss", body: null);
                await ReadAsync<DismissDto>(ownerDismissARepeat, HttpStatusCode.OK);

                using var hiddenResponse = await flow.GetAsync(InsightsPath(null));
                var hidden = await ReadAsync<InsightsDto>(hiddenResponse, HttpStatusCode.OK);
                Assert.Equal("rules", hidden.Source);
                Assert.DoesNotContain(hidden.Cards, card => card.CardKey is not null);

                using var resendResponse = await SendIngestAsync(
                    aiClient,
                    tenant.Slug,
                    new IngestBody($"{label}-run2", DateTimeOffset.UtcNow.AddHours(6), cards),
                    key.Key);
                var resend = await ReadAsync<IngestDto>(resendResponse, HttpStatusCode.OK);
                Assert.Equal(new IngestDto($"{label}-run2", 3, 0, 0, 3, 0), resend);
                using var stillHiddenResponse = await flow.GetAsync(InsightsPath(null));
                var stillHidden = await ReadAsync<InsightsDto>(stillHiddenResponse, HttpStatusCode.OK);
                Assert.Equal("rules", stillHidden.Source);

                var audits = await ReadTenantAuditsAsync(tenant.Slug, "ai.insight.dismissed");
                var dismissAudits = audits
                    .Where(record => record.AfterState is not null
                        && record.AfterState.Contains(label, StringComparison.Ordinal))
                    .ToArray();
                Assert.Equal(3, dismissAudits.Length);
                var staffAudit = Assert.Single(dismissAudits, record => record.SubjectId == cardB.Id);
                Assert.Equal(TenantAuditRecordKind.User, staffAudit.ActorKind);
                Assert.Equal(staffB.Id, staffAudit.ActorUserId);
                var auditText = string.Join('|', dismissAudits.Select(record => record.AfterState));
                Assert.DoesNotContain("Branch B", auditText, StringComparison.Ordinal);
                Assert.DoesNotContain("Obs B", auditText, StringComparison.Ordinal);
            }
            finally
            {
                await CleanupAsync(tenant.Slug, label);
            }
        }

        [Fact]
        public async Task RepeatedConcurrentAndEmptyRunsProduceOneRunAndNoPartialWrites()
        {
            var tenant = fixture.Tenants[0];
            var label = NewLabel();
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);
            try
            {
                using var admin = await CreateAdminClientAsync();
                var key = await IssueKeyAsync(admin, tenant.TenantId, $"Runs {label}");
                using var aiClient = fixture.CreateClient();
                var card = Card(
                    $"{label}-a",
                    flow.BranchId,
                    "First title",
                    "Obs",
                    [new("orders", 1m)],
                    "Why",
                    "Act",
                    "High",
                    "High",
                    "dashboard");

                using var firstResponse = await SendIngestAsync(
                    aiClient,
                    tenant.Slug,
                    new IngestBody($"{label}-run1", DateTimeOffset.UtcNow.AddHours(6), [card]),
                    key.Key);
                await ReadAsync<IngestDto>(firstResponse, HttpStatusCode.OK);

                using var duplicateResponse = await SendIngestAsync(
                    aiClient,
                    tenant.Slug,
                    new IngestBody(
                        $"{label}-run1",
                        DateTimeOffset.UtcNow.AddHours(6),
                        [card with { Title = "Changed title" }]),
                    key.Key);
                var duplicate = await ReadAsync<IngestDto>(duplicateResponse, HttpStatusCode.OK);
                Assert.Equal(new IngestDto($"{label}-run1", 1, 1, 0, 0, 0), duplicate);
                using (var scope = fixture.Services.CreateScope())
                {
                    var db = await CreateTenantDbContextAsync(scope.ServiceProvider, tenant.Slug);
                    var stored = await db.AiInsightCards.AsNoTracking()
                        .SingleAsync(item => item.CardKey == $"{label}-a");
                    Assert.Equal("First title", stored.Title);
                    Assert.Equal(1, await db.AiInsightRuns.CountAsync(run => run.RunId == $"{label}-run1"));
                    var ingestAudits = await db.TenantAuditRecords
                        .Where(record => record.ActionCode == "ai.insights.ingested")
                        .ToListAsync();
                    Assert.Equal(
                        1,
                        ingestAudits.Count(record => record.AfterState?.Contains($"{label}-run1") == true));
                }

                var concurrentCard = card with
                {
                    CardKey = $"{label}-b",
                    Title = "Concurrent title",
                };
                var concurrentResponses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
                    SendIngestAsync(
                        aiClient,
                        tenant.Slug,
                        new IngestBody($"{label}-run2", DateTimeOffset.UtcNow.AddHours(6), [concurrentCard]),
                        key.Key)));
                try
                {
                    foreach (var response in concurrentResponses)
                    {
                        var result = await ReadAsync<IngestDto>(response, HttpStatusCode.OK);
                        Assert.Equal(new IngestDto($"{label}-run2", 1, 1, 0, 0, 0), result);
                    }
                }
                finally
                {
                    foreach (var response in concurrentResponses)
                    {
                        response.Dispose();
                    }
                }

                using var emptyResponse = await SendIngestAsync(
                    aiClient,
                    tenant.Slug,
                    new IngestBody($"{label}-run3", null, []),
                    key.Key);
                var empty = await ReadAsync<IngestDto>(emptyResponse, HttpStatusCode.OK);
                Assert.Equal(new IngestDto($"{label}-run3", 0, 0, 0, 0, 0), empty);

                using (var scope = fixture.Services.CreateScope())
                {
                    var db = await CreateTenantDbContextAsync(scope.ServiceProvider, tenant.Slug);
                    Assert.Equal(1, await db.AiInsightRuns.CountAsync(run => run.RunId == $"{label}-run2"));
                    Assert.Equal(1, await db.AiInsightCards.CountAsync(item => item.CardKey == $"{label}-b"));
                    Assert.Equal(1, await db.AiInsightRuns.CountAsync(run => run.RunId == $"{label}-run3"));
                    Assert.Equal(2, await db.AiInsightCards.CountAsync(item => item.CardKey.StartsWith(label)));
                }

                using var activeResponse = await flow.GetAsync(InsightsPath(flow.BranchId));
                var active = await ReadAsync<InsightsDto>(activeResponse, HttpStatusCode.OK);
                Assert.Equal("ai", active.Source);
                Assert.Equal(2, active.Cards.Count);
                Assert.Contains(active.Cards, item => item.CardKey == $"{label}-a");
                Assert.Contains(active.Cards, item => item.CardKey == $"{label}-b");
            }
            finally
            {
                await CleanupAsync(tenant.Slug, label);
            }
        }

        [Fact]
        public async Task ExpiredCardsAreHiddenAndReactivatedOnTheSameRow()
        {
            var tenant = fixture.Tenants[0];
            var label = NewLabel();
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);
            try
            {
                using var admin = await CreateAdminClientAsync();
                var key = await IssueKeyAsync(admin, tenant.TenantId, $"Expiry {label}");
                using var aiClient = fixture.CreateClient();
                var card = Card(
                    $"{label}-a",
                    flow.BranchId,
                    "First title",
                    "Obs",
                    [new("orders", 1m)],
                    "Why",
                    "Act",
                    "High",
                    "High",
                    "dashboard");
                using var firstResponse = await SendIngestAsync(
                    aiClient,
                    tenant.Slug,
                    new IngestBody($"{label}-run1", DateTimeOffset.UtcNow.AddHours(6), [card]),
                    key.Key);
                await ReadAsync<IngestDto>(firstResponse, HttpStatusCode.OK);
                Guid cardId;
                using (var scope = fixture.Services.CreateScope())
                {
                    var db = await CreateTenantDbContextAsync(scope.ServiceProvider, tenant.Slug);
                    cardId = (await db.AiInsightCards.AsNoTracking()
                        .SingleAsync(item => item.CardKey == $"{label}-a")).Id;
                    await db.AiInsightCards
                        .Where(item => item.Id == cardId)
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(item => item.ValidUntil, DateTimeOffset.UtcNow.AddMinutes(-1)));
                }

                using var expiredResponse = await flow.GetAsync(InsightsPath(flow.BranchId));
                var expired = await ReadAsync<InsightsDto>(expiredResponse, HttpStatusCode.OK);
                Assert.Equal("rules", expired.Source);
                Assert.DoesNotContain(expired.Cards, item => item.CardKey is not null);

                using var reactivateResponse = await SendIngestAsync(
                    aiClient,
                    tenant.Slug,
                    new IngestBody(
                        $"{label}-run2",
                        DateTimeOffset.UtcNow.AddHours(1),
                        [card with { Title = "Second title" }]),
                    key.Key);
                var reactivated = await ReadAsync<IngestDto>(reactivateResponse, HttpStatusCode.OK);
                Assert.Equal(new IngestDto($"{label}-run2", 1, 0, 0, 0, 1), reactivated);
                using (var scope = fixture.Services.CreateScope())
                {
                    var db = await CreateTenantDbContextAsync(scope.ServiceProvider, tenant.Slug);
                    var stored = await db.AiInsightCards.AsNoTracking()
                        .SingleAsync(item => item.CardKey == $"{label}-a");
                    Assert.Equal(cardId, stored.Id);
                    Assert.Equal("Second title", stored.Title);
                    Assert.Equal("Open", stored.Status.ToString());
                    Assert.Equal($"{label}-run2", stored.LastRunId);
                    await db.AiInsightCards
                        .Where(item => item.Id == cardId)
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(item => item.Status, AiInsightCardStatus.Expired)
                            .SetProperty(item => item.ValidUntil, DateTimeOffset.UtcNow.AddHours(6)));
                }

                using var hiddenExpiredStatusResponse = await flow.GetAsync(InsightsPath(flow.BranchId));
                var hiddenExpiredStatus = await ReadAsync<InsightsDto>(hiddenExpiredStatusResponse, HttpStatusCode.OK);
                Assert.Equal("rules", hiddenExpiredStatus.Source);

                using var reactivateStatusResponse = await SendIngestAsync(
                    aiClient,
                    tenant.Slug,
                    new IngestBody(
                        $"{label}-run3",
                        DateTimeOffset.UtcNow.AddHours(1),
                        [card with { Title = "Third title" }]),
                    key.Key);
                var reactivatedStatus = await ReadAsync<IngestDto>(reactivateStatusResponse, HttpStatusCode.OK);
                Assert.Equal(new IngestDto($"{label}-run3", 1, 0, 0, 0, 1), reactivatedStatus);
                using (var scope = fixture.Services.CreateScope())
                {
                    var db = await CreateTenantDbContextAsync(scope.ServiceProvider, tenant.Slug);
                    var stored = await db.AiInsightCards.AsNoTracking()
                        .SingleAsync(item => item.CardKey == $"{label}-a");
                    Assert.Equal(cardId, stored.Id);
                    Assert.Equal("Third title", stored.Title);
                    Assert.Equal("Open", stored.Status.ToString());
                    Assert.Equal(1, await db.AiInsightCards.CountAsync(item => item.CardKey.StartsWith(label)));
                }

                using var activeResponse = await flow.GetAsync(InsightsPath(flow.BranchId));
                var active = await ReadAsync<InsightsDto>(activeResponse, HttpStatusCode.OK);
                Assert.Equal("ai", active.Source);
                var activeCard = Assert.Single(active.Cards);
                Assert.Equal(cardId, activeCard.Id);
                Assert.Equal("Third title", activeCard.Title);
            }
            finally
            {
                await CleanupAsync(tenant.Slug, label);
            }
        }

        [Fact]
        public async Task ValidationSizeLimitsAuthAndUnknownFieldsRejectTheWholeRun()
        {
            var tenant = fixture.Tenants[0];
            var label = NewLabel();
            using var flow = await CriticalFlowScenario.CreateAsync(fixture, tenant, label);
            try
            {
                using var admin = await CreateAdminClientAsync();
                var key = await IssueKeyAsync(admin, tenant.TenantId, $"Validation {label}");
                using var aiClient = fixture.CreateClient();
                var validCard = Card(
                    $"{label}-valid",
                    flow.BranchId,
                    "Valid title",
                    "Valid observation",
                    [new("orders", 1m)],
                    "Valid why",
                    "Valid action",
                    "High",
                    "High",
                    "dashboard");
                var invalidCard = validCard with { CardKey = $"{label}-invalid" };
                var validUntil = DateTimeOffset.UtcNow.AddHours(6);

                var invalidBodies = new List<object>
                {
                    new IngestBody(
                        $"{label}-too-many",
                        validUntil,
                        [.. Enumerable.Range(0, 21).Select(index => invalidCard with { CardKey = $"{label}-c{index}" })]),
                    new IngestBody(
                        $"{label}-too-many-evidence",
                        validUntil,
                        [invalidCard with
                        {
                            Evidence = [.. Enumerable.Range(0, 11).Select(index => new EvidenceBody($"k{index}", index))],
                        }]),
                    new IngestBody(
                        $"{label}-long-title",
                        validUntil,
                        [invalidCard with { Title = $"SECRET-TITLE-{new string('x', 160)}" }]),
                    new IngestBody(
                        $"{label}-long-observation",
                        validUntil,
                        [invalidCard with { Observation = new string('o', 1001) }]),
                    new IngestBody(
                        $"{label}-long-why",
                        validUntil,
                        [invalidCard with { WhyItMatters = new string('w', 601) }]),
                    new IngestBody(
                        $"{label}-long-action",
                        validUntil,
                        [invalidCard with { SuggestedAction = new string('a', 601) }]),
                    new IngestBody(
                        $"{label}-long-evidence-key",
                        validUntil,
                        [invalidCard with { Evidence = [new EvidenceBody(new string('k', 65), 1m)] }]),
                    new IngestBody(
                        $"{label}-bad-card-key",
                        validUntil,
                        [invalidCard with { CardKey = "Bad Key!" }]),
                    new IngestBody($"{label}-bad-link", validUntil, [invalidCard with { Link = "https://evil.example" }]),
                    new IngestBody(
                        $"{label}-unknown-branch",
                        validUntil,
                        [invalidCard with { BranchId = Guid.NewGuid() }]),
                    new IngestBody($"{label}-past-valid-until", DateTimeOffset.UtcNow.AddMinutes(-5), [invalidCard]),
                    new IngestBody($"{label}-control", validUntil, [invalidCard with { Title = "bad\u0007title" }]),
                    new IngestBody($"{label}-duplicate", validUntil, [validCard, validCard]),
                    new IngestBody("", validUntil, [validCard]),
                    new IngestBody($"{label}-mixed-invalid", validUntil, [validCard, invalidCard with { Title = " " }]),
                };

                foreach (var body in invalidBodies)
                {
                    using var response = await SendIngestAsync(aiClient, tenant.Slug, body, key.Key);
                    Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
                    var responseText = await response.Content.ReadAsStringAsync();
                    Assert.DoesNotContain("SECRET-TITLE", responseText, StringComparison.Ordinal);
                }

                var missingValueJson = JsonSerializer.Serialize(new
                {
                    runId = $"{label}-missing-value",
                    cards = new[]
                    {
                        new
                        {
                            cardKey = invalidCard.CardKey,
                            branchId = flow.BranchId,
                            title = "Title",
                            observation = "Observation",
                            evidence = new[] { new { key = "orders" } },
                            whyItMatters = "Why",
                            suggestedAction = "Action",
                            evidenceStrength = "High",
                            severity = "High",
                            link = "dashboard",
                        },
                    },
                }, JsonOptions);
                using (var missingValueResponse = await SendRawAsync(
                    aiClient,
                    tenant.Slug,
                    missingValueJson,
                    key.Key))
                {
                    Assert.Equal(HttpStatusCode.BadRequest, missingValueResponse.StatusCode);
                }

                var unknownPropertyJson = JsonSerializer.Serialize(new
                {
                    runId = $"{label}-unknown-property",
                    validUntil,
                    unexpected = "value",
                    cards = new[] { validCard },
                }, JsonOptions);
                using (var unknownPropertyResponse = await SendRawAsync(
                    aiClient,
                    tenant.Slug,
                    unknownPropertyJson,
                    key.Key))
                {
                    Assert.Equal(HttpStatusCode.BadRequest, unknownPropertyResponse.StatusCode);
                }

                using (var oversizedResponse = await SendRawAsync(
                    aiClient,
                    tenant.Slug,
                    new string('x', 70 * 1024),
                    key.Key))
                {
                    Assert.Equal(HttpStatusCode.BadRequest, oversizedResponse.StatusCode);
                }

                using (var missingKeyResponse = await SendIngestAsync(
                    aiClient,
                    tenant.Slug,
                    new IngestBody($"{label}-no-key", validUntil, [validCard]),
                    null))
                {
                    Assert.Equal(HttpStatusCode.Unauthorized, missingKeyResponse.StatusCode);
                }

                using (var wrongKeyResponse = await SendIngestAsync(
                    aiClient,
                    tenant.Slug,
                    new IngestBody($"{label}-wrong-key", validUntil, [validCard]),
                    "not-a-valid-key"))
                {
                    Assert.Equal(HttpStatusCode.Unauthorized, wrongKeyResponse.StatusCode);
                }

                using (var scope = fixture.Services.CreateScope())
                {
                    var db = await CreateTenantDbContextAsync(scope.ServiceProvider, tenant.Slug);
                    Assert.Equal(0, await db.AiInsightRuns.CountAsync(run => run.RunId.StartsWith(label)));
                    Assert.Equal(0, await db.AiInsightCards.CountAsync(card => card.CardKey.StartsWith(label)));
                    var audits = await db.TenantAuditRecords
                        .Where(record => record.ActionCode.StartsWith("ai."))
                        .ToListAsync();
                    Assert.DoesNotContain(
                        audits,
                        record => record.AfterState?.Contains(label, StringComparison.Ordinal) == true);
                }
            }
            finally
            {
                await CleanupAsync(tenant.Slug, label);
            }
        }

        private static string NewLabel() => $"aiins-{Guid.NewGuid():N}"[..18];

        private static string InsightsPath(Guid? branchId)
        {
            var query = $"/insights?from={From:yyyy-MM-dd}&to={To:yyyy-MM-dd}";
            return branchId is { } branch ? $"{query}&branchId={branch:D}" : query;
        }

        private static CardBody Card(
            string cardKey,
            Guid? branchId,
            string title,
            string observation,
            IReadOnlyList<EvidenceBody> evidence,
            string whyItMatters,
            string suggestedAction,
            string evidenceStrength,
            string severity,
            string link) =>
            new(
                cardKey,
                branchId,
                title,
                observation,
                evidence,
                whyItMatters,
                suggestedAction,
                evidenceStrength,
                severity,
                link);

        private async Task<HttpClient> CreateAdminClientAsync()
        {
            var client = fixture.CreateClient();
            using var response = await client.PostAsJsonAsync(
                "/api/v1/admin/auth/login",
                new { email = CafeHubAppFixture.SuperAdminEmail, password = CafeHubAppFixture.SuperAdminPassword },
                JsonOptions);
            var tokens = await ReadAsync<AdminTokenDto>(response, HttpStatusCode.OK);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            return client;
        }

        private static async Task<IssuedAiKeyDto> IssueKeyAsync(HttpClient admin, Guid tenantId, string name)
        {
            using var response = await admin.PostAsJsonAsync(
                $"/api/v1/admin/tenants/{tenantId}/ai-keys",
                new { name },
                JsonOptions);
            return await ReadAsync<IssuedAiKeyDto>(response, HttpStatusCode.Created);
        }

        private async Task<StaffSession> CreateStaffClientAsync(
            CriticalFlowScenario flow,
            string slug,
            Guid branchId,
            string fullName)
        {
            var email = $"aiins-{Guid.NewGuid():N}@cafehub.test";
            using var staffResponse = await flow.PostAsync(
                "/staff",
                new
                {
                    fullName,
                    email,
                    phoneNumber = "01000000009",
                    branchId,
                    password = CafeHubAppFixture.OwnerPassword,
                });
            var staff = await ReadAsync<IdDto>(staffResponse, HttpStatusCode.Created);
            using var permissionResponse = await flow.PutAsync(
                $"/staff/{staff.Id}/permissions",
                new { permissionCodes = new[] { TenantPermissions.InsightsView } });
            Assert.Equal(HttpStatusCode.NoContent, permissionResponse.StatusCode);
            var client = fixture.CreateClient();
            using var loginResponse = await client.PostAsJsonAsync(
                $"/t/{slug}/api/v1/auth/login",
                new { email, password = CafeHubAppFixture.OwnerPassword },
                JsonOptions);
            var tokens = await ReadAsync<LoginDto>(loginResponse, HttpStatusCode.OK);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            return new StaffSession(client, staff.Id);
        }

        private static Task<HttpResponseMessage> SendIngestAsync(
            HttpClient client,
            string slug,
            object body,
            string? key) =>
            SendRawAsync(client, slug, JsonSerializer.Serialize(body, JsonOptions), key);

        private static async Task<HttpResponseMessage> SendRawAsync(
            HttpClient client,
            string slug,
            string json,
            string? key)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"/t/{slug}/api/v1/ai/insights")
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
            if (key is not null)
            {
                request.Headers.TryAddWithoutValidation("X-AI-Key", key);
            }

            return await client.SendAsync(request);
        }

        private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string slug, string path)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/t/{slug}/api/v1{path}");
            return await client.SendAsync(request);
        }

        private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string slug, string path)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/t/{slug}/api/v1{path}");
            return await client.SendAsync(request);
        }

        private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expectedStatus)
        {
            var body = await response.Content.ReadAsStringAsync();
            if (response.StatusCode != expectedStatus)
            {
                throw new InvalidOperationException(
                    $"Expected HTTP {(int)expectedStatus} but received {(int)response.StatusCode}: {body}");
            }

            return JsonSerializer.Deserialize<T>(body, JsonOptions)
                ?? throw new InvalidOperationException($"The response for {typeof(T).Name} was empty.");
        }

        private async Task<List<TenantAuditRecord>> ReadTenantAuditsAsync(string slug, string actionCode)
        {
            using var scope = fixture.Services.CreateScope();
            var db = await CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            return await db.TenantAuditRecords.AsNoTracking()
                .Where(record => record.ActionCode == actionCode)
                .OrderBy(record => record.RecordedAt)
                .ToListAsync();
        }

        private async Task CleanupAsync(string slug, string label)
        {
            using var scope = fixture.Services.CreateScope();
            var db = await CreateTenantDbContextAsync(scope.ServiceProvider, slug);
            await db.AiInsightCards
                .Where(card => card.CardKey.StartsWith(label))
                .ExecuteDeleteAsync();
            await db.AiInsightRuns
                .Where(run => run.RunId.StartsWith(label))
                .ExecuteDeleteAsync();
            var audits = await db.TenantAuditRecords
                .Where(record => record.ActionCode.StartsWith("ai."))
                .ToListAsync();
            db.TenantAuditRecords.RemoveRange(
                audits.Where(record => record.AfterState?.Contains(label, StringComparison.Ordinal) == true));
            await db.SaveChangesAsync();
        }

        private static async Task<TenantDbContext> CreateTenantDbContextAsync(IServiceProvider services, string slug)
        {
            var resolved = await services.GetRequiredService<ITenantResolver>()
                .ResolveAsync(slug, CancellationToken.None);
            if (resolved.IsFailure)
            {
                throw new InvalidOperationException($"The tenant '{slug}' could not be resolved.");
            }

            services.GetRequiredService<ITenantContextSetter>().Set(TenantContext.Create(
                resolved.Value.TenantId,
                resolved.Value.SecretReference!,
                true,
                resolved.Value.Slug));
            return services.GetRequiredService<TenantDbContext>();
        }

        private sealed record StaffSession(HttpClient Client, Guid Id) : IDisposable
        {
            public void Dispose() => Client.Dispose();
        }

        private sealed record CardBody(
            string CardKey,
            Guid? BranchId,
            string Title,
            string Observation,
            IReadOnlyList<EvidenceBody> Evidence,
            string WhyItMatters,
            string SuggestedAction,
            string EvidenceStrength,
            string Severity,
            string Link);

        private sealed record EvidenceBody(string Key, decimal Value);

        private sealed record IngestBody(
            string RunId,
            DateTimeOffset? ValidUntil,
            IReadOnlyList<CardBody> Cards);

        private sealed record IngestDto(
            string RunId,
            int Received,
            int Created,
            int Updated,
            int SkippedDismissed,
            int Expired);

        private sealed record DismissDto(Guid Id, string Status);

        private sealed record InsightsDto(
            string Source,
            DateTimeOffset GeneratedAt,
            IReadOnlyList<InsightCardDto> Cards,
            string? Reason);

        private sealed record InsightCardDto(
            string Title,
            IReadOnlyList<InsightEvidenceDto> Evidence,
            string Recommendation,
            double Confidence,
            Guid? Id,
            string? CardKey,
            string? Severity,
            string? Observation,
            string? WhyItMatters,
            string? SuggestedAction,
            string? EvidenceStrength,
            string? Link,
            Guid? BranchId,
            DateTimeOffset? ValidUntil,
            string? Status);

        private sealed record InsightEvidenceDto(string Key, decimal Value);

        private sealed record IssuedAiKeyDto(Guid Id, string Key);

        private sealed record AdminTokenDto(string AccessToken);

        private sealed record LoginDto(string AccessToken);

        private sealed record IdDto(Guid Id);
    }
}
