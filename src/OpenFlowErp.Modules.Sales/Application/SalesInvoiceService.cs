using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Modules.Accounting.Contracts;
using OpenFlowErp.Modules.Catalog.Contracts;
using OpenFlowErp.Modules.Organization.Contracts;
using OpenFlowErp.Modules.Sales.Domain;
using OpenFlowErp.Modules.Sales.Persistence;

namespace OpenFlowErp.Modules.Sales.Application;

internal sealed class SalesInvoiceService
{
    private readonly SalesDbContext _db;
    private readonly ICatalogQueryService _catalogQuery;
    private readonly IOrganizationQueryService _organizationQuery;
    private readonly INumberSequenceService _numberSequences;
    private readonly IAccountingQueryService _accountingQuery;
    private readonly IAccountingPostingService _accountingPosting;
    private readonly IModuleTransactionCoordinator _transactionCoordinator;
    private readonly TimeProvider _timeProvider;

    public SalesInvoiceService(
        SalesDbContext db,
        ICatalogQueryService catalogQuery,
        IOrganizationQueryService organizationQuery,
        INumberSequenceService numberSequences,
        IAccountingQueryService accountingQuery,
        IAccountingPostingService accountingPosting,
        IModuleTransactionCoordinator transactionCoordinator,
        TimeProvider timeProvider)
    {
        _db = db;
        _catalogQuery = catalogQuery;
        _organizationQuery = organizationQuery;
        _numberSequences = numberSequences;
        _accountingQuery = accountingQuery;
        _accountingPosting = accountingPosting;
        _transactionCoordinator = transactionCoordinator;
        _timeProvider = timeProvider;
    }

