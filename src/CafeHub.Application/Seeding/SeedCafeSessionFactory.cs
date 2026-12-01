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

                var identity = session.Begin(new SeedTenantIdentity(
                    resolved.Value.TenantId,
                    owner.Value.Id,
                    owner.Value.Roles,
                    access.BranchId,
                    access.IsStaff));
                var sender = scope.ServiceProvider.GetRequiredService<ISender>();

                return Result.Success<ISeedCafeSession>(new SeedCafeSession(
                    scope,
                    identity,
                    resolved.Value.TenantId,
                    resolved.Value.Slug,
                    owner.Value.Id,
                    sender));
            }
            catch
            {
                scope.Dispose();
                throw;
            }
        }

        private sealed class SeedCafeSession(
            IServiceScope scope,
            IDisposable identity,
            Guid tenantId,
            string slug,
            Guid ownerUserId,
            ISender sender) : ISeedCafeSession
        {
            public Guid TenantId { get; } = tenantId;

            public string Slug { get; } = slug;

            public Guid OwnerUserId { get; } = ownerUserId;

            public ISender Sender { get; } = sender;

            public ValueTask DisposeAsync()
            {
                identity.Dispose();
                scope.Dispose();

                return ValueTask.CompletedTask;
            }
        }
    }
}
