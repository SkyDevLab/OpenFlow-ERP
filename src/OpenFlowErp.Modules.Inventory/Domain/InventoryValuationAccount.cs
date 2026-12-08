using System.Text.RegularExpressions;
using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Inventory.Domain;

/// <summary>
/// Perpetual inventory valuation aggregate maintaining Moving Average Cost (MAC) state
/// for a (Product, Warehouse, StorageLocation) key in the company's base currency.
/// </summary>
public sealed partial class InventoryValuationAccount : EntityBase
{
    public const int MonetaryPrecision = 4;
    public const int QuantityAndCostPrecision = 6;

    private InventoryValuationAccount()
    {
    }

    public InventoryValuationAccount(
        Guid productId,
        Guid warehouseId,
        Guid? storageLocationId,
        string currencyCode,
        ValuationMethod valuationMethod = ValuationMethod.MovingAverageCost)
    {
        if (productId == Guid.Empty)
        {
            throw new InventoryDomainException("ProductId is required for inventory valuation account.");
        }

        if (warehouseId == Guid.Empty)
        {
            throw new InventoryDomainException("WarehouseId is required for inventory valuation account.");
        }

        if (valuationMethod != ValuationMethod.MovingAverageCost)
        {
            throw new InventoryDomainException($"Valuation method '{valuationMethod}' is not supported.");
        }

        ProductId = productId;
        WarehouseId = warehouseId;
        StorageLocationId = storageLocationId;
        CurrencyCode = NormalizeCurrencyCode(currencyCode);
        ValuationMethod = valuationMethod;
        QuantityOnHand = 0m;
        TotalValue = 0m;
        MovingAverageUnitCost = 0m;
        Version = 1L;
    }

    public Guid ProductId { get; private set; }

    public Guid WarehouseId { get; private set; }

    public Guid? StorageLocationId { get; private set; }

    public ValuationMethod ValuationMethod { get; private set; }

    public string CurrencyCode { get; private set; } = string.Empty;

    public decimal QuantityOnHand { get; private set; }

    public decimal TotalValue { get; private set; }

    public decimal MovingAverageUnitCost { get; private set; }

    public long Version { get; private set; }

    public InventoryValuationEntry RecordInbound(
        Guid sourceStockMovementId,
        StockMovementType sourceOperationType,
        decimal quantity,
        decimal unitCost,
        string currencyCode,
        DateOnly effectiveDate,
        int allowedQuantityPrecision = QuantityAndCostPrecision,
        Guid? reversedValuationEntryId = null)
    {
        EnsureMatchingCurrency(currencyCode);

        var validatedQty = QuantityPrecisionValidator.ValidatePositive(quantity, allowedQuantityPrecision, "Quantity");
        if (unitCost < 0m)
        {
            throw new InventoryDomainException("Unit cost cannot be negative.");
        }

        var normalizedUnitCost = decimal.Round(unitCost, QuantityAndCostPrecision, MidpointRounding.AwayFromZero);
        var valueChange = decimal.Round(validatedQty * normalizedUnitCost, MonetaryPrecision, MidpointRounding.AwayFromZero);

        var nextQty = QuantityOnHand + validatedQty;
        var nextValue = TotalValue + valueChange;
        var nextAvgCost = ComputeAverageUnitCost(nextQty, nextValue);

        QuantityOnHand = nextQty;
        TotalValue = nextValue;
        MovingAverageUnitCost = nextAvgCost;
        Version++;

        return new InventoryValuationEntry(
            Id,
            ProductId,
            WarehouseId,
            StorageLocationId,
            sourceStockMovementId,
            sourceOperationType,
            validatedQty,
            normalizedUnitCost,
            valueChange,
            CurrencyCode,
            nextQty,
            nextValue,
            nextAvgCost,
            effectiveDate,
            reversedValuationEntryId);
    }

    public InventoryValuationEntry RecordTransferInbound(
        Guid sourceStockMovementId,
        StockMovementType sourceOperationType,
        decimal quantity,
        decimal totalValueIn,
        string currencyCode,
        DateOnly effectiveDate,
        int allowedQuantityPrecision = QuantityAndCostPrecision,
        Guid? reversedValuationEntryId = null)
    {
        EnsureMatchingCurrency(currencyCode);

        var validatedQty = QuantityPrecisionValidator.ValidatePositive(quantity, allowedQuantityPrecision, "Quantity");
        if (totalValueIn < 0m)
        {
            throw new InventoryDomainException("Transferred value cannot be negative.");
        }

        var valueChange = decimal.Round(totalValueIn, MonetaryPrecision, MidpointRounding.AwayFromZero);
        var effectiveUnitCost = decimal.Round(valueChange / validatedQty, QuantityAndCostPrecision, MidpointRounding.AwayFromZero);

        var nextQty = QuantityOnHand + validatedQty;
        var nextValue = TotalValue + valueChange;
        var nextAvgCost = ComputeAverageUnitCost(nextQty, nextValue);

        QuantityOnHand = nextQty;
        TotalValue = nextValue;
        MovingAverageUnitCost = nextAvgCost;
        Version++;

        return new InventoryValuationEntry(
            Id,
            ProductId,
            WarehouseId,
            StorageLocationId,
            sourceStockMovementId,
            sourceOperationType,
            validatedQty,
            effectiveUnitCost,
            valueChange,
            CurrencyCode,
            nextQty,
            nextValue,
            nextAvgCost,
            effectiveDate,
            reversedValuationEntryId);
    }

