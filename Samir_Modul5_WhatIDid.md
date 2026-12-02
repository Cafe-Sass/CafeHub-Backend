# Samir Modul 5 - What I Did

## Provisioning persistence fix

- Base: development at 101f45205c5f76caa9a27cc2c55bdb97cf249960.
- Branch: Feature/SA_FixProvisioningPersistenceBoundaries.
- Root cause addressed: the provisioning runner tracked Master changes but did not commit them before later queries or before returning from failure paths.
- The runner now persists each attempt as Running before stage work, commits successful stage metadata and attempt results, commits failure attempt/job/audit outcomes together, and commits final migration metadata, tenant activation, final attempt, job success, and success audit in one transaction.
- Readiness notification dispatch follows that final commit.
- MasterUnitOfWork now owns and disposes each transaction so multiple short checkpoints can run in one scope. Stores remain free of hidden saves.
- ProvisioningWorker renews leases through independent scopes, preventing heartbeat SQL from racing the runner's scoped MasterDbContext.

## Files changed

- src/CafeHub.Application/Provisioning/ProvisioningOrchestrator.cs - explicit Master persistence checkpoints and atomic finalization.
- src/CafeHub.Infrastructure/Persistence/Master/MasterUnitOfWork.cs - transaction ownership and disposal between checkpoints.
- src/CafeHub.Infrastructure/Provisioning/ProvisioningWorker.cs - isolated lease-renewal scope.
- tests/CafeHub.UnitTests/Provisioning/Application/ProvisioningOrchestratorTests.cs - regression coverage for the invisible Added entity, attempt start, failure/reschedule, final transaction, and commit failure.
- tests/CafeHub.UnitTests/Provisioning/Domain/ProvisioningWorkerLeaseTests.cs - lease renewal scope isolation.
- tests/CafeHub.UnitTests/Provisioning/Persistence/MasterProvisioningPersistencePostgreSqlTests.cs - real EF/Npgsql persistence boundary and migration/bootstrap idempotency tests using the existing loopback disposable PostgreSQL guard.

## Validation

- dotnet test tests/CafeHub.UnitTests/CafeHub.UnitTests.csproj --filter FullyQualifiedName~Provisioning - 239 passed, 2 skipped, 0 failed.
- dotnet test tests/CafeHub.UnitTests/CafeHub.UnitTests.csproj --filter FullyQualifiedName~ProvisioningWorkerLeaseTests - 6 passed, 0 failed.
- dotnet test tests/CafeHub.UnitTests/CafeHub.UnitTests.csproj - 4,174 passed, 13 skipped, 1 failed. The same Isolation.TenantContextDenialRulesTests.OnlyTenantResolutionMiddlewareDependsOnTenantContextSetter failure occurs at the base commit; it flags SeedCafeSessionFactory, which is unchanged and outside this fix.
- dotnet format CafeHub.Backend.sln --verify-no-changes --no-restore - passed.
- dotnet build CafeHub.Backend.sln - passed, 0 warnings and 0 errors.
- dotnet build CafeHub.Backend.sln --no-restore --configuration Release - passed, 5 pre-existing warnings and 0 errors.
- The requested dotnet build CafeHub.sln command cannot run because this repository has no CafeHub.sln; the actual solution is CafeHub.Backend.sln.
- The two PostgreSQL-backed provisioning tests skipped because CAFEHUB_TASK47_DISPOSABLE_POSTGRES is not configured. No remote database was contacted.
- Baseline full suite at the base SHA: 4,170 passed, 11 skipped, 1 failed. Current total adds four passing unit tests and two skipped PostgreSQL tests.

## External activity

- No deployment, production/demo API calls, or external database access.
- No Nagma or Qamar database changes.
- Pull request: the single PR from this branch targeting development.
