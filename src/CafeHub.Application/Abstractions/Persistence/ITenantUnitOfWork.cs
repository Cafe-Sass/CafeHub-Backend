namespace CafeHub.Application.Abstractions.Persistence
{
    public interface ITenantUnitOfWork : IUnitOfWork
    {
        bool HasActiveTransaction => false;
    }
}
