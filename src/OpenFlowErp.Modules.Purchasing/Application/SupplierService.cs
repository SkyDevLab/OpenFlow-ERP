using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Modules.Purchasing.Domain;
using OpenFlowErp.Modules.Purchasing.Persistence;

namespace OpenFlowErp.Modules.Purchasing.Application;

internal sealed class SupplierService
{
    private readonly PurchasingDbContext _dbContext;

    public SupplierService(PurchasingDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<PagedResult<SupplierDto>> GetSuppliersAsync(
        string? search,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = _dbContext.Suppliers.AsNoTracking().AsQueryable();

        if (isActive.HasValue)
        {
            query = query.Where(s => s.IsActive == isActive.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(s =>
                s.Code.ToLower().Contains(term) ||
                s.Name.ToLower().Contains(term) ||
                (s.Email != null && s.Email.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderBy(s => s.Name)
            .ThenBy(s => s.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(s => Map(s))
            .ToListAsync(ct);

        return new PagedResult<SupplierDto>(items, page, pageSize, totalCount);
    }

    public async Task<SupplierDto?> GetSupplierByIdAsync(Guid id, CancellationToken ct = default)
    {
        var supplier = await _dbContext.Suppliers
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id, ct);

        return supplier is null ? null : Map(supplier);
    }

    public async Task<SupplierDto> CreateSupplierAsync(CreateSupplierRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var normalizedCode = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        if (await _dbContext.Suppliers.AnyAsync(s => s.Code == normalizedCode, ct))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"A supplier with code '{normalizedCode}' already exists.");
        }

        var supplier = Supplier.Create(
            request.Code!,
            request.Name,
            request.ContactName,
            request.Email,
            request.Phone,
            request.TaxId,
            request.Address,
            request.PaymentTermsDays,
            request.CurrencyCode,
            request.Notes);

        _dbContext.Suppliers.Add(supplier);
        await _dbContext.SaveChangesAsync(ct);
        return Map(supplier);
    }

    public async Task<SupplierDto> UpdateSupplierAsync(
        Guid id,
        UpdateSupplierRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var supplier = await _dbContext.Suppliers.FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new PurchasingDomainException(PurchasingErrorKind.NotFound, $"Supplier {id} was not found.");

        var normalizedCode = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        if (await _dbContext.Suppliers.AnyAsync(s => s.Code == normalizedCode && s.Id != id, ct))
        {
            throw new PurchasingDomainException(
                PurchasingErrorKind.Conflict,
                $"A supplier with code '{normalizedCode}' already exists.");
        }

        supplier.Update(
            request.Code!,
            request.Name,
            request.ContactName,
            request.Email,
            request.Phone,
            request.TaxId,
            request.Address,
            request.PaymentTermsDays,
            request.CurrencyCode,
            request.Notes);

        await _dbContext.SaveChangesAsync(ct);
        return Map(supplier);
    }

    public async Task<SupplierDto> DeactivateSupplierAsync(Guid id, CancellationToken ct = default)
    {
        var supplier = await _dbContext.Suppliers.FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new PurchasingDomainException(PurchasingErrorKind.NotFound, $"Supplier {id} was not found.");

        supplier.Deactivate();
        await _dbContext.SaveChangesAsync(ct);
        return Map(supplier);
    }

    public async Task<SupplierDto> ActivateSupplierAsync(Guid id, CancellationToken ct = default)
    {
        var supplier = await _dbContext.Suppliers.FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new PurchasingDomainException(PurchasingErrorKind.NotFound, $"Supplier {id} was not found.");

        supplier.Activate();
        await _dbContext.SaveChangesAsync(ct);
        return Map(supplier);
    }

    private static SupplierDto Map(Supplier s) =>
        new(
            s.Id,
            s.Code,
            s.Name,
            s.ContactName,
            s.Email,
            s.Phone,
            s.TaxId,
            s.Address,
            s.PaymentTermsDays,
            s.CurrencyCode,
            s.IsActive,
            s.Notes,
            s.CreatedAtUtc,
            s.UpdatedAtUtc);
}
