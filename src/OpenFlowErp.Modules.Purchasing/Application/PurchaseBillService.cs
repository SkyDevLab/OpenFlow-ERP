using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Modules.Accounting.Contracts;
using OpenFlowErp.Modules.Catalog.Contracts;
using OpenFlowErp.Modules.Organization.Contracts;
using OpenFlowErp.Modules.Purchasing.Domain;
using OpenFlowErp.Modules.Purchasing.Persistence;

namespace OpenFlowErp.Modules.Purchasing.Application;

internal sealed class PurchaseBillService
{
    private readonly PurchasingDbContext _dbContext;
    private readonly IModuleTransactionCoordinator _transactionCoordinator;
    private readonly IAccountingQueryService _accountingQueryService;
    private readonly IAccountingPostingService _accountingPostingService;
    private readonly ICatalogQueryService _catalogQueryService;
    private readonly IOrganizationQueryService _organizationQueryService;
    private readonly INumberSequenceService _numberSequenceService;
    private readonly TimeProvider _timeProvider;

    public PurchaseBillService(
        PurchasingDbContext dbContext,
        IModuleTransactionCoordinator transactionCoordinator,
        IAccountingQueryService accountingQueryService,
        IAccountingPostingService accountingPostingService,
        ICatalogQueryService catalogQueryService,
        IOrganizationQueryService organizationQueryService,
        INumberSequenceService numberSequenceService,
        TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _transactionCoordinator = transactionCoordinator;
        _accountingQueryService = accountingQueryService;
        _accountingPostingService = accountingPostingService;
        _catalogQueryService = catalogQueryService;
        _organizationQueryService = organizationQueryService;
        _numberSequenceService = numberSequenceService;
        _timeProvider = timeProvider;
    }

    public async Task<PagedResult<PurchaseBillSummaryDto>> GetBillsAsync(
        Guid? supplierId,
        Guid? purchaseOrderId,
        PurchaseBillStatus? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = _dbContext.PurchaseBills.AsNoTracking().AsQueryable();

        if (supplierId.HasValue)
        {
            query = query.Where(b => b.SupplierId == supplierId.Value);
        }

        if (purchaseOrderId.HasValue)
        {
            query = query.Where(b => b.PurchaseOrderId == purchaseOrderId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(b => b.Status == status.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(b =>
                b.BillNumber.ToLower().Contains(term) ||
                b.SupplierName.ToLower().Contains(term) ||
                b.SupplierInvoiceNumber.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(b => b.BillDate)
            .ThenByDescending(b => b.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(b => new PurchaseBillSummaryDto(
                b.Id,
                b.BillNumber,
                b.SupplierId,
                b.SupplierName,
                b.PurchaseOrderId,
                b.GoodsReceiptId,
                b.SupplierInvoiceNumber,
                b.BillDate,
                b.DueDate,
                b.CurrencyCode,
                b.Status,
                b.Subtotal,
                b.DiscountTotal,
                b.TaxTotal,
                b.GrandTotal,
                b.PaidAmount,
                b.OutstandingAmount,
                b.PostedJournalId,
                b.PostedJournalNumber,
                b.Lines.Count,
                b.CreatedAtUtc,
                b.PostedAtUtc))
            .ToListAsync(ct);

        return new PagedResult<PurchaseBillSummaryDto>(items, page, pageSize, totalCount);
    }

    public async Task<PurchaseBillDto?> GetBillByIdAsync(Guid id, CancellationToken ct = default)
    {
        var bill = await _dbContext.PurchaseBills
            .AsNoTracking()
            .Include(b => b.Lines)
            .FirstOrDefaultAsync(b => b.Id == id, ct);

        return bill is null ? null : Map(bill);
    }

    public async Task<PurchaseBillDto> CreateBillFromOrderAsync(
        Guid purchaseOrderId,
        CreatePurchaseBillFromOrderRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var order = await _dbContext.PurchaseOrders
            .Include(o => o.Lines)
            .FirstOrDefaultAsync(o => o.Id == purchaseOrderId, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Purchase order {purchaseOrderId} was not found.");

        if (order.Status is PurchaseOrderStatus.Draft or PurchaseOrderStatus.Cancelled)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Cannot create a bill for purchase order {order.OrderNumber} in status {order.Status}.");
        }

        if (request.GoodsReceiptId.HasValue)
        {
            var receiptBelongsToOrder = await _dbContext.GoodsReceipts
                .AsNoTracking()
                .AnyAsync(r => r.Id == request.GoodsReceiptId.Value && r.PurchaseOrderId == order.Id, ct);

            if (!receiptBelongsToOrder)
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.NotFound,
                    $"Goods receipt {request.GoodsReceiptId.Value} was not found for purchase order {order.OrderNumber}.");
            }
        }

        var supplier = await _dbContext.Suppliers
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == order.SupplierId, ct);

        var normalizedInvoiceNumber = PurchaseBill.NormalizeSupplierInvoiceNumber(request.SupplierInvoiceNumber);
        await EnsureUniqueSupplierInvoiceAsync(order.SupplierId, order.SupplierName, normalizedInvoiceNumber, ct);

        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Purchase bill must contain at least one line.");
        }

        var billLines = new List<PurchaseBillLineInputData>(request.Lines.Count);
        foreach (var item in request.Lines)
        {
            var poLine = order.Lines.FirstOrDefault(l => l.Id == item.PurchaseOrderLineId)
                ?? throw new PurchasingDomainException(
                    PurchasingErrorKind.NotFound,
                    $"Purchase order line {item.PurchaseOrderLineId} was not found on order {order.OrderNumber}.");

            if (item.GoodsReceiptLineId.HasValue)
            {
                var grnLineQuery = _dbContext.GoodsReceiptLines
                    .AsNoTracking()
                    .Where(gl => gl.Id == item.GoodsReceiptLineId.Value && gl.PurchaseOrderLineId == poLine.Id);

                if (request.GoodsReceiptId.HasValue)
                {
                    grnLineQuery = grnLineQuery.Where(gl => gl.GoodsReceiptId == request.GoodsReceiptId.Value);
                }

                if (!await grnLineQuery.AnyAsync(ct))
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.NotFound,
                        $"Goods receipt line {item.GoodsReceiptLineId.Value} does not match purchase order line {poLine.Id}.");
                }
            }

            poLine.RecordBilled(item.Quantity);

            billLines.Add(new PurchaseBillLineInputData(
                poLine.Id,
                item.GoodsReceiptLineId,
                poLine.ProductId,
                poLine.ProductSku,
                poLine.ProductName,
                poLine.UnitAbbreviation,
                item.Quantity,
                item.UnitPrice ?? poLine.UnitPrice,
                item.DiscountAmount,
                item.TaxRatePercent ?? poLine.TaxRatePercent,
                item.ExpenseAccountCode));
        }

