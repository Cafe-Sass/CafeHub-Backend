namespace CafeHub.Application.Menu.Contracts
{
    public sealed record MenuImportCategoryLookup(Guid Id, Guid? ParentId, string Name);
}
