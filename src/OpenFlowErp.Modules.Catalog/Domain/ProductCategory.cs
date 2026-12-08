using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Catalog.Domain;

public sealed class ProductCategory : EntityBase
{
    private ProductCategory()
    {
    }

    public ProductCategory(string name, string? description = null, Guid? parentCategoryId = null)
    {
        Update(name, description, parentCategoryId);
        IsActive = true;
    }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public Guid? ParentCategoryId { get; private set; }

    public bool IsActive { get; private set; }

    public void Update(string name, string? description, Guid? parentCategoryId)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new CatalogDomainException("Category name is required.");
        }

        if (parentCategoryId.HasValue && parentCategoryId.Value == Id)
        {
            throw new CatalogDomainException("A category cannot be its own parent.");
        }

        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        ParentCategoryId = parentCategoryId;
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
