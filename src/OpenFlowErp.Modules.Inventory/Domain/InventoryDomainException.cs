namespace OpenFlowErp.Modules.Inventory.Domain;

public enum InventoryErrorKind
{
    Validation = 0,
    NotFound = 1,
    Conflict = 2,
    InsufficientStock = 3
}

/// <summary>
/// Represents a domain or business rule violation in the Inventory module.
/// </summary>
public sealed class InventoryDomainException : Exception
{
    public InventoryDomainException(string message, InventoryErrorKind kind = InventoryErrorKind.Validation)
        : base(message)
    {
        Kind = kind;
    }

    public InventoryErrorKind Kind { get; }
}
