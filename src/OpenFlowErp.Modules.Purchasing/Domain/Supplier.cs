using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Purchasing.Domain;

public sealed class Supplier : EntityBase
{
    private Supplier()
    {
    }

    private Supplier(
        string code,
        string name,
        string? contactName,
        string? email,
        string? phone,
        string? taxId,
        string? address,
        int paymentTermsDays,
        string currencyCode,
        string? notes)
    {
        SetFields(code, name, contactName, email, phone, taxId, address, paymentTermsDays, currencyCode, notes);
        IsActive = true;
        Version = 1;
    }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string? ContactName { get; private set; }

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    public string? TaxId { get; private set; }

    public string? Address { get; private set; }

    public int PaymentTermsDays { get; private set; }

    public string CurrencyCode { get; private set; } = "USD";

    public bool IsActive { get; private set; }

    public string? Notes { get; private set; }

    public long Version { get; private set; }

    public static Supplier Create(
        string code,
        string name,
        string? contactName,
        string? email,
        string? phone,
        string? taxId,
        string? address,
        int paymentTermsDays,
        string currencyCode,
        string? notes) =>
        new(code, name, contactName, email, phone, taxId, address, paymentTermsDays, currencyCode, notes);

    public void Update(
        string code,
        string name,
        string? contactName,
        string? email,
        string? phone,
        string? taxId,
        string? address,
        int paymentTermsDays,
        string currencyCode,
        string? notes)
    {
        SetFields(code, name, contactName, email, phone, taxId, address, paymentTermsDays, currencyCode, notes);
        Version++;
    }

    public void Deactivate()
    {
        if (!IsActive)
        {
            return;
        }

        IsActive = false;
        Version++;
    }

    public void Activate()
    {
        if (IsActive)
        {
            return;
        }

        IsActive = true;
        Version++;
    }

    private void SetFields(
        string code,
        string name,
        string? contactName,
        string? email,
        string? phone,
        string? taxId,
        string? address,
        int paymentTermsDays,
        string currencyCode,
        string? notes)
    {
        var normalizedCode = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalizedCode) || normalizedCode.Length > 32)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Supplier code is required and must be at most 32 characters.");
        }

        var normalizedName = (name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalizedName) || normalizedName.Length > 200)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Supplier name is required and must be at most 200 characters.");
        }

        if (paymentTermsDays < 0 || paymentTermsDays > 3650)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Payment terms days must be between 0 and 3650.");
        }

        var normalizedCurrency = string.IsNullOrWhiteSpace(currencyCode)
            ? "USD"
            : currencyCode.Trim().ToUpperInvariant();

        if (normalizedCurrency.Length != 3)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Currency code must be a 3-letter ISO code.");
        }

        Code = normalizedCode;
        Name = normalizedName;
        ContactName = TrimToNull(contactName, 150);
        Email = TrimToNull(email, 256);
        Phone = TrimToNull(phone, 50);
        TaxId = TrimToNull(taxId, 64);
        Address = TrimToNull(address, 500);
        PaymentTermsDays = paymentTermsDays;
        CurrencyCode = normalizedCurrency;
        Notes = TrimToNull(notes, 1000);
    }

    private static string? TrimToNull(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }
}
