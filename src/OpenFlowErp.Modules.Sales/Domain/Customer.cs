using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Sales.Domain;

public sealed class Customer : EntityBase
{
    private Customer()
    {
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    public string? TaxId { get; private set; }

    public string? BillingAddress { get; private set; }

    public string? ShippingAddress { get; private set; }

    public int PaymentTermsDays { get; private set; }

    public string? Notes { get; private set; }

    public bool IsActive { get; private set; } = true;

    public static Customer Create(
        string code,
        string name,
        string? email,
        string? phone,
        string? taxId,
        string? billingAddress,
        string? shippingAddress,
        int paymentTermsDays,
        string? notes)
    {
        var customer = new Customer();
        customer.Apply(code, name, email, phone, taxId, billingAddress, shippingAddress, paymentTermsDays, notes);
        customer.IsActive = true;
        return customer;
    }

    public void Update(
        string code,
        string name,
        string? email,
        string? phone,
        string? taxId,
        string? billingAddress,
        string? shippingAddress,
        int paymentTermsDays,
        string? notes)
    {
        Apply(code, name, email, phone, taxId, billingAddress, shippingAddress, paymentTermsDays, notes);
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;

    private void Apply(
        string code,
        string name,
        string? email,
        string? phone,
        string? taxId,
        string? billingAddress,
        string? shippingAddress,
        int paymentTermsDays,
        string? notes)
    {
        var normalizedCode = code?.Trim();
        var normalizedName = name?.Trim();

        if (string.IsNullOrWhiteSpace(normalizedCode))
        {
            throw new SalesDomainException("Customer code is required.");
        }

        if (normalizedCode.Length > 50)
        {
            throw new SalesDomainException("Customer code must not exceed 50 characters.");
        }

        if (string.IsNullOrWhiteSpace(normalizedName))
        {
            throw new SalesDomainException("Customer name is required.");
        }

        if (normalizedName.Length > 200)
        {
            throw new SalesDomainException("Customer name must not exceed 200 characters.");
        }

        if (paymentTermsDays < 0)
        {
            throw new SalesDomainException("Payment terms days must be zero or greater.");
        }

        Code = normalizedCode.ToUpperInvariant();
        Name = normalizedName;
        Email = NormalizeOptional(email, 200);
        Phone = NormalizeOptional(phone, 50);
        TaxId = NormalizeOptional(taxId, 50);
        BillingAddress = NormalizeOptional(billingAddress, 500);
        ShippingAddress = NormalizeOptional(shippingAddress, 500);
        PaymentTermsDays = paymentTermsDays;
        Notes = NormalizeOptional(notes, 1000);
    }

    private static string? NormalizeOptional(string? value, int maxLength)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > maxLength)
        {
            throw new SalesDomainException($"Field value must not exceed {maxLength} characters.");
        }

        return trimmed;
    }
}
