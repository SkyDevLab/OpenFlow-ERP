using OpenFlowErp.Modules.Organization.Contracts;

namespace OpenFlowErp.Modules.Sales.Application;

internal static class SalesDocumentHelper
{
    public static async Task<string> AllocateNumberAsync(
        INumberSequenceService numberSequences,
        string documentType,
        DateOnly? documentDate,
        CancellationToken ct)
    {
        try
        {
            var allocated = await numberSequences.AllocateNextAsync(documentType, documentDate, ct);
            if (!string.IsNullOrWhiteSpace(allocated.FormattedNumber))
            {
                return allocated.FormattedNumber;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Fallback when the number sequence for this document type is not yet configured.
        }

        var datePart = (documentDate ?? DateOnly.FromDateTime(DateTime.UtcNow)).ToString("yyyyMMdd");
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        return $"{documentType}-{datePart}-{suffix}";
    }

    public static async Task<string> ResolveCurrencyCodeAsync(
        IOrganizationQueryService organizationQuery,
        string? requestedCurrencyCode,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(requestedCurrencyCode))
        {
            return requestedCurrencyCode.Trim().ToUpperInvariant();
        }

        var settings = await organizationQuery.GetCompanySettingsAsync(ct);
        if (settings is not null && !string.IsNullOrWhiteSpace(settings.BaseCurrencyCode))
        {
            return settings.BaseCurrencyCode.Trim().ToUpperInvariant();
        }

        return "USD";
    }
}