    public async Task<PagedResult<SalesInvoiceSummaryDto>> GetInvoicesAsync(
        Guid? customerId,
        Guid? salesOrderId,
        SalesInvoiceStatus? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var query = _db.SalesInvoices.AsNoTracking();

        if (customerId.HasValue)
        {
            query = query.Where(i => i.CustomerId == customerId.Value);
        }

        if (salesOrderId.HasValue)
        {
            query = query.Where(i => i.SalesOrderId == salesOrderId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(i => i.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(i =>
                i.InvoiceNumber.ToLower().Contains(term) ||
                i.CustomerNameSnapshot.ToLower().Contains(term) ||
                (i.ReferenceNumber != null && i.ReferenceNumber.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(i => i.InvoiceDate)
            .ThenByDescending(i => i.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<SalesInvoiceSummaryDto>(
            items.Select(i => i.ToSummaryDto()).ToList(),
            page,
            pageSize,
            totalCount);
    }

    public async Task<SalesInvoiceDetailDto?> GetInvoiceByIdAsync(Guid id, CancellationToken ct = default)
    {
        var invoice = await _db.SalesInvoices
            .AsNoTracking()
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.Id == id, ct);

        return invoice?.ToDetailDto();
    }

    public async Task<SalesInvoiceDetailDto> CreateInvoiceAsync(
        CreateSalesInvoiceRequest request,
        CancellationToken ct = default)
    {
        var customer = await _db.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct)
            ?? throw new SalesDomainException("Customer not found.", SalesErrorKind.NotFound);

        if (!customer.IsActive)
        {
            throw new SalesDomainException("Cannot create an invoice for an inactive customer.", SalesErrorKind.Conflict);
        }

        if (request.SalesOrderId.HasValue)
        {
            var orderExists = await _db.SalesOrders
                .AsNoTracking()
                .AnyAsync(o => o.Id == request.SalesOrderId.Value && o.CustomerId == customer.Id, ct);

            if (!orderExists)
            {
                throw new SalesDomainException(
                    "Referenced sales order was not found for this customer.",
                    SalesErrorKind.NotFound);
            }
        }

        var lineInputs = await BuildDirectLineInputsAsync(request.Lines, ct);
        var currencyCode = await SalesDocumentHelper.ResolveCurrencyCodeAsync(_organizationQuery, request.CurrencyCode, ct);
        var dueDate = request.DueDate ?? request.InvoiceDate.AddDays(Math.Max(0, customer.PaymentTermsDays));
        var invoiceNumber = await SalesDocumentHelper.AllocateNumberAsync(_numberSequences, "SINV", request.InvoiceDate, ct);

        var invoice = SalesInvoice.Create(
            invoiceNumber,
            customer.Id,
            customer.Name,
            request.SalesOrderId,
            request.InvoiceDate,
            dueDate,
            currencyCode,
            request.ReferenceNumber,
            request.Notes,
            request.ReceivableAccountCode,
            request.TaxAccountCode,
            lineInputs);

        _db.SalesInvoices.Add(invoice);
        await _db.SaveChangesAsync(ct);

        return invoice.ToDetailDto();
    }

    public async Task<SalesInvoiceDetailDto> CreateInvoiceFromOrderAsync(
        Guid salesOrderId,
        CreateSalesInvoiceFromOrderRequest request,
        CancellationToken ct = default)
    {
        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw new SalesDomainException("At least one sales order line is required to create an invoice.");
        }

        if (request.Lines.Select(l => l.SalesOrderLineId).Distinct().Count() != request.Lines.Count)
        {
            throw new SalesDomainException("Duplicate sales order line IDs are not allowed in a single invoice.");
        }

        await using var tx = await _transactionCoordinator.BeginTransactionAsync(ct);

        var order = await _db.SalesOrders
            .Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.Id == salesOrderId, ct)
            ?? throw new SalesDomainException("Sales order not found.", SalesErrorKind.NotFound);

        if (order.Status is not (SalesOrderStatus.PartiallyDelivered or SalesOrderStatus.Delivered))
        {
            throw new SalesDomainException(
                $"Invoices can only be created from PartiallyDelivered or Delivered sales orders (current status: '{order.Status}').",
                SalesErrorKind.Conflict);
        }

        var customer = await _db.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == order.CustomerId, ct)
            ?? throw new SalesDomainException("Customer not found.", SalesErrorKind.NotFound);

        // Load scalar rows and sum in memory for SQLite & PostgreSQL decimal compatibility.
        var existingInvoicedRows = await (
            from line in _db.SalesInvoiceLines.AsNoTracking()
            join inv in _db.SalesInvoices.AsNoTracking() on line.SalesInvoiceId equals inv.Id
            where inv.SalesOrderId == salesOrderId
                  && inv.Status != SalesInvoiceStatus.Cancelled
                  && line.SalesOrderLineId != null
            select new { SalesOrderLineId = line.SalesOrderLineId!.Value, line.Quantity })
            .ToListAsync(ct);

        var invoicedByOrderLine = existingInvoicedRows
            .GroupBy(x => x.SalesOrderLineId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

        var lineInputs = new List<SalesInvoiceLineInput>(request.Lines.Count);
        foreach (var lineReq in request.Lines)
        {
            var orderLine = order.Lines.FirstOrDefault(l => l.Id == lineReq.SalesOrderLineId)
                ?? throw new SalesDomainException(
                    $"Sales order line '{lineReq.SalesOrderLineId}' was not found on order '{order.OrderNumber}'.",
                    SalesErrorKind.NotFound);

            if (orderLine.QuantityDelivered <= 0m)
            {
                throw new SalesDomainException(
                    $"Cannot invoice product '{orderLine.ProductSkuSnapshot}' because no quantity has been delivered yet.",
                    SalesErrorKind.Conflict);
            }

            var alreadyInvoicedQty = invoicedByOrderLine.GetValueOrDefault(orderLine.Id, 0m);
            var billableQty = orderLine.QuantityDelivered - alreadyInvoicedQty;
            if (billableQty <= 0m)
            {
                throw new SalesDomainException(
                    $"Sales order line for '{orderLine.ProductSkuSnapshot}' has already been fully invoiced for its delivered quantity.",
                    SalesErrorKind.Conflict);
            }

            var qtyToInvoice = lineReq.Quantity ?? billableQty;
            if (qtyToInvoice <= 0m)
            {
                throw new SalesDomainException("Invoice quantity must be greater than zero.");
            }

            if (qtyToInvoice > billableQty)
            {
                throw new SalesDomainException(
                    $"Cannot invoice {qtyToInvoice} for product '{orderLine.ProductSkuSnapshot}'; only {billableQty} delivered quantity remains uninvoiced.",
                    SalesErrorKind.Conflict);
            }

            lineInputs.Add(new SalesInvoiceLineInput(
                orderLine.Id,
                orderLine.ProductId,
                orderLine.ProductSkuSnapshot,
                orderLine.ProductNameSnapshot,
                orderLine.UnitAbbreviationSnapshot,
                qtyToInvoice,
                orderLine.UnitPrice,
                lineReq.DiscountAmount,
                orderLine.TaxRatePercent,
                lineReq.RevenueAccountCode));
        }

        var dueDate = request.DueDate ?? request.InvoiceDate.AddDays(Math.Max(0, customer.PaymentTermsDays));
        var referenceNumber = string.IsNullOrWhiteSpace(request.ReferenceNumber)
            ? order.OrderNumber
            : request.ReferenceNumber;
        var invoiceNumber = await SalesDocumentHelper.AllocateNumberAsync(_numberSequences, "SINV", request.InvoiceDate, ct);

        var invoice = SalesInvoice.Create(
            invoiceNumber,
            order.CustomerId,
            order.CustomerNameSnapshot,
            order.Id,
            request.InvoiceDate,
            dueDate,
            order.CurrencyCode,
            referenceNumber,
            request.Notes,
            request.ReceivableAccountCode,
            request.TaxAccountCode,
            lineInputs);

        _db.SalesInvoices.Add(invoice);
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return invoice.ToDetailDto();
    }

    public async Task<SalesInvoiceDetailDto> SubmitInvoiceAsync(Guid id, CancellationToken ct = default)
    {
        var invoice = await _db.SalesInvoices
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.Id == id, ct)
            ?? throw new SalesDomainException("Sales invoice not found.", SalesErrorKind.NotFound);

        invoice.Submit(_timeProvider.GetUtcNow());
        await _db.SaveChangesAsync(ct);

        return invoice.ToDetailDto();
    }

    public async Task<SalesInvoiceDetailDto> PostInvoiceAsync(
        Guid id,
        string? idempotencyKey,
        PostSalesInvoiceRequest? request,
        CancellationToken ct = default)
    {
        await using var tx = await _transactionCoordinator.BeginTransactionAsync(ct);

        var invoice = await _db.SalesInvoices
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.Id == id, ct)
            ?? throw new SalesDomainException("Sales invoice not found.", SalesErrorKind.NotFound);

        if (invoice.Status == SalesInvoiceStatus.Posted && !string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return invoice.ToDetailDto();
        }

        invoice.EnsureCanPost();

        var companySettings = await _organizationQuery.GetCompanySettingsAsync(ct);
        var baseCurrency = string.IsNullOrWhiteSpace(companySettings?.BaseCurrencyCode)
            ? "USD"
            : companySettings.BaseCurrencyCode.Trim().ToUpperInvariant();
        if (!string.Equals(invoice.CurrencyCode, baseCurrency, StringComparison.OrdinalIgnoreCase))
        {
            throw new SalesDomainException(
                $"Sales invoice '{invoice.InvoiceNumber}' currency '{invoice.CurrencyCode}' does not match company base currency '{baseCurrency}'.",
                SalesErrorKind.Conflict);
        }

        var receivableAccountCode = !string.IsNullOrWhiteSpace(request?.ReceivableAccountCode)
            ? request.ReceivableAccountCode.Trim()
            : invoice.ReceivableAccountCode;

        if (string.IsNullOrWhiteSpace(receivableAccountCode))
        {
            var controlAccount = await _accountingQuery.GetControlAccountAsync("AccountsReceivable", ct)
                ?? throw new SalesDomainException(
                    "No active AccountsReceivable control account is configured and no receivable account code was provided.");

            if (!controlAccount.IsActive || !controlAccount.IsPostable)
            {
                throw new SalesDomainException(
                    $"AccountsReceivable control account '{controlAccount.Code}' is not active and postable.",
                    SalesErrorKind.Conflict);
            }

            receivableAccountCode = controlAccount.Code;
        }

        var taxAccountCode = !string.IsNullOrWhiteSpace(request?.TaxAccountCode)
            ? request.TaxAccountCode.Trim()
            : invoice.TaxAccountCode;

        if (invoice.TaxTotal > 0m && string.IsNullOrWhiteSpace(taxAccountCode))
        {
            throw new SalesDomainException("Tax account code is required when tax total is greater than zero.");
        }

        var journalLines = new List<PostJournalLineCommand>
        {
            new(
                receivableAccountCode,
                Debit: invoice.GrandTotal,
                Credit: 0m,
                Description: $"AR - {invoice.InvoiceNumber}")
        };

        var revenueGroups = invoice.Lines
            .GroupBy(l => l.RevenueAccountCode.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new
            {
                AccountCode = g.Key,
                Amount = Math.Round(g.Sum(l => l.LineSubtotal), 4, MidpointRounding.AwayFromZero)
            })
            .Where(g => g.Amount > 0m);

        foreach (var group in revenueGroups)
        {
            journalLines.Add(new PostJournalLineCommand(
                group.AccountCode,
                Debit: 0m,
                Credit: group.Amount,
                Description: $"Sales Revenue - {invoice.InvoiceNumber}"));
        }

        if (invoice.TaxTotal > 0m)
        {
            journalLines.Add(new PostJournalLineCommand(
                taxAccountCode!,
                Debit: 0m,
                Credit: invoice.TaxTotal,
                Description: $"Sales Tax - {invoice.InvoiceNumber}"));
        }

        var journalKey = $"sales-invoice-post:{invoice.Id}";
        var journal = await _accountingPosting.PostJournalAsync(
            journalKey,
            new PostJournalCommand(
                invoice.InvoiceDate,
                $"Sales Invoice {invoice.InvoiceNumber}",
                "Sales",
                "SalesInvoice",
                invoice.Id,
                invoice.InvoiceNumber,
                journalLines),
            ct);

        invoice.MarkPosted(
            receivableAccountCode,
            taxAccountCode,
            journal.JournalEntryId,
            journal.JournalNumber,
            _timeProvider.GetUtcNow());

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return invoice.ToDetailDto();
    }

