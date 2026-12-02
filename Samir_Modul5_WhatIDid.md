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

## Seed identity propagation fix

- Base: development at 4fcb780919dbe4c36719e63dd3d81dd8b2eb1dd5.
- Branch: fix/seed-identity-propagation.
- Root cause addressed: SeedTenantSession stores the active seed identity in an AsyncLocal, but SeedCafeSessionFactory.OpenAsync and ActAsAsync called Begin inside awaited async methods. .NET does not flow AsyncLocal writes back to the awaiting caller, so SeedRunner executed every cafe step with no seed identity. ListBranchesQuery then fell back to the platform HTTP principal, which has no tenant AccountAccess, and TenantBranchScope returned Identity.Forbidden.
- The factory now resolves and returns the owner/acting identity without activating it. ISeedCafeSession.BeginOwnerScope and ISeedActingSession.BeginActingScope activate the identity, and the callers invoke them in the same async method that awaits the steps: SeedRunner for the owner and SeedOperationsHistoryStep for the acting barista.
- Nested scopes restore the previous identity on dispose, and the owner scope is disposed with the cafe session even when a step fails, rolls back, or throws.
- Authorization is unchanged: TenantBranchScope still requires the owner or an active staff branch, and no query is special-cased. The legacy fakes now return a no-op scope; no production semantics are bypassed.

## Files changed (seed identity propagation)

- src/CafeHub.Application/Seeding/ISeedCafeSession.cs - BeginOwnerScope/BeginActingScope contracts replace owning the identity via IDisposable.
- src/CafeHub.Application/Seeding/SeedCafeSessionFactory.cs - builds identities without activating them and exposes the scopes instead.
- src/CafeHub.Application/Seeding/SeedRunner.cs - begins the owner scope before the cafe steps and transaction.
- src/CafeHub.Application/Seeding/SeedOperationsHistoryStep.cs - begins the acting scope in the caller before barista requests.
- tests/CafeHub.UnitTests/Seeding/SeedIdentityPropagationTests.cs - new regression coverage.
- tests/CafeHub.UnitTests/Seeding/SeedTestDoubles.cs, FakeHistorySender.cs, SeedAtomicCafeTests.cs - test sessions implement the new scopes.

## Validation (seed identity propagation)

- dotnet test tests/CafeHub.UnitTests/CafeHub.UnitTests.csproj --filter FullyQualifiedName~SeedIdentityPropagationTests - 4 passed, 0 failed.
- Removing the SeedRunner owner scope makes Running_a_cafe_step_sees_the_owner_identity fail with a null identity, confirming the test catches the defect.
- dotnet test tests/CafeHub.UnitTests/CafeHub.UnitTests.csproj --filter FullyQualifiedName~Seeding - 111 passed, 1 skipped, 0 failed.
- dotnet test CafeHub.Backend.sln - 4,178 passed, 13 skipped, 1 failed. The failure is the pre-existing Isolation.TenantContextDenialRulesTests.OnlyTenantResolutionMiddlewareDependsOnTenantContextSetter guard; the same test fails at base 4fcb780 in a clean worktree.
- dotnet build CafeHub.Backend.sln --configuration Release - succeeded with 5 pre-existing warnings and 0 errors.
- No deployment, production database, VPS, or configuration changes.

## Seed orders guest name validation fix

- Base: development at e01d83319623a3dc7a126174895ccf53fb9c5b41.
- Branch: fix/seed-orders-guest-names.
- Root cause addressed: SeedOrdersHistoryStep built guest names as "Guest {slug} d{day} o{index}". SubmitOrderCommandValidator and SubmitWifiOrderCommandValidator reject any guest name containing a digit, so the first cafe-orders-history order failed validation.
- Guest names now come from two fixed word lists, one for the history day and one for the order index, producing names such as "Guest Amber Acorn". The words contain no digits, are deterministic, and give 14 x 15 distinct names per cafe.
- The same display name is passed to the normal, assisted, and WiFi submission paths, so all three now satisfy the existing rules. No validator, domain rule, or authorization check was changed.
- Generate the name with GuestNameFor(day, index); the idempotency key and ordering behavior are unchanged.

