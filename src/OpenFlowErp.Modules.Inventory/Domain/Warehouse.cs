using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Inventory.Domain;

public sealed class Warehouse : EntityBase
{
    private Warehouse()
    {
    }

    public Warehouse(string code, string name, string? description = null, string? address = null)
    {
        SetCode(code);
        Update(name, description, address);
        IsActive = true;
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public string? Address { get; private set; }

    public bool IsActive { get; private set; }

    public static string NormalizeCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new InventoryDomainException("Warehouse code is required.");
        }

        return code.Trim().ToUpperInvariant();
    }

    public void SetCode(string code) => Code = NormalizeCode(code);

    public void Update(string name, string? description, string? address)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InventoryDomainException("Warehouse name is required.");
        }

        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
