using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Menu.Extraction;
using CafeHub.Domain.Tenants;

namespace CafeHub.Application.Menu.Commands
{
    public sealed class UpdateMenuImportDraftItemCommandHandler(
        IMenuImportStore store, TimeProvider timeProvider)
        : ICommandHandler<UpdateMenuImportDraftItemCommand, MenuImportDraftItemResponse>
    {
        public async Task<Result<MenuImportDraftItemResponse>> Handle(
            UpdateMenuImportDraftItemCommand command, CancellationToken cancellationToken)
        {
            var session = await store.FindAsync(command.SessionId, cancellationToken);
            if (session is null)
            {
                return Result.Failure<MenuImportDraftItemResponse>(MenuImportErrors.NotFound());
            }

            if (session.Status is MenuImportSessionStatus.Applied or MenuImportSessionStatus.Discarded)
            {
                return Result.Failure<MenuImportDraftItemResponse>(MenuImportErrors.NotReviewable());
            }

            var item = await store.FindDraftItemAsync(command.SessionId, command.ItemId, cancellationToken);
            if (item is null || item.Status != MenuImportDraftItemStatus.Active)
            {
                return Result.Failure<MenuImportDraftItemResponse>(MenuImportErrors.ItemNotFound());
            }

            var activeProductNames = await store.ListActiveProductNamesAsync(cancellationToken);
            var values = MenuImportDraftValidator.Validate(
                new MenuExtractionItem(
                    command.CategoryName,
                    command.ParentCategoryName,
                    command.ProductName,
                    command.SizeName,
                    command.Price),
                activeProductNames);
            item.Update(
                values.CategoryName,
                values.ParentCategoryName,
                values.ProductName,
                values.SizeName,
                values.Price,
                values.ValidationErrors,
                timeProvider.GetUtcNow());
            return await store.SaveDraftItemAsync(item, cancellationToken);
        }
    }
}
