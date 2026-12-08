using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Inventory.Domain;

public sealed class StorageLocation : EntityBase
{
    private StorageLocation()
    {
    }

    public StorageLocation(Guid warehouseId, string code, string name, Guid? parentLocationId = null)
    {
        if (warehouseId == Guid.Empty)
        {
            throw new InventoryDomainException("WarehouseId is required for a storage location.");
        }

        WarehouseId = warehouseId;
        SetCode(code);
        Update(name, parentLocationId);
        IsActive = true;
    }

    public Guid WarehouseId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public Guid? ParentLocationId { get; private set; }

    public bool IsActive { get; private set; }

    public static string NormalizeCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new InventoryDomainException("Storage location code is required.");
        }

        return code.Trim().ToUpperInvariant();
    }

    public void SetCode(string code) => Code = NormalizeCode(code);

    public void Update(string name, Guid? parentLocationId)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InventoryDomainException("Storage location name is required.");
        }

        if (parentLocationId.HasValue && parentLocationId.Value == Id)
        {
            throw new InventoryDomainException("A storage location cannot be its own parent.");
        }

        Name = name.Trim();
        ParentLocationId = parentLocationId;
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
