using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Modules.Catalog.Contracts;
using OpenFlowErp.Modules.Organization.Contracts;
using OpenFlowErp.Modules.Sales.Domain;
using OpenFlowErp.Modules.Sales.Persistence;

namespace OpenFlowErp.Modules.Sales.Application;

internal sealed class QuotationService
{
    private readonly SalesDbContext _db;
    private readonly ICatalogQueryService _catalogQuery;
    private readonly IOrganizationQueryService _organizationQuery;
    private readonly INumberSequenceService _numberSequences;
    private readonly IModuleTransactionCoordinator _transactionCoordinator;
    private readonly TimeProvider _timeProvider;

    public QuotationService(
        SalesDbContext db,
        ICatalogQueryService catalogQuery,
        IOrganizationQueryService organizationQuery,
        INumberSequenceService numberSequences,
        IModuleTransactionCoordinator transactionCoordinator,
        TimeProvider timeProvider)
    {
        _db = db;
        _catalogQuery = catalogQuery;
        _organizationQuery = organizationQuery;
        _numberSequences = numberSequences;
        _transactionCoordinator = transactionCoordinator;
        _timeProvider = timeProvider;
    }

    public async Task<PagedResult<SalesQuotationSummaryDto>> GetQuotationsAsync(
        Guid? customerId,
        QuotationStatus? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var query = _db.Quotations.AsNoTracking();

        if (customerId.HasValue)
        {
            query = query.Where(q => q.CustomerId == customerId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(q => q.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(q =>
                q.QuotationNumber.ToLower().Contains(term) ||
                q.CustomerNameSnapshot.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(q => q.QuotationDate)
            .ThenByDescending(q => q.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<SalesQuotationSummaryDto>(
            items.Select(q => q.ToSummaryDto()).ToList(),
            page,
            pageSize,
            totalCount);
    }

    public async Task<SalesQuotationDetailDto?> GetQuotationByIdAsync(Guid id, CancellationToken ct = default)
    {
        var quotation = await _db.Quotations
            .AsNoTracking()
            .Include(q => q.Lines)
            .FirstOrDefaultAsync(q => q.Id == id, ct);

        return quotation?.ToDetailDto();
    }

    public async Task<SalesQuotationDetailDto> CreateQuotationAsync(
        CreateQuotationRequest request,
        CancellationToken ct = default)
    {
        var customer = await _db.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct)
            ?? throw new SalesDomainException("Customer not found.", SalesErrorKind.NotFound);

        if (!customer.IsActive)
        {
            throw new SalesDomainException("Cannot create a quotation for an inactive customer.", SalesErrorKind.Conflict);
        }

        var lineInputs = await BuildLineInputsAsync(request.Lines, ct);
        var currencyCode = await SalesDocumentHelper.ResolveCurrencyCodeAsync(_organizationQuery, request.CurrencyCode, ct);
        var quotationNumber = await SalesDocumentHelper.AllocateNumberAsync(_numberSequences, "SQ", request.QuotationDate, ct);

        var quotation = SalesQuotation.Create(
            quotationNumber,
            customer.Id,
            customer.Name,
            request.QuotationDate,
            request.ValidUntil,
            currencyCode,
            request.Notes,
            lineInputs);

        _db.Quotations.Add(quotation);
        await _db.SaveChangesAsync(ct);

        return quotation.ToDetailDto();
    }

    public async Task<SalesQuotationDetailDto> UpdateQuotationAsync(
        Guid id,
        UpdateQuotationRequest request,
        CancellationToken ct = default)
    {
        var quotation = await _db.Quotations
            .Include(q => q.Lines)
            .FirstOrDefaultAsync(q => q.Id == id, ct)
            ?? throw new SalesDomainException("Sales quotation not found.", SalesErrorKind.NotFound);

        var customer = await _db.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct)
            ?? throw new SalesDomainException("Customer not found.", SalesErrorKind.NotFound);

        var lineInputs = await BuildLineInputsAsync(request.Lines, ct);
        var currencyCode = await SalesDocumentHelper.ResolveCurrencyCodeAsync(_organizationQuery, request.CurrencyCode, ct);

        quotation.UpdateDraft(
            customer.Id,
            customer.Name,
            request.QuotationDate,
            request.ValidUntil,
            currencyCode,
            request.Notes,
            lineInputs);

        await _db.SaveChangesAsync(ct);
        return quotation.ToDetailDto();
    }

    public async Task<SalesQuotationDetailDto> SendQuotationAsync(Guid id, CancellationToken ct = default)
    {
        var quotation = await _db.Quotations
            .Include(q => q.Lines)
            .FirstOrDefaultAsync(q => q.Id == id, ct)
            ?? throw new SalesDomainException("Sales quotation not found.", SalesErrorKind.NotFound);

        quotation.MarkSent(_timeProvider.GetUtcNow());
        await _db.SaveChangesAsync(ct);
        return quotation.ToDetailDto();
    }

    public async Task<SalesQuotationDetailDto> CancelQuotationAsync(Guid id, CancellationToken ct = default)
    {
        var quotation = await _db.Quotations
            .Include(q => q.Lines)
            .FirstOrDefaultAsync(q => q.Id == id, ct)
            ?? throw new SalesDomainException("Sales quotation not found.", SalesErrorKind.NotFound);

        quotation.Cancel(_timeProvider.GetUtcNow());
        await _db.SaveChangesAsync(ct);
        return quotation.ToDetailDto();
    }

    public async Task<SalesOrderDetailDto> ConvertToSalesOrderAsync(Guid id, CancellationToken ct = default)
    {
        return await _transactionCoordinator.ExecuteInTransactionAsync(async token =>
        {
            var quotation = await _db.Quotations
                .Include(q => q.Lines)
                .FirstOrDefaultAsync(q => q.Id == id, token)
                ?? throw new SalesDomainException("Sales quotation not found.", SalesErrorKind.NotFound);

            if (quotation.Status != QuotationStatus.Sent)
            {
                throw new SalesDomainException(
                    $"Only sent quotations can be converted to a sales order (current status: '{quotation.Status}').",
                    SalesErrorKind.Conflict);
            }

            var nowUtc = _timeProvider.GetUtcNow();
            var orderDate = DateOnly.FromDateTime(nowUtc.UtcDateTime);
            var orderNumber = await SalesDocumentHelper.AllocateNumberAsync(_numberSequences, "SO", orderDate, token);

            var orderLines = quotation.Lines
                .OrderBy(l => l.LineNumber)
                .Select(l => new SalesOrderLineInput(
                    l.ProductId,
                    l.ProductSkuSnapshot,
                    l.ProductNameSnapshot,
                    l.UnitAbbreviationSnapshot,
                    l.Quantity,
                    l.UnitPrice,
                    l.TaxRatePercent,
                    l.Notes))
                .ToList();

            var order = SalesOrder.Create(
                orderNumber,
                quotation.CustomerId,
                quotation.CustomerNameSnapshot,
                quotation.Id,
                orderDate,
                quotation.ValidUntil,
                quotation.CurrencyCode,
                quotation.Notes,
                orderLines);

            quotation.MarkConverted(order.Id, nowUtc);

            _db.SalesOrders.Add(order);
            await _db.SaveChangesAsync(token);

            return order.ToDetailDto();
        }, ct);
    }

    private async Task<List<SalesQuotationLineInput>> BuildLineInputsAsync(
        IReadOnlyList<SalesDocumentLineRequest> lines,
        CancellationToken ct)
    {
        if (lines is null || lines.Count == 0)
        {
            throw new SalesDomainException("At least one line item is required.");
        }

        var productIds = lines.Select(l => l.ProductId).Where(id => id != Guid.Empty).Distinct().ToList();
        var products = await _catalogQuery.GetProductsByIdsAsync(productIds, ct);

        var result = new List<SalesQuotationLineInput>(lines.Count);
        foreach (var line in lines)
        {
            if (!products.TryGetValue(line.ProductId, out var product))
            {
                throw new SalesDomainException($"Product '{line.ProductId}' was not found.", SalesErrorKind.NotFound);
            }

            if (!product.IsActive)
            {
                throw new SalesDomainException($"Product '{product.Sku}' is inactive.", SalesErrorKind.Conflict);
            }

            result.Add(new SalesQuotationLineInput(
                product.Id,
                product.Sku,
                product.Name,
                product.UnitAbbreviation,
                line.Quantity,
                line.UnitPrice,
                line.TaxRatePercent,
                line.Notes));
        }

        return result;
    }
}
