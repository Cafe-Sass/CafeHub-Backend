using System.Reflection;
using System.Text.Json;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Ai;
using CafeHub.Application.Ai.Commands;
using CafeHub.Application.Ai.Contracts;
using CafeHub.Application.Ai.DTOs;
using CafeHub.Application.Ai.Queries;
using CafeHub.Application.Audit;
using CafeHub.Application.Identity;
using CafeHub.Application.Onboarding.Contracts;
using CafeHub.Application.Printing;
using CafeHub.Domain.Tenants;
using CafeHub.UnitTests.TestSupport;
using CafeHub.WebApi.Authorization;
using CafeHub.WebApi.Controllers;
using CafeHub.WebApi.RateLimiting;
using FluentValidation.TestHelper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests.Ai
{
    public sealed class AiServiceKeyTests
    {
        private static readonly Guid TenantKey = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid OtherTenantId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        private static readonly Guid KeyId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-30T10:00:00Z");

        [Fact]
        public void KeysAreCreatedActiveWithAValidatedHashAndCanRotateAndRevoke()
        {
            var key = AiServiceKey.Create(
                KeyId,
                TenantKey,
                "  Analytics  ",
                ConnectorKeys.Hash(ConnectorKeys.Generate()),
                Now,
                Guid.NewGuid());

            Assert.Equal(KeyId, key.Id);
            Assert.Equal(TenantKey, key.TenantId);
            Assert.Equal("Analytics", key.Name);
            Assert.Equal(AiServiceKeyStatus.Active, key.Status);
            Assert.Null(key.RevokedAt);

            var rotatedHash = ConnectorKeys.Hash(ConnectorKeys.Generate());
            key.Rotate(rotatedHash, Now.AddMinutes(1), Guid.NewGuid());
            Assert.Equal(rotatedHash, key.KeyHash);
            Assert.Equal(Now.AddMinutes(1), key.UpdatedAt);

            key.Revoke(Now.AddMinutes(2), Guid.NewGuid());
            Assert.Equal(AiServiceKeyStatus.Revoked, key.Status);
            Assert.Equal(Now.AddMinutes(2), key.RevokedAt);
            Assert.False(key.Revoke(Now.AddMinutes(3), Guid.NewGuid()));
            Assert.Throws<InvalidOperationException>(() =>
                key.Rotate(ConnectorKeys.Hash(ConnectorKeys.Generate()), Now.AddMinutes(4), Guid.NewGuid()));
        }

        [Fact]
        public void KeyCreationValidatesNameTenantAndHash()
        {
            var hash = ConnectorKeys.Hash(ConnectorKeys.Generate());
            Assert.Throws<ArgumentException>(() => AiServiceKey.Create(Guid.Empty, TenantKey, "Key", hash, Now, null));
            Assert.Throws<ArgumentException>(() => AiServiceKey.Create(KeyId, Guid.Empty, "Key", hash, Now, null));
            Assert.Throws<ArgumentException>(() => AiServiceKey.Create(KeyId, TenantKey, " ", hash, Now, null));
            Assert.Throws<ArgumentException>(() => AiServiceKey.Create(KeyId, TenantKey, new string('a', 65), hash, Now, null));
            Assert.Throws<ArgumentException>(() => AiServiceKey.Create(KeyId, TenantKey, "bad\nkey", hash, Now, null));
            Assert.Throws<ArgumentException>(() => AiServiceKey.Create(KeyId, TenantKey, "Key", "short", Now, null));
        }

        [Fact]
        public async Task AValidKeyAuthenticatesOnlyForItsBoundTenantAndRefusalsAreUniform()
        {
            var rawKey = ConnectorKeys.Generate();
            var store = new FakeAiServiceKeyStore();
            store.Add(AiServiceKey.Create(KeyId, TenantKey, "Analytics", ConnectorKeys.Hash(rawKey), Now, null));
            var authenticator = new AiServiceKeyAuthenticator(store);

            var success = await authenticator.AuthenticateAsync(rawKey, TenantKey, default);
            Assert.True(success.IsSuccess, success.Error?.Code);
            Assert.Equal(KeyId, success.Value.Id);
            Assert.Equal(TenantKey, success.Value.TenantId);

            var refusals = new[]
            {
                await authenticator.AuthenticateAsync(null, TenantKey, default),
                await authenticator.AuthenticateAsync(string.Empty, TenantKey, default),
                await authenticator.AuthenticateAsync("not-a-key", TenantKey, default),
                await authenticator.AuthenticateAsync(new string('a', ConnectorKeys.KeyLength), TenantKey, default),
                await authenticator.AuthenticateAsync(rawKey, OtherTenantId, default),
                await authenticator.AuthenticateAsync(rawKey, Guid.Empty, default),
            };

            Assert.All(refusals, refusal =>
            {
                Assert.False(refusal.IsSuccess);
                Assert.Equal(AiErrors.ServiceKeyUnauthorizedCode, refusal.Error!.Code);
                Assert.Equal(ErrorType.Unauthorized, refusal.Error.Type);
            });

            store.Keys[0].Revoke(Now.AddMinutes(1), null);
            var revoked = await authenticator.AuthenticateAsync(rawKey, TenantKey, default);
            Assert.False(revoked.IsSuccess);
            Assert.Equal(AiErrors.ServiceKeyUnauthorizedCode, revoked.Error!.Code);
        }

        [Fact]
        public async Task AdminCreatesAKeyReturningTheRawValueOnceAndStoringOnlyItsHash()
        {
            var store = new FakeAiServiceKeyStore();
            var audit = new RecordingAuditWriter();
            var handler = CreateHandler(store, audit);

            var result = await handler.Handle(
                new CreateAiServiceKeyCommand(TenantKey, "Analytics"),
                default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            Assert.True(ConnectorKeys.IsWellFormed(result.Value.Key));
            var stored = Assert.Single(store.Keys);
            Assert.Equal(ConnectorKeys.Hash(result.Value.Key), stored.KeyHash);
            Assert.NotEqual(result.Value.Key, stored.KeyHash);
            Assert.Equal(AiServiceKeyStatus.Active, stored.Status);
            Assert.Equal("Analytics", stored.Name);
            Assert.DoesNotContain(
                typeof(AiServiceKeyCreatedResponse).GetProperties(),
                property => property.Name.Contains("KeyHash", StringComparison.OrdinalIgnoreCase));

            var entry = Assert.Single(audit.Entries);
            Assert.Equal("ai_service_keys.created.succeeded", entry.Action);
            Assert.Equal("ai_service_key", entry.TargetType);
            Assert.Equal(stored.Id, entry.TargetId);
            Assert.Equal(PlatformAuditActorKind.Admin, entry.ActorKind);
            Assert.Equal(PlatformAuditOutcome.Succeeded, entry.Outcome);
            var serializedAudit = JsonSerializer.Serialize(audit.Entries);
            Assert.DoesNotContain(result.Value.Key, serializedAudit, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(stored.KeyHash, serializedAudit, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task AdminRefusesUnknownTenantsAndKeys()
        {
            var store = new FakeAiServiceKeyStore();
            var audit = new RecordingAuditWriter();
            var handler = CreateHandler(store, audit, tenantExists: false);

            var missingTenant = await handler.Handle(new CreateAiServiceKeyCommand(TenantKey, "Analytics"), default);
            Assert.Equal(AiErrors.TenantNotFoundCode, missingTenant.Error!.Code);

            var rotate = new RotateAiServiceKeyCommandHandler(
                store, audit, AdminUser(), new ManualTimeProvider(Now));
            var missingRotate = await rotate.Handle(
                new RotateAiServiceKeyCommand(TenantKey, Guid.NewGuid()),
                default);
            var missingRevoke = await new RevokeAiServiceKeyCommandHandler(
                    store, audit, AdminUser(), new ManualTimeProvider(Now))
                .Handle(new RevokeAiServiceKeyCommand(TenantKey, Guid.NewGuid()), default);

            Assert.Equal(AiErrors.KeyNotFoundCode, missingRotate.Error!.Code);
            Assert.Equal(AiErrors.KeyNotFoundCode, missingRevoke.Error!.Code);
            Assert.Empty(audit.Entries);
        }

        [Fact]
        public async Task AdminRotateReplacesTheHashAndRevokeInvalidatesTheKey()
        {
            var store = new FakeAiServiceKeyStore();
            var created = await CreateHandler(store, new RecordingAuditWriter()).Handle(
                new CreateAiServiceKeyCommand(TenantKey, "Analytics"),
                default);
            var oldHash = store.Keys[0].KeyHash;
            var rotateAudit = new RecordingAuditWriter();
            var rotated = await new RotateAiServiceKeyCommandHandler(store, rotateAudit, AdminUser(), new ManualTimeProvider(Now.AddMinutes(5)))
                .Handle(new RotateAiServiceKeyCommand(TenantKey, created.Value.Id), default);

            Assert.True(rotated.IsSuccess, rotated.Error?.Code);
            Assert.NotEqual(created.Value.Key, rotated.Value.Key);
            Assert.Equal(ConnectorKeys.Hash(rotated.Value.Key), store.Keys[0].KeyHash);
            Assert.NotEqual(oldHash, store.Keys[0].KeyHash);
            Assert.Equal("ai_service_keys.rotated.succeeded", Assert.Single(rotateAudit.Entries).Action);

            var revokeAudit = new RecordingAuditWriter();
            var revokeHandler = new RevokeAiServiceKeyCommandHandler(store, revokeAudit, AdminUser(), new ManualTimeProvider(Now.AddMinutes(6)));
            var revoked = await revokeHandler.Handle(new RevokeAiServiceKeyCommand(TenantKey, created.Value.Id), default);
            Assert.True(revoked.IsSuccess, revoked.Error?.Code);
            Assert.Equal("Revoked", revoked.Value.Status);
            Assert.Equal(AiServiceKeyStatus.Revoked, store.Keys[0].Status);
            Assert.Equal(Now.AddMinutes(6), store.Keys[0].RevokedAt);
            Assert.Equal("ai_service_keys.revoked.succeeded", Assert.Single(revokeAudit.Entries).Action);

            var secondRevoke = await revokeHandler.Handle(new RevokeAiServiceKeyCommand(TenantKey, created.Value.Id), default);
            Assert.True(secondRevoke.IsSuccess);
            Assert.Single(revokeAudit.Entries);

            var rotateRevoked = await new RotateAiServiceKeyCommandHandler(store, rotateAudit, AdminUser(), new ManualTimeProvider(Now.AddMinutes(7)))
                .Handle(new RotateAiServiceKeyCommand(TenantKey, created.Value.Id), default);
            Assert.False(rotateRevoked.IsSuccess);
            Assert.Equal(AiErrors.KeyRevokedCode, rotateRevoked.Error!.Code);
        }

        [Fact]
        public async Task AdminListsOnlyTheRequestedTenantsKeys()
        {
            var store = new FakeAiServiceKeyStore();
            store.Add(AiServiceKey.Create(KeyId, TenantKey, "Mine", ConnectorKeys.Hash(ConnectorKeys.Generate()), Now, null));
            store.Add(AiServiceKey.Create(Guid.NewGuid(), OtherTenantId, "Other", ConnectorKeys.Hash(ConnectorKeys.Generate()), Now, null));
            var handler = new ListAiServiceKeysQueryHandler(store, new FakeTenantStore());

            var result = await handler.Handle(new ListAiServiceKeysQuery(TenantKey), default);

            Assert.True(result.IsSuccess, result.Error?.Code);
            var item = Assert.Single(result.Value);
            Assert.Equal(KeyId, item.Id);
            Assert.Equal("Mine", item.Name);
            Assert.Equal("Active", item.Status);
        }

        [Fact]
        public void KeyCommandValidatorsRejectInvalidInput()
        {
            var create = new CreateAiServiceKeyCommandValidator();
            create.TestValidate(new CreateAiServiceKeyCommand(TenantKey, "Analytics"))
                .ShouldNotHaveAnyValidationErrors();
            create.TestValidate(new CreateAiServiceKeyCommand(Guid.Empty, "Analytics"))
                .ShouldHaveValidationErrorFor(command => command.TenantKey);
            create.TestValidate(new CreateAiServiceKeyCommand(TenantKey, " "))
                .ShouldHaveValidationErrorFor(command => command.Name);
            create.TestValidate(new CreateAiServiceKeyCommand(TenantKey, new string('a', 65)))
                .ShouldHaveValidationErrorFor(command => command.Name);
            create.TestValidate(new CreateAiServiceKeyCommand(TenantKey, "bad\nname"))
                .ShouldHaveValidationErrorFor(command => command.Name);

            var rotate = new RotateAiServiceKeyCommandValidator();
            rotate.TestValidate(new RotateAiServiceKeyCommand(TenantKey, KeyId))
                .ShouldNotHaveAnyValidationErrors();
            rotate.TestValidate(new RotateAiServiceKeyCommand(Guid.Empty, KeyId))
                .ShouldHaveValidationErrorFor(command => command.TenantKey);
            rotate.TestValidate(new RotateAiServiceKeyCommand(TenantKey, Guid.Empty))
                .ShouldHaveValidationErrorFor(command => command.KeyId);

            var revoke = new RevokeAiServiceKeyCommandValidator();
            revoke.TestValidate(new RevokeAiServiceKeyCommand(TenantKey, Guid.Empty))
                .ShouldHaveValidationErrorFor(command => command.KeyId);
        }

        [Fact]
        public void ThePerKeyLimiterRejectsAfterTheBudgetAndKeepsKeysSeparate()
        {
            using var limiter = new AiRateLimiter();
            var firstKey = AiRateLimiting.GetPartitionKey(Context(ConnectorKeys.Generate()));
            var secondKey = AiRateLimiting.GetPartitionKey(Context(ConnectorKeys.Generate()));
            for (var attempt = 0; attempt < AiRateLimiting.PermitLimit; attempt++)
            {
                using var lease = limiter.Acquire(firstKey);
                Assert.True(lease.IsAcquired);
            }

            using var rejected = limiter.Acquire(firstKey);
            using var otherKey = limiter.Acquire(secondKey);

            Assert.Equal(120, AiRateLimiting.PermitLimit);
            Assert.Equal(60, AiRateLimiting.WindowSeconds);
            Assert.False(rejected.IsAcquired);
            Assert.True(otherKey.IsAcquired);
        }

        [Fact]
        public void TheRateLimitPartitionIsPerKeyAndNeverTheRawKey()
        {
            var first = ConnectorKeys.Generate();
            var second = ConnectorKeys.Generate();
            var firstContext = Context(first);
            var secondContext = Context(second);
            var missingContext = new DefaultHttpContext();

            var firstKey = AiRateLimiting.GetPartitionKey(firstContext);
            var secondKey = AiRateLimiting.GetPartitionKey(secondContext);
            var unknown = AiRateLimiting.GetPartitionKey(missingContext);

            Assert.NotEqual(firstKey, secondKey);
            Assert.NotEqual(first, firstKey);
            Assert.Equal(AiRateLimiting.UnknownPartitionKey, unknown);
            Assert.Equal(ConnectorKeys.Hash(first), firstKey);
        }

        [Fact]
        public void TheAiEndpointsRequireAiKeyAuthenticationAndKeepTheGlobalLimiter()
        {
            var branches = typeof(TenantAiBranchesController);
            Assert.Equal("t/{slug}/api/v1/ai/branches", branches.GetCustomAttribute<RouteAttribute>()!.Template);
            Assert.NotNull(branches.GetCustomAttribute<AllowAnonymousAttribute>());
            Assert.Null(branches.GetCustomAttribute<TenantAuthorizeAttribute>());
            Assert.Equal(typeof(AiServiceKeyAuthorizationFilter), Assert.IsType<ServiceFilterAttribute>(branches.GetCustomAttribute<ServiceFilterAttribute>()).ServiceType);
            Assert.Null(branches.GetCustomAttribute<EnableRateLimitingAttribute>());

            var orders = typeof(TenantAiOrdersController);
            Assert.Equal("t/{slug}/api/v1/ai/orders", orders.GetCustomAttribute<RouteAttribute>()!.Template);
            Assert.NotNull(orders.GetCustomAttribute<AllowAnonymousAttribute>());
            Assert.Equal(typeof(AiServiceKeyAuthorizationFilter), Assert.IsType<ServiceFilterAttribute>(orders.GetCustomAttribute<ServiceFilterAttribute>()).ServiceType);

            var menu = typeof(TenantAiMenuController);
            Assert.Equal("t/{slug}/api/v1/ai/menu/items", menu.GetCustomAttribute<RouteAttribute>()!.Template);
            Assert.NotNull(menu.GetCustomAttribute<AllowAnonymousAttribute>());
            Assert.Equal(typeof(AiServiceKeyAuthorizationFilter), Assert.IsType<ServiceFilterAttribute>(menu.GetCustomAttribute<ServiceFilterAttribute>()).ServiceType);

            var salesSummary = typeof(TenantAiSalesSummaryController);
            Assert.Equal("t/{slug}/api/v1/ai/sales/summary", salesSummary.GetCustomAttribute<RouteAttribute>()!.Template);
            Assert.NotNull(salesSummary.GetCustomAttribute<AllowAnonymousAttribute>());
            Assert.Equal(typeof(AiServiceKeyAuthorizationFilter), Assert.IsType<ServiceFilterAttribute>(salesSummary.GetCustomAttribute<ServiceFilterAttribute>()).ServiceType);

            var salesItems = typeof(TenantAiSalesItemsController);
            Assert.Equal("t/{slug}/api/v1/ai/sales/items", salesItems.GetCustomAttribute<RouteAttribute>()!.Template);
            Assert.NotNull(salesItems.GetCustomAttribute<AllowAnonymousAttribute>());
            Assert.Equal(typeof(AiServiceKeyAuthorizationFilter), Assert.IsType<ServiceFilterAttribute>(salesItems.GetCustomAttribute<ServiceFilterAttribute>()).ServiceType);

            var exceptions = typeof(TenantAiPaymentExceptionsController);
            Assert.Equal("t/{slug}/api/v1/ai/payments/exceptions", exceptions.GetCustomAttribute<RouteAttribute>()!.Template);
            Assert.NotNull(exceptions.GetCustomAttribute<AllowAnonymousAttribute>());
            Assert.Equal(typeof(AiServiceKeyAuthorizationFilter), Assert.IsType<ServiceFilterAttribute>(exceptions.GetCustomAttribute<ServiceFilterAttribute>()).ServiceType);

            var wifi = typeof(TenantAiWifiSummaryController);
            Assert.Equal("t/{slug}/api/v1/ai/wifi/summary", wifi.GetCustomAttribute<RouteAttribute>()!.Template);
            Assert.NotNull(wifi.GetCustomAttribute<AllowAnonymousAttribute>());
            Assert.Equal(typeof(AiServiceKeyAuthorizationFilter), Assert.IsType<ServiceFilterAttribute>(wifi.GetCustomAttribute<ServiceFilterAttribute>()).ServiceType);

            Assert.Equal("X-AI-Key", AiServiceKeyAuthorizationFilter.HeaderName);
        }

        [Fact]
        public void TheAdminKeyEndpointsRequireSuperAdminAndExposeCreateListRotateRevoke()
        {
            var controller = typeof(AdminTenantAiKeysController);
            Assert.Equal(
                "api/v1/admin/tenants/{tenantId:guid}/ai-keys",
                controller.GetCustomAttribute<RouteAttribute>()!.Template);
            Assert.Equal(
                PlatformAuthorizationPolicies.SuperAdmin,
                controller.GetCustomAttribute<AuthorizeAttribute>()!.Policy);

            Assert.NotNull(controller.GetMethod(nameof(AdminTenantAiKeysController.Create))!.GetCustomAttribute<HttpPostAttribute>());
            Assert.NotNull(controller.GetMethod(nameof(AdminTenantAiKeysController.List))!.GetCustomAttribute<HttpGetAttribute>());
            Assert.Equal(
                "{keyId:guid}/rotate",
                controller.GetMethod(nameof(AdminTenantAiKeysController.Rotate))!.GetCustomAttribute<HttpPostAttribute>()!.Template);
            Assert.Equal(
                "{keyId:guid}/revoke",
                controller.GetMethod(nameof(AdminTenantAiKeysController.Revoke))!.GetCustomAttribute<HttpPostAttribute>()!.Template);
        }

        private static CreateAiServiceKeyCommandHandler CreateHandler(
            FakeAiServiceKeyStore store,
            RecordingAuditWriter audit,
            bool tenantExists = true) =>
            new(
                store,
                new FakeTenantStore(tenantExists),
                audit,
                AdminUser(),
                new ManualTimeProvider(Now));

        private static FakeAdminUser AdminUser() => new(Guid.Parse("44444444-4444-4444-4444-444444444444"));

        private static DefaultHttpContext Context(string key)
        {
            var context = new DefaultHttpContext();
            context.Request.Headers[AiServiceKeyAuthorizationFilter.HeaderName] = key;
            return context;
        }

        private sealed class FakeAdminUser(Guid? adminId) : ICurrentUser
        {
            public bool IsAuthenticated => adminId is not null;

            public Guid? AdminId => adminId;

            public IReadOnlyCollection<string> Roles { get; } = [];
        }

        private sealed class RecordingAuditWriter : IPlatformAuditWriter
        {
            public List<PlatformAuditEntry> Entries { get; } = [];

            public void Write(PlatformAuditEntry entry) => Entries.Add(entry);
        }

        private sealed class FakeTenantStore(bool exists = true) : ITenantStore
        {
            private readonly Tenant? tenant = exists
                ? Tenant.Create(TenantKey, Guid.NewGuid(), "cafe-one", TenantLifecycleStatus.Active, Now)
                : null;

            public Task<Tenant?> FindByOnboardingRequestIdAsync(Guid onboardingRequestId, CancellationToken cancellationToken) =>
                Task.FromResult<Tenant?>(null);

            public Task<Tenant?> FindByIdAsync(Guid TenantKey, CancellationToken cancellationToken) =>
                Task.FromResult(tenant is not null && tenant.Id == TenantKey ? tenant : null);

            public Task AddAsync(Tenant tenant, CancellationToken cancellationToken) => Task.CompletedTask;

            public Task UpdateAsync(Tenant tenant, CancellationToken cancellationToken) => Task.CompletedTask;
        }

        private sealed class FakeAiServiceKeyStore : IAiServiceKeyStore
        {
            public List<AiServiceKey> Keys { get; } = [];

            public Task<AiServiceKeyAccess?> FindByKeyHashAsync(string keyHash, CancellationToken cancellationToken)
            {
                var key = Keys.FirstOrDefault(candidate => candidate.KeyHash == keyHash);
                return Task.FromResult(key is null
                    ? null
                    : new AiServiceKeyAccess(key.Id, key.TenantId, key.Name, key.KeyHash, key.Status));
            }

            public Task<IReadOnlyList<AiServiceKey>> ListByTenantAsync(Guid tenantId, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<AiServiceKey>>(
                    Keys.Where(key => key.TenantId == tenantId).OrderBy(key => key.CreatedAt).ThenBy(key => key.Id).ToArray());

            public Task<AiServiceKey?> FindByIdAsync(Guid tenantId, Guid keyId, CancellationToken cancellationToken) =>
                Task.FromResult(Keys.SingleOrDefault(key => key.TenantId == tenantId && key.Id == keyId));

            public void Add(AiServiceKey key) => Keys.Add(key);
        }
    }
}
