using System.Text.RegularExpressions;
using OpenFlowErp.Core.Domain;

namespace OpenFlowErp.Modules.Organization.Domain;

public sealed partial class CompanyProfile : EntityBase
{
    private CompanyProfile()
    {
    }

    public CompanyProfile(
        string legalName,
        string? tradeName = null,
        string? taxId = null,
        string? email = null,
        string? phone = null,
        string? website = null,
        string? addressLine1 = null,
        string? addressLine2 = null,
        string? city = null,
        string? stateOrProvince = null,
        string? postalCode = null,
        string? countryCode = null)
    {
        Update(
            legalName,
            tradeName,
            taxId,
            email,
            phone,
            website,
            addressLine1,
            addressLine2,
            city,
            stateOrProvince,
            postalCode,
            countryCode);
        Version = 1L;
    }

    public string LegalName { get; private set; } = string.Empty;

    public string? TradeName { get; private set; }

    public string? TaxId { get; private set; }

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    public string? Website { get; private set; }

    public string? AddressLine1 { get; private set; }

    public string? AddressLine2 { get; private set; }

    public string? City { get; private set; }

    public string? StateOrProvince { get; private set; }

    public string? PostalCode { get; private set; }

    public string? CountryCode { get; private set; }

    public long Version { get; private set; }

    public void Update(
        string legalName,
        string? tradeName,
        string? taxId,
        string? email,
        string? phone,
        string? website,
        string? addressLine1,
        string? addressLine2,
        string? city,
        string? stateOrProvince,
        string? postalCode,
        string? countryCode)
    {
        if (string.IsNullOrWhiteSpace(legalName))
        {
            throw new OrganizationDomainException("Legal name is required.");
        }

        var normalizedCountry = NormalizeOptional(countryCode)?.ToUpperInvariant();
        if (normalizedCountry is not null && !CountryCodeRegex().IsMatch(normalizedCountry))
        {
            throw new OrganizationDomainException("Country code must be a 2-letter ISO 3166-1 alpha-2 code.");
        }

        LegalName = legalName.Trim();
        TradeName = NormalizeOptional(tradeName);
        TaxId = NormalizeOptional(taxId);
        Email = NormalizeOptional(email);
        Phone = NormalizeOptional(phone);
        Website = NormalizeOptional(website);
        AddressLine1 = NormalizeOptional(addressLine1);
        AddressLine2 = NormalizeOptional(addressLine2);
        City = NormalizeOptional(city);
        StateOrProvince = NormalizeOptional(stateOrProvince);
        PostalCode = NormalizeOptional(postalCode);
        CountryCode = normalizedCountry;
        Version++;
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex("^[A-Z]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex CountryCodeRegex();
}
