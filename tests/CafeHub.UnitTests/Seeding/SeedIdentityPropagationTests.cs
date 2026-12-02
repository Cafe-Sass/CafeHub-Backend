using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Branches.Contracts;
using CafeHub.Application.Branches.DTOs;
using CafeHub.Application.Branches.Queries;
using CafeHub.Application.Identity;
using CafeHub.Application.Pagination;
using CafeHub.Application.Provisioning;
using CafeHub.Application.Provisioning.Contracts;
using CafeHub.Application.Seeding;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using CafeHub.WebApi.Authorization;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class SeedIdentityPropagationTests
    {
        private const string ConnectionString = "Host=localhost;Database=cafehub";

        private static readonly Guid TenantId = Guid.CreateVersion7();
        private static readonly Guid OwnerId = Guid.CreateVersion7();
        private static readonly Guid BaristaId = Guid.CreateVersion7();
        private static readonly Guid BaristaBranchId = Guid.CreateVersion7();

        private static readonly AuthenticatedTenantUser Owner = new()
        {
            Id = OwnerId,
            Email = SeedDemoData.NagmaOwnerEmail,
            FullName = "Demo Owner",
            UserKind = "Tenant",
            Roles = ["Owner"],
        };

        private static readonly AuthenticatedTenantUser Barista = new()
        {
            Id = BaristaId,
            Email = "barista@demo-nagma.test",
            FullName = "Demo Barista",
            UserKind = "Tenant",
            Roles = ["Staff"],
        };

        [Fact]
        public async Task The_owner_identity_survives_only_inside_the_scope_the_caller_begins()
        {
            using var context = CreateFactoryContext();
            var opened = await context.Factory.OpenAsync(
                SeedDemoData.NagmaSlug,
                SeedDemoData.NagmaOwnerEmail,
                CancellationToken.None);

            Assert.True(opened.IsSuccess, opened.Error?.Message);
            Assert.Null(context.Session.Current);

            using (opened.Value.BeginOwnerScope())
            {
                Assert.NotNull(context.Session.Current);
                Assert.Equal(OwnerId, context.Session.Current.UserId);
                Assert.False(context.Session.Current.IsStaff);
            }

            Assert.Null(context.Session.Current);
        }

        [Fact]
        public async Task ListBranchesQuery_succeeds_under_the_seed_owner_identity()
        {
            using var context = CreateFactoryContext();
            var opened = await context.Factory.OpenAsync(
                SeedDemoData.NagmaSlug,
                SeedDemoData.NagmaOwnerEmail,
                CancellationToken.None);
            Assert.True(opened.IsSuccess, opened.Error?.Message);

            var store = new FakeBranchStore();
            var handler = CreateListBranchesHandler(context.Session, store);

            var withoutIdentity = await handler.Handle(new ListBranchesQuery(), CancellationToken.None);
            Assert.True(withoutIdentity.IsFailure);
            Assert.Equal("Identity.Forbidden", withoutIdentity.Error!.Code);

            using (opened.Value.BeginOwnerScope())
            {
                var branches = await handler.Handle(new ListBranchesQuery(), CancellationToken.None);

                Assert.True(branches.IsSuccess, branches.Error?.Message);
                Assert.Null(store.LastRequest!.BranchId);
            }
        }

        [Fact]
        public async Task Running_a_cafe_step_sees_the_owner_identity()
        {
            var session = new SeedTenantSession();
            var identity = new SeedTenantIdentity(TenantId, OwnerId, ["Owner"], null);
            var step = new IdentityProbeStep(session);

            var runner = new SeedRunner(
                Array.Empty<ISeedStep>(),
                new ISeedCafeStep[] { step },
                new IdentityCafeSessionFactory(session, identity),
                new FakeProvisioningWaiter(),
                CreateOptions(),
                new SeedClock(),
                new SeedSummaryStore(),
                new SeedRunState(),
                NullLogger<SeedRunner>.Instance);

            var result = await runner.RunAsync("Development", ConnectionString, CancellationToken.None);

            Assert.True(result.IsSuccess, result.Error?.Message);
            Assert.Equal(SeedDemoData.Cafes.Count, step.Observed.Count);
            Assert.All(step.Observed, observed =>
            {
                Assert.NotNull(observed);
                Assert.Equal(OwnerId, observed!.UserId);
            });
            Assert.Null(session.Current);
        }

        [Fact]
        public async Task Acting_as_a_barista_replaces_and_then_restores_the_owner_identity()
        {
            using var context = CreateFactoryContext();
            var opened = await context.Factory.OpenAsync(
                SeedDemoData.NagmaSlug,
                SeedDemoData.NagmaOwnerEmail,
                CancellationToken.None);
            Assert.True(opened.IsSuccess, opened.Error?.Message);

            var store = new FakeBranchStore();
            var handler = CreateListBranchesHandler(context.Session, store);

            using (opened.Value.BeginOwnerScope())
            {
                var acting = await opened.Value.ActAsAsync(Barista.Email, CancellationToken.None);
                Assert.True(acting.IsSuccess, acting.Error?.Message);
                Assert.Equal(OwnerId, context.Session.Current!.UserId);

                using (acting.Value.BeginActingScope())
                {
                    Assert.Equal(BaristaId, context.Session.Current!.UserId);
                    Assert.True(context.Session.Current.IsStaff);

                    var branches = await handler.Handle(new ListBranchesQuery(), CancellationToken.None);

                    Assert.True(branches.IsSuccess, branches.Error?.Message);
                    Assert.Equal(BaristaBranchId, store.LastRequest!.BranchId);
                }

                Assert.Equal(OwnerId, context.Session.Current!.UserId);
            }

            Assert.Null(context.Session.Current);
        }

        private static SeedAwareCurrentTenantUser CreateSeedAwareUser(SeedTenantSession session) =>
            new(new HttpContextCurrentTenantUser(new HttpContextAccessor()), session);

        private static ListBranchesQueryHandler CreateListBranchesHandler(
            SeedTenantSession session,
            IBranchStore store) =>
            new(store, new PaginationOptions(), CreateSeedAwareUser(session));

        private static FactoryContext CreateFactoryContext()
        {
            var provider = new ServiceCollection()
                .AddSingleton<ITenantResolver>(new FakeTenantResolver())
                .AddSingleton<ITenantContextSetter>(new NoopTenantContextSetter())
                .AddSingleton<ITenantUserAuthenticator>(new FakeTenantUserAuthenticator())
                .AddSingleton<ITenantAccountReader>(new FakeTenantAccountReader())
                .AddSingleton<ISender>(new ThrowingSender())
                .BuildServiceProvider();

            var session = new SeedTenantSession();
            var factory = new SeedCafeSessionFactory(
                provider.GetRequiredService<IServiceScopeFactory>(),
                session,
                CreateOptions(),
                new SeedTenantSchemaGuard(new FakeMigrationApplicator()));

            return new FactoryContext(provider, factory, session);
        }

        private static SeedOptions CreateOptions() =>
            new()
            {
                Enabled = true,
                DemoPassword = "Str0ng!DemoPassword",
                AllowedDatabaseHosts = ["localhost"],
                ProvisioningTimeoutSeconds = 60,
            };

        private sealed record FactoryContext(
            ServiceProvider Provider,
            SeedCafeSessionFactory Factory,
            SeedTenantSession Session) : IDisposable
        {
            public void Dispose() => Provider.Dispose();
        }

        private sealed class FakeMigrationApplicator : ITenantMigrationApplicator
        {
            public Task<Result> ApplyAsync(
                string databaseName,
                TenantMigrationStage stage,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The seed guard never applies migrations.");

            public Task<Result> ApplyTargetAsync(
                string databaseName,
                string targetMigrationId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The seed guard never applies migrations.");

            public Task<Result<TenantMigrationPlan>> PlanAsync(
                string databaseName,
                TenantMigrationStage stage,
                CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success(
                    new TenantMigrationPlan(TenantMigrationStage.Provisioning, "latest", [])));

            public Task<string?> GetLatestAppliedMigrationIdAsync(
                string databaseName,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The seed guard never reads the applied id.");
        }

        private sealed class FakeTenantResolver : ITenantResolver
        {
            public Task<Result<ResolvedTenant>> ResolveAsync(
                string rawSlug,
                CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success(new ResolvedTenant(
                    TenantId,
                    rawSlug,
                    TenantLifecycleStatus.Active,
                    "tenant-secret-reference")));
        }

        private sealed class NoopTenantContextSetter : ITenantContextSetter
        {
            public void Set(TenantContext tenantContext)
            {
            }
        }

        private sealed class FakeTenantUserAuthenticator : ITenantUserAuthenticator
        {
            public async Task<Result<AuthenticatedTenantUser>> CheckCredentialsAsync(
                string email,
                string password,
                CancellationToken cancellationToken)
            {
                await Task.Yield();

                return email switch
                {
                    SeedDemoData.NagmaOwnerEmail => Result.Success(Owner),
                    "barista@demo-nagma.test" => Result.Success(Barista),
                    _ => Result.Failure<AuthenticatedTenantUser>(
                        Error.Failure("Test.UnknownUser", "Unknown demo user.")),
                };
            }

            public Task<AuthenticatedTenantUser?> FindByIdAsync(
                Guid userId,
                CancellationToken cancellationToken) =>
                Task.FromResult<AuthenticatedTenantUser?>(
                    userId == OwnerId ? Owner : userId == BaristaId ? Barista : null);
        }

        private sealed class FakeTenantAccountReader : ITenantAccountReader
        {
            public async Task<TenantAccountAccess?> FindActiveAsync(
                Guid userId,
                CancellationToken cancellationToken)
            {
                await Task.Yield();

                return userId switch
                {
                    var id when id == OwnerId => new TenantAccountAccess(false, "v1", false),
                    var id when id == BaristaId => new TenantAccountAccess(true, "v1", true)
                    {
                        BranchId = BaristaBranchId,
                    },
                    _ => null,
                };
            }
        }

        private sealed class ThrowingSender : ISender
        {
            public Task<TResponse> Send<TResponse>(
                IRequest<TResponse> request,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The session identity test does not send requests.");

            public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The session identity test does not send requests.");

            public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
                where TRequest : IRequest =>
                throw new NotSupportedException("The session identity test does not send requests.");

            public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
                IStreamRequest<TResponse> request,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The session identity test does not stream.");

            public IAsyncEnumerable<object?> CreateStream(
                object request,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The session identity test does not stream.");
        }

        private sealed class FakeBranchStore : IBranchStore
        {
            public BranchListRequest? LastRequest { get; private set; }

            public Task<Result<BranchResponse>> CreateAsync(
                string name,
                string? address,
                string? contactPhone,
                string? openingHoursSummary,
                Guid actorUserId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The identity test only lists branches.");

            public Task<Result<BranchResponse>> UpdateAsync(
                Guid branchId,
                string name,
                string? address,
                string? contactPhone,
                string? openingHoursSummary,
                string concurrencyToken,
                Guid actorUserId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The identity test only lists branches.");

            public Task<BranchResponse?> GetByIdAsync(
                Guid branchId,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The identity test only lists branches.");

            public Task<BranchListPage> ListBranchesAsync(
                BranchListRequest request,
                CancellationToken cancellationToken)
            {
                LastRequest = request;

                return Task.FromResult(new BranchListPage([], request.IncludeTotalCount ? 0 : null));
            }

            public Task<Result<BranchResponse>> ChangeLifecycleStatusAsync(
                Guid branchId,
                BranchLifecycleStatus newStatus,
                string concurrencyToken,
                Guid actorUserId,
                string auditAction,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The identity test only lists branches.");
        }

        private sealed class IdentityCafeSessionFactory(
            SeedTenantSession session,
            SeedTenantIdentity identity) : ISeedCafeSessionFactory
        {
            public async Task<Result<ISeedCafeSession>> OpenAsync(
                string slug,
                string ownerEmail,
                CancellationToken cancellationToken)
            {
                await Task.Yield();

                return Result.Success<ISeedCafeSession>(
                    new IdentityCafeSession(session, identity, slug));
            }
        }

        private sealed class IdentityCafeSession(
            SeedTenantSession session,
            SeedTenantIdentity identity,
            string slug) : ISeedCafeSession
        {
            public Guid TenantId => identity.TenantId;

            public string Slug { get; } = slug;

            public Guid OwnerUserId => identity.UserId;

            public ISender Sender => throw new NotSupportedException("The identity test does not send.");

            public IDisposable BeginOwnerScope() => session.Begin(identity);

            public Task BeginTransactionAsync(CancellationToken cancellationToken) => Task.CompletedTask;

            public Task CommitAsync(CancellationToken cancellationToken) => Task.CompletedTask;

            public Task RollbackAsync(CancellationToken cancellationToken) => Task.CompletedTask;

            public Task<Result<ISeedActingSession>> ActAsAsync(
                string email,
                CancellationToken cancellationToken) =>
                throw new NotSupportedException("The identity test does not act as another user.");

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        private sealed class IdentityProbeStep(SeedTenantSession session) : ISeedCafeStep
        {
            public List<SeedTenantIdentity?> Observed { get; } = [];

            public string Name => "identity-probe";

            public Task<Result<SeedStepOutcome>> ExecuteAsync(
                ISeedCafeSession cafeSession,
                SeedCafeDefinition cafe,
                CancellationToken cancellationToken)
            {
                Observed.Add(session.Current);

                return Task.FromResult(Result.Success(SeedStepOutcome.Created()));
            }
        }
    }
}