    public async Task<SalesInvoiceDetailDto> CancelInvoiceAsync(Guid id, CancellationToken ct = default)
    {
        var invoice = await _db.SalesInvoices
            .Include(i => i.Lines)
            .FirstOrDefaultAsync(i => i.Id == id, ct)
            ?? throw new SalesDomainException("Sales invoice not found.", SalesErrorKind.NotFound);

        invoice.Cancel(_timeProvider.GetUtcNow());
        await _db.SaveChangesAsync(ct);

        return invoice.ToDetailDto();
    }

    private async Task<List<SalesInvoiceLineInput>> BuildDirectLineInputsAsync(
        IReadOnlyList<CreateSalesInvoiceLineRequest> lines,
        CancellationToken ct)
    {
        if (lines is null || lines.Count == 0)
        {
            throw new SalesDomainException("At least one line item is required.");
        }

        var productIds = lines.Select(l => l.ProductId).Where(id => id != Guid.Empty).Distinct().ToList();
        var products = await _catalogQuery.GetProductsByIdsAsync(productIds, ct);

        var result = new List<SalesInvoiceLineInput>(lines.Count);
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

            result.Add(new SalesInvoiceLineInput(
                SalesOrderLineId: null,
                product.Id,
                product.Sku,
                product.Name,
                product.UnitAbbreviation,
                line.Quantity,
                line.UnitPrice,
                line.DiscountAmount,
                line.TaxRatePercent,
                line.RevenueAccountCode));
        }

        return result;
    }
}
