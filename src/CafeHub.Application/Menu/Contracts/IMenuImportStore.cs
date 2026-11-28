using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Pagination;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Menu.Contracts
{
    public interface IMenuImportStore
    {
        Task<Result<MenuImportSessionResponse>> AddAsync(
            MenuImportSession session, CancellationToken cancellationToken);

        Task<OffsetPage<MenuImportSessionResponse>> ListAsync(
            int page, int pageSize, bool includeTotalCount, CancellationToken cancellationToken);

        Task<MenuImportSessionResponse?> GetAsync(Guid id, CancellationToken cancellationToken);
    }
}
