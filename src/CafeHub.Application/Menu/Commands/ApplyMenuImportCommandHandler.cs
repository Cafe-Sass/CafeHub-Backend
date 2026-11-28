using CafeHub.Application.Abstractions.Messaging;
using CafeHub.Application.Abstractions.Results;
using CafeHub.Application.Identity;
using CafeHub.Application.Menu.Contracts;
using CafeHub.Application.Menu.DTOs;
using CafeHub.Application.Menu.Extraction;
using CafeHub.Application.Tenancy;
using CafeHub.Domain.Tenants;
using MediatR;

namespace CafeHub.Application.Menu.Commands
{
    public sealed class ApplyMenuImportCommandHandler(
        IMenuImportStore store,
        ISender sender,
        ICurrentTenantUser currentUser,
        ITenantContextAccessor tenantContext,
        TimeProvider timeProvider)
        : ICommandHandler<ApplyMenuImportCommand, MenuImportSessionResponse>
    {
        public async Task<Result<MenuImportSessionResponse>> Handle(
            ApplyMenuImportCommand command, CancellationToken cancellationToken)
        {
            if (!ProductActor.TryGetId(currentUser, tenantContext, out var actorId))
            {
                return Result.Failure<MenuImportSessionResponse>(AuthErrors.CurrentTenantUserUnavailable());
            }

            var session = await store.FindAsync(command.SessionId, cancellationToken);
            if (session is null)
            {
                return Result.Failure<MenuImportSessionResponse>(MenuImportErrors.NotFound());
            }

            if (session.Status == MenuImportSessionStatus.Applied)
            {
                return Result.Success(MenuImportSessionResponse.From(session));
            }

            if (session.Status != MenuImportSessionStatus.Extracted)
            {
                return Result.Failure<MenuImportSessionResponse>(MenuImportErrors.NotReviewable());
            }

            var drafts = await store.ListDraftItemsAsync(session.Id, cancellationToken);
            if (drafts.Count == 0)
            {
                return Result.Failure<MenuImportSessionResponse>(MenuImportErrors.DraftInvalid());
            }

            var activeProductNames = await store.ListActiveProductNamesAsync(cancellationToken);
            var valuesByDraft = new Dictionary<Guid, MenuImportDraftValues>();
            var blocked = false;
            foreach (var draft in drafts)
            {
                var values = MenuImportDraftValidator.Validate(
                    new MenuExtractionItem(
                        draft.CategoryName,
                        draft.ParentCategoryName,
                        draft.ProductName,
                        draft.SizeName,
                        draft.Price),
                    activeProductNames);
                valuesByDraft[draft.Id] = values;
                blocked |= values.ValidationErrors is not null;
            }

            blocked |= drafts
                .GroupBy(draft => draft.ProductName?.ToLowerInvariant())
                .Any(group => group.Count() > 1);
            if (blocked)
            {
                return Result.Failure<MenuImportSessionResponse>(MenuImportErrors.DraftInvalid());
            }

            var categories = new Dictionary<(Guid? ParentId, string Name), Guid>();
            foreach (var category in await store.ListActiveCategoriesAsync(cancellationToken))
            {
                categories[(category.ParentId, category.Name.ToLowerInvariant())] = category.Id;
            }

            var createdCategories = 0;

            async Task<Result<Guid>> EnsureCategoryAsync(string name, Guid? parentId)
            {
                var key = (parentId, name.ToLowerInvariant());
                if (categories.TryGetValue(key, out var existing))
                {
                    return Result.Success(existing);
                }

                var created = await sender.Send(
                    new CreateMenuCategoryCommand(parentId, name, 0), cancellationToken);
                if (created.IsFailure)
                {
                    return Result.Failure<Guid>(created.Error!);
                }

                categories[key] = created.Value.Id;
                createdCategories++;
                return Result.Success(created.Value.Id);
            }

            var createdProducts = 0;
            for (var index = 0; index < drafts.Count; index++)
            {
                var values = valuesByDraft[drafts[index].Id];
                Guid? parentId = null;
                if (values.ParentCategoryName is { } parentName)
                {
                    var root = await EnsureCategoryAsync(parentName, null);
                    if (root.IsFailure)
                    {
                        return Result.Failure<MenuImportSessionResponse>(root.Error!);
                    }

                    parentId = root.Value;
                }

                var category = await EnsureCategoryAsync(values.CategoryName!, parentId);
                if (category.IsFailure)
                {
                    return Result.Failure<MenuImportSessionResponse>(category.Error!);
                }

                var product = await sender.Send(
                    new CreateProductCommand(
                        category.Value,
                        null,
                        values.ProductName!,
                        null,
                        null,
                        ProductKind.Food,
                        false,
                        null,
                        index,
                        [new ProductSizeInput(null, values.SizeName!, values.Price!.Value, true)],
                        [],
                        []),
                    cancellationToken);
                if (product.IsFailure)
                {
                    return Result.Failure<MenuImportSessionResponse>(product.Error!);
                }

                createdProducts++;
            }

            session.Apply(actorId, createdCategories, createdProducts, timeProvider.GetUtcNow());
            return await store.SaveAppliedAsync(session, actorId, cancellationToken);
        }
    }
}
