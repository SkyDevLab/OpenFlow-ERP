namespace OpenFlowErp.Modules.Inventory.Domain;

/// <summary>
/// Validates stock quantities against a Unit of Measure's configured decimal precision.
/// </summary>
public static class QuantityPrecisionValidator
{
    public const int MaxSupportedPrecision = 6;

    public static decimal ValidatePositive(decimal quantity, int allowedPrecision, string fieldName = "Quantity")
    {
        if (quantity <= 0m)
        {
            throw new InventoryDomainException($"{fieldName} must be greater than zero.");
        }

        return ValidatePrecision(quantity, allowedPrecision, fieldName);
    }

    public static decimal ValidatePrecision(decimal quantity, int allowedPrecision, string fieldName = "Quantity")
    {
        if (allowedPrecision is < 0 or > MaxSupportedPrecision)
        {
            throw new InventoryDomainException(
                $"Unit of measure precision must be between 0 and {MaxSupportedPrecision}.");
        }

        // Normalize trailing zeros (e.g. 5.5000m -> 5.5m) before checking scale.
        var normalized = quantity / 1.0000000000000000000000000000m;
        var actualScale = normalized.Scale;

        if (actualScale > allowedPrecision)
        {
            throw new InventoryDomainException(
                $"{fieldName} ({quantity}) exceeds the unit of measure precision of {allowedPrecision} decimal place(s).");
        }

        return decimal.Round(normalized, allowedPrecision, MidpointRounding.AwayFromZero);
    }
}
