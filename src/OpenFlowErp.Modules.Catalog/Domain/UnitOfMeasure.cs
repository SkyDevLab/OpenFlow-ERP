using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Catalog.Domain;

public sealed class UnitOfMeasure : EntityBase
{
    public const int MaxSupportedPrecision = 6;

    private UnitOfMeasure()
    {
    }

    public UnitOfMeasure(string name, string abbreviation, int precision)
    {
        Update(name, abbreviation, precision);
        IsActive = true;
    }

    public string Name { get; private set; } = string.Empty;

    public string Abbreviation { get; private set; } = string.Empty;

    public int Precision { get; private set; }

    public bool IsActive { get; private set; }

    public void Update(string name, string abbreviation, int precision)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new CatalogDomainException("Unit of measure name is required.");
        }

        if (string.IsNullOrWhiteSpace(abbreviation))
        {
            throw new CatalogDomainException("Unit of measure abbreviation is required.");
        }

        if (precision is < 0 or > MaxSupportedPrecision)
        {
            throw new CatalogDomainException(
                $"Unit of measure precision must be between 0 and {MaxSupportedPrecision}.");
        }

        Name = name.Trim();
        Abbreviation = abbreviation.Trim();
        Precision = precision;
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
