using CafeHub.Application.Abstractions.Persistence;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedCafeSessionFactory(
        IServiceScopeFactory scopeFactory,
        SeedTenantSession session,
        SeedOptions options,
        SeedTenantSchemaGuard schemaGuard) : ISeedCafeSessionFactory
    {
        public async Task<Result<ISeedCafeSession>> OpenAsync(
            string slug,
            string ownerEmail,
            CancellationToken cancellationToken)
        {
            var scope = scopeFactory.CreateScope();
            var scopeTransferred = false;
            try
            {
                var resolver = scope.ServiceProvider.GetRequiredService<ITenantResolver>();
                var resolved = await resolver.ResolveAsync(slug, cancellationToken);
                if (resolved.IsFailure
                    || resolved.Value.State != TenantLifecycleStatus.Active
                    || string.IsNullOrWhiteSpace(resolved.Value.SecretReference))
                {
                    return Result.Failure<ISeedCafeSession>(SeedErrors.TenantNotReady(slug));
                }

                var schema = await schemaGuard.EnsureReadyAsync(slug, cancellationToken);
                if (schema.IsFailure)
                {
                    return Result.Failure<ISeedCafeSession>(schema.Error!);
                }

                var setter = scope.ServiceProvider.GetRequiredService<ITenantContextSetter>();
                setter.Set(TenantContext.Create(
                    resolved.Value.TenantId,
                    resolved.Value.SecretReference,
                    isActive: true,
                    resolved.Value.Slug));

                var authenticator = scope.ServiceProvider.GetRequiredService<ITenantUserAuthenticator>();
                var owner = await authenticator.CheckCredentialsAsync(
                    ownerEmail,
                    options.DemoPassword!,
                    cancellationToken);
                if (owner.IsFailure)
                {
                    return Result.Failure<ISeedCafeSession>(SeedErrors.OwnerSignInFailed(ownerEmail));
                }

                var accountReader = scope.ServiceProvider.GetRequiredService<ITenantAccountReader>();
                var access = await accountReader.FindActiveAsync(owner.Value.Id, cancellationToken);
                if (access is null)
                {
                    return Result.Failure<ISeedCafeSession>(
                        SeedErrors.InvalidState(
                            $"The demo user '{ownerEmail}' has no active tenant account."));
                }

                var ownerIdentity = new SeedTenantIdentity(
                    resolved.Value.TenantId,
                    owner.Value.Id,
                    owner.Value.Roles,
                    access.BranchId,
                    access.IsStaff);

                var sender = scope.ServiceProvider.GetRequiredService<ISender>();

                var seedSession = new SeedCafeSession(
                    scope,
                    ownerIdentity,
                    resolved.Value.TenantId,
                    resolved.Value.Slug,
                    owner.Value.Id,
                    sender,
                    session,
                    options);
                scopeTransferred = true;

                return Result.Success<ISeedCafeSession>(seedSession);
            }
            finally
            {
                if (!scopeTransferred)
                {
                    scope.Dispose();
                }
            }
        }

        private sealed class SeedCafeSession(
            IServiceScope scope,
            SeedTenantIdentity ownerIdentity,
            Guid tenantId,
            string slug,
            Guid ownerUserId,
            ISender sender,
            SeedTenantSession session,
            SeedOptions options) : ISeedCafeSession
        {
            private ITenantUnitOfWork UnitOfWork =>
                scope.ServiceProvider.GetRequiredService<ITenantUnitOfWork>();

            public Guid TenantId { get; } = tenantId;

            public string Slug { get; } = slug;

            public Guid OwnerUserId { get; } = ownerUserId;

            public ISender Sender { get; } = sender;

            public IDisposable BeginOwnerScope() => session.Begin(ownerIdentity);

            public Task BeginTransactionAsync(CancellationToken cancellationToken) =>
                UnitOfWork.BeginTransactionAsync(cancellationToken);

            public Task CommitAsync(CancellationToken cancellationToken) =>
                UnitOfWork.CommitTransactionAsync(cancellationToken);

            public Task RollbackAsync(CancellationToken cancellationToken) =>
                UnitOfWork.RollbackTransactionAsync(cancellationToken);

            public async Task<Result<ISeedActingSession>> ActAsAsync(
                string email,
                CancellationToken cancellationToken)
            {
                var authenticator = scope.ServiceProvider.GetRequiredService<ITenantUserAuthenticator>();
                var signIn = await authenticator.CheckCredentialsAsync(
                    email,
                    options.DemoPassword!,
                    cancellationToken);
                if (signIn.IsFailure)
                {
                    return Result.Failure<ISeedActingSession>(SeedErrors.OwnerSignInFailed(email));
                }

                var accountReader = scope.ServiceProvider.GetRequiredService<ITenantAccountReader>();
                var access = await accountReader.FindActiveAsync(signIn.Value.Id, cancellationToken);
                if (access is null)
                {
                    return Result.Failure<ISeedActingSession>(
                        SeedErrors.InvalidState($"The demo user '{email}' has no active tenant account."));
                }

                var actingIdentity = new SeedTenantIdentity(
                    TenantId,
                    signIn.Value.Id,
                    signIn.Value.Roles,
                    access.BranchId,
                    access.IsStaff);

                return Result.Success<ISeedActingSession>(new ActingSession(Sender, session, actingIdentity));
            }

            public ValueTask DisposeAsync()
            {
                scope.Dispose();

                return ValueTask.CompletedTask;
            }

            private sealed class ActingSession(
                ISender sender,
                SeedTenantSession session,
                SeedTenantIdentity identity) : ISeedActingSession
            {
                public ISender Sender { get; } = sender;

                public IDisposable BeginActingScope() => session.Begin(identity);
            }
        }
    }
}