## Files changed (seed orders guest names)

- src/CafeHub.Application/Seeding/SeedOrdersHistoryStep.cs - fixed day/order word lists and GuestNameFor, replacing the digit-bearing generated name.
- tests/CafeHub.UnitTests/Seeding/SeedOperationalHistoryTests.cs - regression coverage for digit-free names, domain validation, per-cafe uniqueness, all order paths, and determinism.
- tests/CafeHub.UnitTests/Seeding/FakeHistorySender.cs - records the guest names submitted through each order path.

## Validation (seed orders guest names)

- dotnet test tests/CafeHub.UnitTests/CafeHub.UnitTests.csproj --filter FullyQualifiedName~GeneratedGuestNames - 2 passed, 0 failed; the digit assertion failed before the fix.
- dotnet test tests/CafeHub.UnitTests/CafeHub.UnitTests.csproj --filter FullyQualifiedName~Seeding - 113 passed, 1 skipped, 0 failed.
- dotnet test CafeHub.Backend.sln - 4,180 passed, 13 skipped, 1 failed. The failure is the pre-existing Isolation.TenantContextDenialRulesTests.OnlyTenantResolutionMiddlewareDependsOnTenantContextSetter guard at base e01d833.
- dotnet build CafeHub.Backend.sln --configuration Release - succeeded with 5 pre-existing warnings and 0 errors.
- No deployment, production database, VPS, SQL, migration, or seed execution changes.

## Seed expired orders command scope fix

- Base: development at 824826f1e8660dac5f60f52e6fe179b8f55ab467.
- Branch: fix/seed-expiry-order-scope.
- Root cause addressed: SeedOrdersHistoryStep expired each stale order with ExpireStaleOrdersCommand(mainBranch.Id, orderId). ExpireStaleOrdersCommandValidator requires exactly one scope, so the command carrying both a branch and an order failed validation.
- The per-order expiry call now sends ExpireStaleOrdersCommand(null, orderId), matching the order-specific scope the loop already uses.
- The validator, handler, expiry store, and business rules are unchanged.

## Files changed (seed expired orders scope)

- src/CafeHub.Application/Seeding/SeedOrdersHistoryStep.cs - order-scoped expiry command.
- tests/CafeHub.UnitTests/Seeding/SeedOperationalHistoryTests.cs - regression test asserting the Seed sends OrderId only and that each command passes the real validator.
- tests/CafeHub.UnitTests/Seeding/FakeHistorySender.cs - records the branch/order scope of each expiry command.

## Validation (seed expired orders scope)

- dotnet test tests/CafeHub.UnitTests/CafeHub.UnitTests.csproj --filter FullyQualifiedName~ExpiredOrders_AreSentAsOrderScopedCommands - 1 passed, 0 failed; the same test failed before the fix because BranchId was not null.
- dotnet test tests/CafeHub.UnitTests/CafeHub.UnitTests.csproj --filter FullyQualifiedName~Expire - 37 passed, 0 failed.
- dotnet test tests/CafeHub.UnitTests/CafeHub.UnitTests.csproj --filter FullyQualifiedName~Seeding - 114 passed, 1 skipped, 0 failed.
- dotnet test CafeHub.Backend.sln - 4,181 passed, 13 skipped, 1 failed. The failure is the pre-existing Isolation.TenantContextDenialRulesTests.OnlyTenantResolutionMiddlewareDependsOnTenantContextSetter guard at base 824826f.
- dotnet build CafeHub.Backend.sln --configuration Release - succeeded with 5 pre-existing warnings and 0 errors.
- No deployment, production database, VPS, SQL, migration, or seed execution changes.
