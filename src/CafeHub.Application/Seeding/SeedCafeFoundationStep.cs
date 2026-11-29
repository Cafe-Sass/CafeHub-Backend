using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Branches.Commands;
using CafeHub.Application.Branches.Queries;
using CafeHub.Application.Roles;
using CafeHub.Application.Staff.Commands;
using CafeHub.Application.Staff.Queries;

namespace CafeHub.Application.Seeding
{
    public sealed class SeedCafeFoundationStep(
        ISeedCafeSessionFactory sessions,
        ISeedProvisioningWaiter waiter,
        SeedOptions options,
        SeedRunState state) : ISeedStep
    {
        public string Name => "cafe-foundation";

        public async Task<Result<SeedStepOutcome>> ExecuteAsync(CancellationToken cancellationToken)
        {
            var changed = false;

            foreach (var cafe in SeedDemoData.Cafes)
            {
                var ready = await waiter.WaitAsync(
                    cafe.Slug,
                    TimeSpan.FromSeconds(options.ProvisioningTimeoutSeconds),
                    cancellationToken);
                if (ready.IsFailure)
                {
                    return Result.Failure<SeedStepOutcome>(ready.Error!);
                }

                var opened = await sessions.OpenAsync(cafe.Slug, cafe.OwnerEmail, cancellationToken);
                if (opened.IsFailure)
                {
                    return Result.Failure<SeedStepOutcome>(opened.Error!);
                }

                await using var session = opened.Value;
                var ensured = await EnsureCafeAsync(session, cafe, cancellationToken);
                if (ensured.IsFailure)
                {
                    return Result.Failure<SeedStepOutcome>(ensured.Error!);
                }

                changed |= ensured.Value;
            }

            return Result.Success(changed ? SeedStepOutcome.Created() : SeedStepOutcome.Exists());
        }

        private async Task<Result<bool>> EnsureCafeAsync(
            ISeedCafeSession session,
            SeedCafeDefinition cafe,
            CancellationToken cancellationToken)
        {
            var cafeState = state.GetOrAddCafe(cafe.Slug, cafe.Name);
            cafeState.Accounts.Clear();
            cafeState.Accounts.Add(new SeedAccountSummary(cafe.OwnerEmail, "Owner"));
            var changed = false;

            var branches = await session.Sender.Send(
                new ListBranchesQuery { Page = 1, PageSize = 100 },
                cancellationToken);
            if (branches.IsFailure)
            {
                return Result.Failure<bool>(branches.Error!);
            }

            foreach (var definition in cafe.Branches)
            {
                var branch = branches.Value.Items.FirstOrDefault(
                    item => string.Equals(item.Name, definition.Name, StringComparison.Ordinal));
                if (branch is null)
                {
                    var created = await session.Sender.Send(
                        new CreateBranchCommand(
                            definition.Name,
                            definition.Address,
                            definition.ContactPhone,
                            "09:00-23:00"),
                        cancellationToken);
                    if (created.IsFailure)
                    {
                        return Result.Failure<bool>(created.Error!);
                    }

                    branch = created.Value;
                    changed = true;
                }

                cafeState.GetOrAddBranch(definition.Name, branch.Id);
            }

            var roles = await session.Sender.Send(new ListTenantRoles(), cancellationToken);
            if (roles.IsFailure)
            {
                return Result.Failure<bool>(roles.Error!);
            }

            var roleIds = roles.Value.ToDictionary(
                role => role.Name,
                role => role.Id,
                StringComparer.Ordinal);

            foreach (var definition in cafe.Roles)
            {
                if (roleIds.ContainsKey(definition.Name))
                {
                    continue;
                }

                var created = await session.Sender.Send(
                    new CreateTenantRole(definition.Name, definition.Permissions),
                    cancellationToken);
                if (created.IsFailure)
                {
                    return Result.Failure<bool>(created.Error!);
                }

                roleIds[definition.Name] = created.Value.Id;
                changed = true;
            }

            var staff = await session.Sender.Send(
                new ListStaffQuery { Page = 1, PageSize = 100 },
                cancellationToken);
            if (staff.IsFailure)
            {
                return Result.Failure<bool>(staff.Error!);
            }

            foreach (var definition in cafe.Staff)
            {
                var email = $"{definition.EmailPrefix}@{cafe.EmailDomain}";
                var member = staff.Value.Items.FirstOrDefault(
                    item => string.Equals(item.Email, email, StringComparison.OrdinalIgnoreCase));
                if (member is null)
                {
                    var created = await session.Sender.Send(
                        new CreateStaffCommand(
                            definition.FullName,
                            email,
                            null,
                            cafeState.Branches[0].Id,
                            options.DemoPassword!),
                        cancellationToken);
                    if (created.IsFailure)
                    {
                        return Result.Failure<bool>(created.Error!);
                    }

                    member = created.Value;
                    changed = true;
                }

                var assigned = await session.Sender.Send(
                    new ReplaceStaffRoles(member.Id, [roleIds[definition.RoleName]]),
                    cancellationToken);
                if (assigned.IsFailure)
                {
                    return Result.Failure<bool>(assigned.Error!);
                }

                if (definition.PersonalPermissions is not null)
                {
                    var personal = await session.Sender.Send(
                        new ReplaceStaffPermissions(member.Id, definition.PersonalPermissions),
                        cancellationToken);
                    if (personal.IsFailure)
                    {
                        return Result.Failure<bool>(personal.Error!);
                    }
                }

                cafeState.Accounts.Add(new SeedAccountSummary(email, definition.RoleName));
            }

            return Result.Success(changed);
        }
    }
}
