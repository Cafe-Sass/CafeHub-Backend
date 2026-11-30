using CafeHub.Application.Provisioning;
using FluentValidation;

namespace CafeHub.Application.Upgrades.Commands
{
    public sealed class QueueTenantSchemaUpgradeCommandValidator : AbstractValidator<QueueTenantSchemaUpgradeCommand>
    {
        public QueueTenantSchemaUpgradeCommandValidator()
        {
            RuleFor(command => command.TenantKey)
                .NotEmpty();

            RuleFor(command => command.Stage)
                .IsInEnum()
                .NotEqual(TenantMigrationStage.Provisioning)
                .WithMessage("The provisioning migration stage is reserved for tenant provisioning.");
        }
    }
}
