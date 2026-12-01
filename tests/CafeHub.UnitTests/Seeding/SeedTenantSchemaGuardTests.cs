using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Menu;
using CafeHub.Application.Menu.Commands;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Menu.Queries;
using CafeHub.Application.Provisioning;
using CafeHub.Application.Provisioning.Contracts;
using CafeHub.Application.Seeding;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.UnitTests.Seeding
{
    public sealed class SeedTenantSchemaGuardTests
    {
        private const string Slug = "nagma";
        private const string DatabaseName = "cafehub_tenant_nagma";

        private static readonly Guid TenantId = Guid.CreateVersion7();
        private static readonly Guid OwnerId = Guid.CreateVersion7();

        private sealed class FakeMigrationApplicator : ITenantMigrationApplicator
        {
            public Result<TenantMigrationPlan> Plan { get; set; } =
                Result.Success(new TenantMigrationPlan(TenantMigrationStage.Provisioning, "latest", []));

            public List<string> PlannedDatabases { get; } = [];

            public List<TenantMigrationStage> PlannedStages { get; } = [];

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
                CancellationToken cancellationToken)
            {
                PlannedDatabases.Add(databaseName);
                PlannedStages.Add(stage);

                return Task.FromResult(Plan);
            }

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

        private sealed class RecordingTenantContextSetter : ITenantContextSetter
        {
            public TenantContext? Context { get; private set; }

            public void Set(TenantContext tenantContext) => Context = tenantContext;
        }

        private sealed class FakeTenantUserAuthenticator : ITenantUserAuthenticator
        {
            public Task<Result<AuthenticatedTenantUser>> CheckCredentialsAsync(
                string email,
                string password,
                CancellationToken cancellationToken) =>
                Task.FromResult(Result.Success(new AuthenticatedTenantUser
                {
                    Id = OwnerId,
                    Email = email,
                    FullName = "Demo Owner",
                    UserKind = "Tenant",
                    Roles = ["Owner"],
                }));

            public Task<AuthenticatedTenantUser?> FindByIdAsync(
                Guid userId,
                CancellationToken cancellationToken) =>
                Task.FromResult<AuthenticatedTenantUser?>(null);
        }

        private sealed class FakeTenantAccountReader : ITenantAccountReader
        {
            public Task<TenantAccountAccess?> FindActiveAsync(
                Guid userId,
                CancellationToken cancellationToken) =>
                Task.FromResult<TenantAccountAccess?>(new TenantAccountAccess(false, "v1", true));
        }

        private sealed class ThrowingSender : ISender
        {
            public int SendCalls { get; private set; }

            public Task<TResponse> Send<TResponse>(
                IRequest<TResponse> request,
                CancellationToken cancellationToken = default)
            {
                SendCalls++;

                throw new NotSupportedException("A guarded cafe session must not send requests.");
            }

            public Task<object?> Send(object request, CancellationToken cancellationToken = default)
            {
                SendCalls++;

                throw new NotSupportedException("A guarded cafe session must not send requests.");
            }

            public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
                where TRequest : IRequest
            {
                SendCalls++;

                throw new NotSupportedException("A guarded cafe session must not send requests.");
            }

            public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
                IStreamRequest<TResponse> request,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The seed never streams.");

            public IAsyncEnumerable<object?> CreateStream(
                object request,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The seed never streams.");
        }

        private sealed class FakeSeedSender : ISender
        {
            public ProductStationAssignmentResponse? Current { get; set; }

            public Error? ReadFailure { get; set; }

            public Error? WriteFailure { get; set; }

            public int SetCalls { get; private set; }

            public Guid? AssignedStationId { get; private set; }

            public string? AssignedToken { get; private set; }

            public Task<TResponse> Send<TResponse>(
                IRequest<TResponse> request,
                CancellationToken cancellationToken = default)
            {
                object response = request switch
                {
                    GetProductStationAssignmentQuery query => ReadFailure is null
                        ? Result.Success(Current ?? new ProductStationAssignmentResponse(
                            query.ProductId,
                            query.BranchId,
                            null,
                            ProductRoutingState.Unassigned,
                            "token-1"))
                        : Result.Failure<ProductStationAssignmentResponse>(ReadFailure),
                    SetProductStationAssignmentCommand command => Assign(command),
                    _ => throw new NotSupportedException(
                        $"The seed test double does not handle {request.GetType().Name}."),
                };

                return Task.FromResult((TResponse)response);
            }

            public Task<object?> Send(object request, CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The seed test double only handles typed requests.");

            public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
                where TRequest : IRequest =>
                throw new NotSupportedException("The seed test double only handles requests with a response.");

            public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
                IStreamRequest<TResponse> request,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The seed test double does not stream.");

            public IAsyncEnumerable<object?> CreateStream(
                object request,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException("The seed test double does not stream.");

            private Result<ProductStationAssignmentResponse> Assign(
                SetProductStationAssignmentCommand command)
            {
                SetCalls++;
                AssignedStationId = command.StationId;
                AssignedToken = command.ConcurrencyToken;

                if (WriteFailure is not null)
                {
                    return Result.Failure<ProductStationAssignmentResponse>(WriteFailure);
                }

                return Result.Success(new ProductStationAssignmentResponse(
                    command.ProductId,
                    command.BranchId,
                    command.StationId is { } stationId
                        ? new ProductStationAssignmentItem(Guid.CreateVersion7(), stationId)
                        : null,
                    command.StationId is null ? ProductRoutingState.Unassigned : ProductRoutingState.Assigned,
                    "token-2"));
            }
        }

        private static SeedTenantSchemaGuard CreateGuard(ITenantMigrationApplicator applicator) =>
            new(applicator);

        private static (SeedCafeSessionFactory Factory, RecordingTenantContextSetter Setter, ThrowingSender Sender)
            CreateSessionFactory(ITenantMigrationApplicator applicator)
        {
            var setter = new RecordingTenantContextSetter();
            var sender = new ThrowingSender();
            var provider = new ServiceCollection()
                .AddSingleton<ITenantResolver>(new FakeTenantResolver())
                .AddSingleton<ITenantContextSetter>(setter)
                .AddSingleton<ITenantUserAuthenticator>(new FakeTenantUserAuthenticator())
                .AddSingleton<ITenantAccountReader>(new FakeTenantAccountReader())
                .AddSingleton<ISender>(sender)
                .BuildServiceProvider();

            var factory = new SeedCafeSessionFactory(
                provider.GetRequiredService<IServiceScopeFactory>(),
                new SeedTenantSession(),
                new SeedOptions
                {
                    Enabled = true,
                    DemoPassword = "Str0ng!DemoPassword",
                    AllowedDatabaseHosts = ["localhost"],
                },
                CreateGuard(applicator));

            return (factory, setter, sender);
        }

        [Fact]
        public async Task A_tenant_that_is_behind_the_latest_migration_is_refused()
        {
            var applicator = new FakeMigrationApplicator
            {
                Plan = Result.Success(new TenantMigrationPlan(
                    TenantMigrationStage.Provisioning,
                    "20261128205555_AddPromoBanners",
                    ["20261117233501_FinalizeTask47ProductTagIdentity"])),
            };

            var result = await CreateGuard(applicator).EnsureReadyAsync(Slug, CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.TenantSchemaBehindCode, result.Error!.Code);
            Assert.Contains(Slug, result.Error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("Host=", result.Error.Message, StringComparison.Ordinal);
            Assert.Equal(DatabaseName, Assert.Single(applicator.PlannedDatabases));
            Assert.Equal(TenantMigrationStage.Provisioning, Assert.Single(applicator.PlannedStages));
        }

        [Fact]
        public async Task A_tenant_at_the_latest_migration_passes()
        {
            var applicator = new FakeMigrationApplicator();

            var result = await CreateGuard(applicator).EnsureReadyAsync(Slug, CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.Equal(DatabaseName, Assert.Single(applicator.PlannedDatabases));
        }

        [Fact]
        public async Task A_plan_failure_is_returned_unchanged()
        {
            var applicator = new FakeMigrationApplicator
            {
                Plan = Result.Failure<TenantMigrationPlan>(
                    Error.Failure("Upgrade.ConnectionFailed", "The tenant database is unreachable.")),
            };

            var result = await CreateGuard(applicator).EnsureReadyAsync(Slug, CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal("Upgrade.ConnectionFailed", result.Error!.Code);
        }

        [Fact]
        public async Task A_behind_cafe_opens_no_session_and_sets_no_tenant_context()
        {
            var applicator = new FakeMigrationApplicator
            {
                Plan = Result.Success(new TenantMigrationPlan(
                    TenantMigrationStage.Provisioning,
                    "latest",
                    ["pending"])),
            };
            var (factory, setter, sender) = CreateSessionFactory(applicator);

            var result = await factory.OpenAsync(Slug, "owner@example.com", CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal(SeedErrors.TenantSchemaBehindCode, result.Error!.Code);
            Assert.Null(setter.Context);
            Assert.Equal(0, sender.SendCalls);
        }

        [Fact]
        public async Task A_current_cafe_opens_the_session_after_the_guard()
        {
            var applicator = new FakeMigrationApplicator();
            var (factory, setter, _) = CreateSessionFactory(applicator);

            var result = await factory.OpenAsync(Slug, "owner@example.com", CancellationToken.None);

            Assert.True(result.IsSuccess, result.Error?.Message);
            Assert.Equal(TenantId, setter.Context!.TenantId);
            Assert.Equal(TenantId, result.Value!.TenantId);
            Assert.Equal(OwnerId, result.Value.OwnerUserId);
            Assert.Equal(DatabaseName, Assert.Single(applicator.PlannedDatabases));
        }

        [Fact]
        public void The_menu_create_command_carries_no_station_id()
        {
            var definition = SeedMenuData.Products[0];
            var categoryId = Guid.CreateVersion7();

            var command = SeedMenuStep.BuildCreateProductCommand(categoryId, definition);

            Assert.Null(command.StationId);
            Assert.Equal(categoryId, command.CategoryId);
            Assert.Equal(definition.Name, command.Name);
            Assert.Equal(definition.Kind, command.Kind);
            Assert.Equal(definition.Sizes.Count, command.Sizes.Count);
            Assert.Equal(definition.Tags.Count, command.Tags.Count);
            Assert.All(command.Sizes, size => Assert.Null(size.Id));
            Assert.All(command.Tags, tag => Assert.Null(tag.Id));
            Assert.Equal(definition.Addons.Count, command.Addons.Count);
            Assert.NotEmpty(command.Addons);
        }

        [Fact]
        public async Task Routing_that_is_not_ready_is_skipped_without_failing_the_step()
        {
            var sender = new FakeSeedSender { ReadFailure = ProductErrors.RoutingNotReady() };

            var result = await SeedMenuStep.EnsureStationRoutingAsync(
                sender,
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.False(result.Value);
            Assert.Equal(0, sender.SetCalls);
        }

        [Fact]
        public async Task A_missing_station_assignment_is_set_with_the_current_token()
        {
            var sender = new FakeSeedSender();
            var stationId = Guid.CreateVersion7();

            var result = await SeedMenuStep.EnsureStationRoutingAsync(
                sender,
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                stationId,
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.True(result.Value);
            Assert.Equal(1, sender.SetCalls);
            Assert.Equal(stationId, sender.AssignedStationId);
            Assert.Equal("token-1", sender.AssignedToken);
        }

        [Fact]
        public async Task An_existing_station_assignment_is_not_written_again()
        {
            var productId = Guid.CreateVersion7();
            var branchId = Guid.CreateVersion7();
            var stationId = Guid.CreateVersion7();
            var sender = new FakeSeedSender
            {
                Current = new ProductStationAssignmentResponse(
                    productId,
                    branchId,
                    new ProductStationAssignmentItem(Guid.CreateVersion7(), stationId),
                    ProductRoutingState.Assigned,
                    "token-1"),
            };

            var result = await SeedMenuStep.EnsureStationRoutingAsync(
                sender,
                productId,
                branchId,
                stationId,
                CancellationToken.None);

            Assert.True(result.IsSuccess);
            Assert.False(result.Value);
            Assert.Equal(0, sender.SetCalls);
        }

        [Fact]
        public async Task A_routing_failure_that_is_not_the_readiness_gate_is_returned()
        {
            var sender = new FakeSeedSender
            {
                WriteFailure = ProductErrors.NotFound(),
            };

            var result = await SeedMenuStep.EnsureStationRoutingAsync(
                sender,
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                CancellationToken.None);

            Assert.True(result.IsFailure);
            Assert.Equal("Products.NotFound", result.Error!.Code);
        }
    }
}