    public InventoryValuationEntry RecordOutbound(
        Guid sourceStockMovementId,
        StockMovementType sourceOperationType,
        decimal quantity,
        string currencyCode,
        DateOnly effectiveDate,
        int allowedQuantityPrecision = QuantityAndCostPrecision,
        Guid? reversedValuationEntryId = null)
    {
        EnsureMatchingCurrency(currencyCode);

        var validatedQty = QuantityPrecisionValidator.ValidatePositive(quantity, allowedQuantityPrecision, "Quantity");
        var nextQty = QuantityOnHand - validatedQty;
        if (nextQty < 0m)
        {
            throw new InventoryDomainException(
                $"Insufficient stock for valuation. Available: {QuantityOnHand}, requested: {validatedQty}.",
                InventoryErrorKind.InsufficientStock);
        }

        decimal valueChange;
        decimal nextValue;
        decimal appliedUnitCost;

        if (nextQty == 0m)
        {
            // Zero quantity must never retain stale nonzero valuation or rounding dust.
            valueChange = -TotalValue;
            nextValue = 0m;
            appliedUnitCost = MovingAverageUnitCost;
        }
        else
        {
            appliedUnitCost = MovingAverageUnitCost;
            var rawDeduction = decimal.Round(validatedQty * appliedUnitCost, MonetaryPrecision, MidpointRounding.AwayFromZero);
            valueChange = -Math.Min(TotalValue, rawDeduction);
            nextValue = TotalValue + valueChange;
        }

        var nextAvgCost = ComputeAverageUnitCost(nextQty, nextValue);

        QuantityOnHand = nextQty;
        TotalValue = nextValue;
        MovingAverageUnitCost = nextAvgCost;
        Version++;

        return new InventoryValuationEntry(
            Id,
            ProductId,
            WarehouseId,
            StorageLocationId,
            sourceStockMovementId,
            sourceOperationType,
            -validatedQty,
            appliedUnitCost,
            valueChange,
            CurrencyCode,
            nextQty,
            nextValue,
            nextAvgCost,
            effectiveDate,
            reversedValuationEntryId);
    }

    public InventoryValuationEntry RecordReversal(
        InventoryValuationEntry originalEntry,
        Guid reversalStockMovementId,
        StockMovementType reversalOperationType,
        DateOnly effectiveDate)
    {
        ArgumentNullException.ThrowIfNull(originalEntry);

        if (originalEntry.ValuationAccountId != Id)
        {
            throw new InventoryDomainException("Reversal entry must target the same valuation account as the original entry.");
        }

        EnsureMatchingCurrency(originalEntry.CurrencyCode);

        var reversedQtyChange = -originalEntry.QuantityChange;
        var reversedValueChange = -originalEntry.TotalValueChange;

        var nextQty = QuantityOnHand + reversedQtyChange;
        if (nextQty < 0m)
        {
            throw new InventoryDomainException(
                $"Cannot reverse valuation entry '{originalEntry.Id}': resulting quantity ({nextQty}) would be negative.",
                InventoryErrorKind.InsufficientStock);
        }

        var nextValue = TotalValue + reversedValueChange;
        if (nextValue < 0m)
        {
            throw new InventoryDomainException(
                $"Cannot reverse valuation entry '{originalEntry.Id}': resulting inventory value ({nextValue}) would be negative.",
                InventoryErrorKind.Conflict);
        }

        if (nextQty == 0m)
        {
            reversedValueChange = -TotalValue;
            nextValue = 0m;
        }

        var nextAvgCost = ComputeAverageUnitCost(nextQty, nextValue);

        QuantityOnHand = nextQty;
        TotalValue = nextValue;
        MovingAverageUnitCost = nextAvgCost;
        Version++;

        return new InventoryValuationEntry(
            Id,
            ProductId,
            WarehouseId,
            StorageLocationId,
            reversalStockMovementId,
            reversalOperationType,
            reversedQtyChange,
            originalEntry.UnitCost,
            reversedValueChange,
            CurrencyCode,
            nextQty,
            nextValue,
            nextAvgCost,
            effectiveDate,
            reversedValuationEntryId: originalEntry.Id);
    }

    private void EnsureMatchingCurrency(string currencyCode)
    {
        var normalized = NormalizeCurrencyCode(currencyCode);
        if (!string.Equals(CurrencyCode, normalized, StringComparison.Ordinal))
        {
            throw new InventoryDomainException(
                $"Currency mismatch: valuation account uses '{CurrencyCode}' but operation supplied '{normalized}'.",
                InventoryErrorKind.Conflict);
        }
    }

    private static decimal ComputeAverageUnitCost(decimal quantity, decimal totalValue) =>
        quantity == 0m
            ? 0m
            : decimal.Round(totalValue / quantity, QuantityAndCostPrecision, MidpointRounding.AwayFromZero);

    private static string NormalizeCurrencyCode(string currencyCode)
    {
        if (string.IsNullOrWhiteSpace(currencyCode))
        {
            throw new InventoryDomainException("Valuation currency code is required.");
        }

        var normalized = currencyCode.Trim().ToUpperInvariant();
        if (!CurrencyCodeRegex().IsMatch(normalized))
        {
            throw new InventoryDomainException("Valuation currency code must be a 3-letter ISO 4217 code.");
        }

        return normalized;
    }

    [GeneratedRegex("^[A-Z]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyCodeRegex();
}