        var dueDate = request.DueDate ?? request.BillDate.AddDays(supplier?.PaymentTermsDays ?? 30);
        var billNumber = await AllocateBillNumberAsync(request.BillDate, ct);

        var bill = PurchaseBill.Create(
            billNumber,
            order.SupplierId,
            order.SupplierName,
            order.Id,
            request.GoodsReceiptId,
            normalizedInvoiceNumber,
            request.BillDate,
            dueDate,
            order.CurrencyCode,
            request.PayableAccountCode,
            request.TaxAccountCode,
            request.Notes,
            billLines);

        _dbContext.PurchaseBills.Add(bill);
        await _dbContext.SaveChangesAsync(ct);

        return Map(bill);
    }

    public async Task<PurchaseBillDto> CreateBillAsync(
        CreatePurchaseBillRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var supplier = await _dbContext.Suppliers
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.SupplierId, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Supplier {request.SupplierId} was not found.");

        if (!supplier.IsActive)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Supplier '{supplier.Code} - {supplier.Name}' is inactive.");
        }

        var normalizedInvoiceNumber = PurchaseBill.NormalizeSupplierInvoiceNumber(request.SupplierInvoiceNumber);
        await EnsureUniqueSupplierInvoiceAsync(supplier.Id, supplier.Name, normalizedInvoiceNumber, ct);

        if (request.Lines is null || request.Lines.Count == 0)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Purchase bill must contain at least one line.");
        }

        PurchaseOrder? linkedOrder = null;
        if (request.PurchaseOrderId.HasValue)
        {
            linkedOrder = await _dbContext.PurchaseOrders
                .Include(o => o.Lines)
                .FirstOrDefaultAsync(o => o.Id == request.PurchaseOrderId.Value, ct)
                ?? throw new PurchasingDomainException(
                    PurchasingErrorKind.NotFound,
                    $"Purchase order {request.PurchaseOrderId.Value} was not found.");

            if (linkedOrder.SupplierId != supplier.Id)
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Conflict,
                    $"Purchase order {linkedOrder.OrderNumber} belongs to a different supplier.");
            }

            if (linkedOrder.Status is PurchaseOrderStatus.Draft or PurchaseOrderStatus.Cancelled)
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Conflict,
                    $"Cannot create a bill for purchase order {linkedOrder.OrderNumber} in status {linkedOrder.Status}.");
            }
        }

        if (request.GoodsReceiptId.HasValue)
        {
            var receiptInfo = await (
                from r in _dbContext.GoodsReceipts.AsNoTracking()
                join o in _dbContext.PurchaseOrders.AsNoTracking() on r.PurchaseOrderId equals o.Id
                where r.Id == request.GoodsReceiptId.Value
                select new { r.Id, r.PurchaseOrderId, o.SupplierId })
                .FirstOrDefaultAsync(ct)
                ?? throw new PurchasingDomainException(
                    PurchasingErrorKind.NotFound,
                    $"Goods receipt {request.GoodsReceiptId.Value} was not found.");

            if (receiptInfo.SupplierId != supplier.Id)
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Conflict,
                    $"Goods receipt {request.GoodsReceiptId.Value} belongs to a different supplier.");
            }

            if (request.PurchaseOrderId.HasValue && receiptInfo.PurchaseOrderId != request.PurchaseOrderId.Value)
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Conflict,
                    $"Goods receipt {request.GoodsReceiptId.Value} does not belong to purchase order {linkedOrder!.OrderNumber}.");
            }
        }

        var poLineIds = request.Lines
            .Where(l => l.PurchaseOrderLineId.HasValue)
            .Select(l => l.PurchaseOrderLineId!.Value)
            .Distinct()
            .ToArray();

        Dictionary<Guid, PurchaseOrderLine> poLinesById = new();
        Dictionary<Guid, PurchaseOrder> poById = new();
        if (poLineIds.Length > 0)
        {
            if (linkedOrder is not null)
            {
                poLinesById = linkedOrder.Lines.ToDictionary(l => l.Id);
                poById[linkedOrder.Id] = linkedOrder;
            }
            else
            {
                var loadedPoLines = await _dbContext.PurchaseOrderLines
                    .Where(l => poLineIds.Contains(l.Id))
                    .ToListAsync(ct);
                poLinesById = loadedPoLines.ToDictionary(l => l.Id);

                var orderIds = loadedPoLines.Select(l => l.PurchaseOrderId).Distinct().ToArray();
                if (orderIds.Length > 0)
                {
                    poById = await _dbContext.PurchaseOrders
                        .AsNoTracking()
                        .Where(o => orderIds.Contains(o.Id))
                        .ToDictionaryAsync(o => o.Id, ct);
                }
            }
        }

        var grnLineIds = request.Lines
            .Where(l => l.GoodsReceiptLineId.HasValue)
            .Select(l => l.GoodsReceiptLineId!.Value)
            .Distinct()
            .ToArray();

        var grnLinesById = grnLineIds.Length == 0
            ? new Dictionary<Guid, (GoodsReceiptLine Line, Guid PurchaseOrderId, Guid SupplierId)>()
            : (await (
                from gl in _dbContext.GoodsReceiptLines.AsNoTracking()
                join r in _dbContext.GoodsReceipts.AsNoTracking() on gl.GoodsReceiptId equals r.Id
                join o in _dbContext.PurchaseOrders.AsNoTracking() on r.PurchaseOrderId equals o.Id
                where grnLineIds.Contains(gl.Id)
                select new { Line = gl, r.PurchaseOrderId, o.SupplierId })
                .ToListAsync(ct))
                .ToDictionary(x => x.Line.Id, x => (x.Line, x.PurchaseOrderId, x.SupplierId));

        var productIds = request.Lines.Select(l => l.ProductId).Distinct().ToArray();
        var products = await _catalogQueryService.GetProductsByIdsAsync(productIds, ct);

        var billLines = new List<PurchaseBillLineInputData>(request.Lines.Count);
        foreach (var item in request.Lines)
        {
            if (!products.TryGetValue(item.ProductId, out var product))
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.NotFound,
                    $"Product {item.ProductId} was not found in catalog.");
            }

            if (!product.IsActive || !product.UnitIsActive)
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Conflict,
                    $"Product '{product.Sku} - {product.Name}' or its unit of measure is inactive.");
            }

            if (item.PurchaseOrderLineId.HasValue)
            {
                if (!poLinesById.TryGetValue(item.PurchaseOrderLineId.Value, out var poLine))
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.NotFound,
                        $"Purchase order line {item.PurchaseOrderLineId.Value} was not found.");
                }

                if (!poById.TryGetValue(poLine.PurchaseOrderId, out var po))
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.NotFound,
                        $"Purchase order {poLine.PurchaseOrderId} was not found.");
                }

                if (po.SupplierId != supplier.Id)
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.Conflict,
                        $"Purchase order line {item.PurchaseOrderLineId.Value} belongs to a different supplier.");
                }

                if (request.PurchaseOrderId.HasValue && po.Id != request.PurchaseOrderId.Value)
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.Conflict,
                        $"Purchase order line {item.PurchaseOrderLineId.Value} does not belong to purchase order {request.PurchaseOrderId.Value}.");
                }

                if (item.ProductId != poLine.ProductId)
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.Validation,
                        $"Bill line product {item.ProductId} does not match purchase order line product {poLine.ProductId}.");
                }

                poLine.RecordBilled(item.Quantity);
            }

            if (item.GoodsReceiptLineId.HasValue)
            {
                if (!grnLinesById.TryGetValue(item.GoodsReceiptLineId.Value, out var grnInfo))
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.NotFound,
                        $"Goods receipt line {item.GoodsReceiptLineId.Value} was not found.");
                }

                if (grnInfo.SupplierId != supplier.Id)
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.Conflict,
                        $"Goods receipt line {item.GoodsReceiptLineId.Value} belongs to a different supplier.");
                }

                if (request.GoodsReceiptId.HasValue && grnInfo.Line.GoodsReceiptId != request.GoodsReceiptId.Value)
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.Conflict,
                        $"Goods receipt line {item.GoodsReceiptLineId.Value} does not belong to goods receipt {request.GoodsReceiptId.Value}.");
                }

                if (request.PurchaseOrderId.HasValue && grnInfo.PurchaseOrderId != request.PurchaseOrderId.Value)
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.Conflict,
                        $"Goods receipt line {item.GoodsReceiptLineId.Value} does not belong to purchase order {request.PurchaseOrderId.Value}.");
                }

                if (item.PurchaseOrderLineId.HasValue && grnInfo.Line.PurchaseOrderLineId != item.PurchaseOrderLineId.Value)
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.Conflict,
                        $"Goods receipt line {item.GoodsReceiptLineId.Value} does not match purchase order line {item.PurchaseOrderLineId.Value}.");
                }

                if (grnInfo.Line.ProductId != item.ProductId)
                {
                    throw new PurchasingDomainException(
                        PurchasingErrorKind.Validation,
                        $"Bill line product {item.ProductId} does not match goods receipt line product {grnInfo.Line.ProductId}.");
                }
            }

            billLines.Add(new PurchaseBillLineInputData(
                item.PurchaseOrderLineId,
                item.GoodsReceiptLineId,
                product.Id,
                product.Sku,
                product.Name,
                product.UnitAbbreviation,
                item.Quantity,
                item.UnitPrice,
                item.DiscountAmount,
                item.TaxRatePercent,
                item.ExpenseAccountCode));
        }

        var dueDate = request.DueDate ?? request.BillDate.AddDays(supplier.PaymentTermsDays);
        var currencyCode = string.IsNullOrWhiteSpace(request.CurrencyCode)
            ? supplier.CurrencyCode
            : request.CurrencyCode;
        var billNumber = await AllocateBillNumberAsync(request.BillDate, ct);

        var bill = PurchaseBill.Create(
            billNumber,
            supplier.Id,
            supplier.Name,
            request.PurchaseOrderId,
            request.GoodsReceiptId,
            normalizedInvoiceNumber,
            request.BillDate,
            dueDate,
            currencyCode,
            request.PayableAccountCode,
            request.TaxAccountCode,
            request.Notes,
            billLines);

        _dbContext.PurchaseBills.Add(bill);
        await _dbContext.SaveChangesAsync(ct);

        return Map(bill);
    }

    public async Task<PurchaseBillDto> SubmitBillAsync(Guid id, CancellationToken ct = default)
    {
        var bill = await _dbContext.PurchaseBills
            .Include(b => b.Lines)
            .FirstOrDefaultAsync(b => b.Id == id, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Purchase bill {id} was not found.");

        bill.Submit(_timeProvider.GetUtcNow());
        await _dbContext.SaveChangesAsync(ct);

        return Map(bill);
    }

    public async Task<PurchaseBillDto> CancelBillAsync(Guid id, CancellationToken ct = default)
    {
        var bill = await _dbContext.PurchaseBills
            .Include(b => b.Lines)
            .FirstOrDefaultAsync(b => b.Id == id, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Purchase bill {id} was not found.");

        bill.Cancel(_timeProvider.GetUtcNow());

        var poLineIds = bill.Lines
            .Where(l => l.PurchaseOrderLineId.HasValue)
            .Select(l => l.PurchaseOrderLineId!.Value)
            .Distinct()
            .ToArray();

        if (poLineIds.Length > 0)
        {
            var poLines = await _dbContext.PurchaseOrderLines
                .Where(l => poLineIds.Contains(l.Id))
                .ToDictionaryAsync(l => l.Id, ct);

            foreach (var line in bill.Lines)
            {
                if (line.PurchaseOrderLineId.HasValue &&
                    poLines.TryGetValue(line.PurchaseOrderLineId.Value, out var poLine))
                {
                    poLine.ReleaseBilled(line.Quantity);
                }
            }
        }

        await _dbContext.SaveChangesAsync(ct);
        return Map(bill);
    }

    public async Task<PurchaseBillDto> PostBillAsync(
        Guid id,
        string? idempotencyKey,
        PostPurchaseBillRequest? request,
        CancellationToken ct = default)
    {
        var bill = await _dbContext.PurchaseBills
            .Include(b => b.Lines)
            .FirstOrDefaultAsync(b => b.Id == id, ct)
            ?? throw new PurchasingDomainException(
                PurchasingErrorKind.NotFound,
                $"Purchase bill {id} was not found.");

        if (bill.Status == PurchaseBillStatus.Posted && !string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return (await GetBillByIdAsync(bill.Id, ct))!;
        }

        bill.EnsureCanPost();

        var companySettings = await _organizationQueryService.GetCompanySettingsAsync(ct);
        if (companySettings is not null &&
            !string.Equals(bill.CurrencyCode, companySettings.BaseCurrencyCode, StringComparison.OrdinalIgnoreCase))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Purchase bill {bill.BillNumber} currency '{bill.CurrencyCode}' does not match company base currency '{companySettings.BaseCurrencyCode}'.");
        }

        if (bill.GrandTotal <= 0m)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                $"Purchase bill {bill.BillNumber} must have a grand total greater than zero to post.");
        }

        var payableAccountCode = string.IsNullOrWhiteSpace(request?.PayableAccountCode)
            ? bill.PayableAccountCode
            : request.PayableAccountCode;

        if (string.IsNullOrWhiteSpace(payableAccountCode))
        {
            var apControl = await _accountingQueryService.GetControlAccountAsync("AccountsPayable", ct);
            if (apControl is null || !apControl.IsActive || !apControl.IsPostable)
            {
                throw new PurchasingDomainException(
                    PurchasingErrorKind.Conflict,
                    "No active postable AccountsPayable control account is configured in Accounting.");
            }

            payableAccountCode = apControl.Code;
        }
        else
        {
            payableAccountCode = payableAccountCode.Trim().ToUpperInvariant();
        }

        var taxAccountCode = string.IsNullOrWhiteSpace(request?.TaxAccountCode)
            ? bill.TaxAccountCode
            : request.TaxAccountCode;

        if (bill.TaxTotal > 0m && string.IsNullOrWhiteSpace(taxAccountCode))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Validation,
                "Tax account code is required when tax total is greater than zero.");
        }

        var postingDate = request?.PostingDate ?? bill.BillDate;
        var period = await _organizationQueryService.GetFiscalPeriodForDateAsync(postingDate, ct);
        if (period is not null && !string.Equals(period.Status, "Open", StringComparison.OrdinalIgnoreCase))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Fiscal period '{period.Name}' for posting date {postingDate:yyyy-MM-dd} is {period.Status} and does not allow posting.");
        }

        var journalLines = new List<PostJournalLineCommand>();

        foreach (var group in bill.Lines
            .GroupBy(l => l.ExpenseAccountCode, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var amount = decimal.Round(group.Sum(l => l.LineSubtotal), 4, MidpointRounding.AwayFromZero);
            if (amount > 0m)
            {
                journalLines.Add(new PostJournalLineCommand(
                    group.Key,
                    Debit: amount,
                    Credit: 0m,
                    Description: $"Purchase bill {bill.BillNumber} - {group.Key}"));
            }
        }

        if (bill.TaxTotal > 0m)
        {
            journalLines.Add(new PostJournalLineCommand(
                taxAccountCode!.Trim().ToUpperInvariant(),
                Debit: bill.TaxTotal,
                Credit: 0m,
                Description: $"Input tax - {bill.BillNumber}"));
        }

        journalLines.Add(new PostJournalLineCommand(
            payableAccountCode,
            Debit: 0m,
            Credit: bill.GrandTotal,
            Description: $"Accounts payable - {bill.SupplierName} ({bill.SupplierInvoiceNumber})"));

        var effectiveIdempotencyKey = $"purchase-bill-post:{bill.Id}";

        var now = _timeProvider.GetUtcNow();

        await using var transaction = await _transactionCoordinator.BeginTransactionAsync(ct);

        var journal = await _accountingPostingService.PostJournalAsync(
            effectiveIdempotencyKey,
            new PostJournalCommand(
                postingDate,
                string.IsNullOrWhiteSpace(request?.Notes)
                    ? $"Purchase Bill {bill.BillNumber} ({bill.SupplierInvoiceNumber}) - {bill.SupplierName}"
                    : request.Notes.Trim(),
                "Purchasing",
                "PurchaseBill",
                bill.Id,
                bill.BillNumber,
                journalLines),
            ct);

        bill.MarkPosted(
            payableAccountCode,
            taxAccountCode,
            journal.JournalEntryId,
            journal.JournalNumber,
            now);

        await _dbContext.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return Map(bill);
    }

    private async Task EnsureUniqueSupplierInvoiceAsync(
        Guid supplierId,
        string supplierName,
        string normalizedInvoiceNumber,
        CancellationToken ct)
    {
        var duplicate = await _dbContext.PurchaseBills
            .AsNoTracking()
            .AnyAsync(b =>
                b.SupplierId == supplierId &&
                b.SupplierInvoiceNumber == normalizedInvoiceNumber &&
                b.Status != PurchaseBillStatus.Cancelled, ct);

        if (duplicate)
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"Supplier invoice number '{normalizedInvoiceNumber}' already exists for supplier '{supplierName}'.");
        }
    }

    private async Task<string> AllocateBillNumberAsync(DateOnly billDate, CancellationToken ct)
    {
        try
        {
            var allocated = await _numberSequenceService.AllocateNextAsync("PBILL", billDate, ct);
            return allocated.FormattedNumber;
        }
        catch
        {
            return $"PBILL-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
        }
    }

    internal static PurchaseBillDto Map(PurchaseBill b) =>
        new(
            b.Id,
            b.BillNumber,
            b.SupplierId,
            b.SupplierName,
            b.PurchaseOrderId,
            b.GoodsReceiptId,
            b.SupplierInvoiceNumber,
            b.BillDate,
            b.DueDate,
            b.CurrencyCode,
            b.Notes,
            b.PayableAccountCode,
            b.TaxAccountCode,
            b.Status,
            b.Subtotal,
            b.DiscountTotal,
            b.TaxTotal,
            b.GrandTotal,
            b.PaidAmount,
            b.OutstandingAmount,
            b.PostedJournalId,
            b.PostedJournalNumber,
            b.CreatedAtUtc,
            b.UpdatedAtUtc,
            b.SubmittedAtUtc,
            b.PostedAtUtc,
            b.CancelledAtUtc,
            b.Lines
                .OrderBy(l => l.LineNumber)
                .Select(l => new PurchaseBillLineDto(
                    l.Id,
                    l.LineNumber,
                    l.PurchaseOrderLineId,
                    l.GoodsReceiptLineId,
                    l.ProductId,
                    l.ProductSku,
                    l.ProductName,
                    l.UnitAbbreviation,
                    l.Quantity,
                    l.UnitPrice,
                    l.DiscountAmount,
                    l.TaxRatePercent,
                    l.LineSubtotal,
                    l.TaxAmount,
                    l.LineTotal,
                    l.ExpenseAccountCode))
                .ToList());
}
