using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Modules.Sales.Domain;
using OpenFlowErp.Modules.Sales.Persistence;

namespace OpenFlowErp.Modules.Sales.Application;

internal sealed class CustomerService
{
    private readonly SalesDbContext _db;

    public CustomerService(SalesDbContext db)
    {
        _db = db;
    }

    public async Task<PagedResult<CustomerDto>> GetCustomersAsync(
        string? search,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var query = _db.Customers.AsNoTracking();

        if (isActive.HasValue)
        {
            query = query.Where(c => c.IsActive == isActive.Value);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(c =>
                c.Code.ToLower().Contains(term) ||
                c.Name.ToLower().Contains(term) ||
                (c.Email != null && c.Email.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderBy(c => c.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<CustomerDto>(
            items.Select(c => c.ToDto()).ToList(),
            page,
            pageSize,
            totalCount);
    }

    public async Task<CustomerDto?> GetCustomerByIdAsync(Guid id, CancellationToken ct = default)
    {
        var customer = await _db.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, ct);

        return customer?.ToDto();
    }

    public async Task<CustomerDto> CreateCustomerAsync(CreateCustomerRequest request, CancellationToken ct = default)
    {
        var normalizedCode = request.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(normalizedCode))
        {
            var exists = await _db.Customers.AnyAsync(c => c.Code == normalizedCode, ct);
            if (exists)
            {
                throw new SalesDomainException(
                    $"A customer with code '{normalizedCode}' already exists.",
                    SalesErrorKind.Conflict);
            }
        }

        var customer = Customer.Create(
            request.Code ?? string.Empty,
            request.Name ?? string.Empty,
            request.Email,
            request.Phone,
            request.TaxId,
            request.BillingAddress,
            request.ShippingAddress,
            request.PaymentTermsDays,
            request.Notes);

        _db.Customers.Add(customer);
        await _db.SaveChangesAsync(ct);

        return customer.ToDto();
    }

    public async Task<CustomerDto> UpdateCustomerAsync(
        Guid id,
        UpdateCustomerRequest request,
        CancellationToken ct = default)
    {
        var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new SalesDomainException("Customer not found.", SalesErrorKind.NotFound);

        var normalizedCode = request.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(normalizedCode))
        {
            var duplicate = await _db.Customers.AnyAsync(c => c.Id != id && c.Code == normalizedCode, ct);
            if (duplicate)
            {
                throw new SalesDomainException(
                    $"Another customer with code '{normalizedCode}' already exists.",
                    SalesErrorKind.Conflict);
            }
        }

        customer.Update(
            request.Code ?? string.Empty,
            request.Name ?? string.Empty,
            request.Email,
            request.Phone,
            request.TaxId,
            request.BillingAddress,
            request.ShippingAddress,
            request.PaymentTermsDays,
            request.Notes);

        await _db.SaveChangesAsync(ct);
        return customer.ToDto();
    }

    public async Task DeactivateCustomerAsync(Guid id, CancellationToken ct = default)
    {
        var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new SalesDomainException("Customer not found.", SalesErrorKind.NotFound);

        customer.Deactivate();
        await _db.SaveChangesAsync(ct);
    }

    public async Task ActivateCustomerAsync(Guid id, CancellationToken ct = default)
    {
        var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new SalesDomainException("Customer not found.", SalesErrorKind.NotFound);

        customer.Activate();
        await _db.SaveChangesAsync(ct);
    }
}
