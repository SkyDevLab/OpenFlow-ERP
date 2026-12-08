using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Catalog.Domain;

public sealed class Product : EntityBase
{
    private Product()
    {
    }

    public Product(
        string sku,
        string name,
        Guid categoryId,
        Guid unitOfMeasureId,
        string? description = null)
    {
        SetSku(sku);
        Update(name, categoryId, unitOfMeasureId, description);
        IsActive = true;
    }

    public string Sku { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public Guid CategoryId { get; private set; }

    public Guid UnitOfMeasureId { get; private set; }

    public bool IsActive { get; private set; }

    public static string NormalizeSku(string sku)
    {
        if (string.IsNullOrWhiteSpace(sku))
        {
            throw new CatalogDomainException("Product SKU is required.");
        }

        return sku.Trim().ToUpperInvariant();
    }

    public void SetSku(string sku)
    {
        Sku = NormalizeSku(sku);
    }

    public void Update(string name, Guid categoryId, Guid unitOfMeasureId, string? description)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new CatalogDomainException("Product name is required.");
        }

        if (categoryId == Guid.Empty)
        {
            throw new CatalogDomainException("Product category is required.");
        }

        if (unitOfMeasureId == Guid.Empty)
        {
            throw new CatalogDomainException("Unit of measure is required.");
        }

        Name = name.Trim();
        CategoryId = categoryId;
        UnitOfMeasureId = unitOfMeasureId;
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
