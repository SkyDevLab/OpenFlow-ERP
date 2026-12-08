using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenFlowErp.Core.Persistence;
using OpenFlowErp.Modules.Catalog.Contracts;
using OpenFlowErp.Modules.Catalog.Domain;
using OpenFlowErp.Modules.Catalog.Persistence;

namespace OpenFlowErp.Modules.Catalog.Application;

internal sealed class CatalogService
{
    private readonly CatalogDbContext _dbContext;
    private readonly IEnumerable<IUnitPrecisionChangeGuard> _precisionGuards;
    private readonly IModuleTransactionCoordinator? _transactionCoordinator;

    public CatalogService(
        CatalogDbContext dbContext,
        IEnumerable<IUnitPrecisionChangeGuard> precisionGuards,
        IModuleTransactionCoordinator? transactionCoordinator = null)
    {
        _dbContext = dbContext;
        _precisionGuards = precisionGuards;
        _transactionCoordinator = transactionCoordinator;
    }

    // ---- Categories ----

    public async Task<PagedResult<CategoryDto>> GetCategoriesAsync(
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var query = _dbContext.Categories.AsNoTracking();
        if (isActive.HasValue)
        {
            query = query.Where(c => c.IsActive == isActive.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(c => c.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(c => ToDto(c))
            .ToListAsync(ct);

        return new PagedResult<CategoryDto>(items, page, pageSize, total);
    }

    public async Task<CategoryDto?> GetCategoryByIdAsync(Guid id, CancellationToken ct)
    {
        var category = await _dbContext.Categories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        return category is null ? null : ToDto(category);
    }

    public async Task<CategoryDto> CreateCategoryAsync(CreateCategoryRequest request, CancellationToken ct)
    {
        if (request.ParentCategoryId.HasValue)
        {
            await EnsureActiveCategoryExistsAsync(request.ParentCategoryId.Value, ct);
        }

        var category = new ProductCategory(request.Name, request.Description, request.ParentCategoryId);
        _dbContext.Categories.Add(category);
        await _dbContext.SaveChangesAsync(ct);

        return ToDto(category);
    }

    public async Task<CategoryDto> UpdateCategoryAsync(Guid id, UpdateCategoryRequest request, CancellationToken ct)
    {
        var category = await _dbContext.Categories.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new CatalogDomainException($"Category '{id}' was not found.", CatalogErrorKind.NotFound);

        if (request.ParentCategoryId.HasValue)
        {
            await EnsureActiveCategoryExistsAsync(request.ParentCategoryId.Value, ct);
            await EnsureNoCategoryCycleAsync(id, request.ParentCategoryId.Value, ct);
        }

        category.Update(request.Name, request.Description, request.ParentCategoryId);
        await _dbContext.SaveChangesAsync(ct);

        return ToDto(category);
    }

    public async Task DeactivateCategoryAsync(Guid id, CancellationToken ct)
    {
        var category = await _dbContext.Categories.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new CatalogDomainException($"Category '{id}' was not found.", CatalogErrorKind.NotFound);

        category.Deactivate();
        await _dbContext.SaveChangesAsync(ct);
    }

    // ---- Units of Measure ----

    public async Task<PagedResult<UnitOfMeasureDto>> GetUnitsAsync(
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var query = _dbContext.UnitsOfMeasure.AsNoTracking();
        if (isActive.HasValue)
        {
            query = query.Where(u => u.IsActive == isActive.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(u => u.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => ToDto(u))
            .ToListAsync(ct);

        return new PagedResult<UnitOfMeasureDto>(items, page, pageSize, total);
    }

    public async Task<UnitOfMeasureDto?> GetUnitByIdAsync(Guid id, CancellationToken ct)
    {
        var unit = await _dbContext.UnitsOfMeasure.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);
        return unit is null ? null : ToDto(unit);
    }

    public async Task<UnitOfMeasureDto> CreateUnitAsync(CreateUnitOfMeasureRequest request, CancellationToken ct)
    {
        var unit = new UnitOfMeasure(request.Name, request.Abbreviation, request.Precision);

        var exists = await _dbContext.UnitsOfMeasure
            .AnyAsync(u => u.Abbreviation == unit.Abbreviation, ct);
        if (exists)
        {
            throw new CatalogDomainException(
                $"Unit of measure abbreviation '{unit.Abbreviation}' already exists.",
                CatalogErrorKind.Conflict);
        }

        _dbContext.UnitsOfMeasure.Add(unit);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Unit of measure abbreviation '{unit.Abbreviation}' already exists.",
            ct);

        return ToDto(unit);
    }

    public async Task<UnitOfMeasureDto> UpdateUnitAsync(Guid id, UpdateUnitOfMeasureRequest request, CancellationToken ct)
    {
        if (_dbContext.Provider == DatabaseProvider.PostgreSQL)
        {
            if (_transactionCoordinator?.HasActiveTransaction == true)
            {
                await _dbContext.Database.ExecuteSqlRawAsync(
                    "SELECT pg_advisory_xact_lock({0})",
                    [UnitPrecisionLockKey.FromUnitId(id)],
                    ct);

                return await UpdateUnitCoreAsync(id, request, ct);
            }

            await using var transaction = await _dbContext.Database.BeginTransactionAsync(ct);
            await _dbContext.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock({0})",
                [UnitPrecisionLockKey.FromUnitId(id)],
                ct);

            var result = await UpdateUnitCoreAsync(id, request, ct);
            await transaction.CommitAsync(ct);
            return result;
        }

        return await UpdateUnitCoreAsync(id, request, ct);
    }

    private async Task<UnitOfMeasureDto> UpdateUnitCoreAsync(Guid id, UpdateUnitOfMeasureRequest request, CancellationToken ct)
    {
        var unit = await _dbContext.UnitsOfMeasure.FirstOrDefaultAsync(u => u.Id == id, ct)
            ?? throw new CatalogDomainException($"Unit of measure '{id}' was not found.", CatalogErrorKind.NotFound);

        var trimmedAbbr = request.Abbreviation?.Trim() ?? string.Empty;
        var duplicate = await _dbContext.UnitsOfMeasure
            .AnyAsync(u => u.Id != id && u.Abbreviation == trimmedAbbr, ct);
        if (duplicate)
        {
            throw new CatalogDomainException(
                $"Unit of measure abbreviation '{trimmedAbbr}' already exists.",
                CatalogErrorKind.Conflict);
        }

        if (request.Precision < unit.Precision)
        {
            var productIds = await _dbContext.Products.AsNoTracking()
                .Where(p => p.UnitOfMeasureId == id)
                .Select(p => p.Id)
                .ToListAsync(ct);

            foreach (var guard in _precisionGuards)
            {
                var check = await guard.CanReducePrecisionAsync(id, request.Precision, productIds, ct);
                if (!check.IsAllowed)
                {
                    throw new CatalogDomainException(
                        check.DenialReason ?? $"Cannot reduce unit of measure precision to {request.Precision}.",
                        CatalogErrorKind.Conflict);
                }
            }
        }

        unit.Update(request.Name, request.Abbreviation ?? string.Empty, request.Precision);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Unit of measure abbreviation '{trimmedAbbr}' already exists.",
            ct);

        return ToDto(unit);
    }

    public async Task DeactivateUnitAsync(Guid id, CancellationToken ct)
    {
        var unit = await _dbContext.UnitsOfMeasure.FirstOrDefaultAsync(u => u.Id == id, ct)
            ?? throw new CatalogDomainException($"Unit of measure '{id}' was not found.", CatalogErrorKind.NotFound);

        unit.Deactivate();
        await _dbContext.SaveChangesAsync(ct);
    }

    // ---- Products ----

    public async Task<PagedResult<ProductDto>> GetProductsAsync(
        string? search,
        Guid? categoryId,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var query = _dbContext.Products.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            query = query.Where(p => p.Sku.Contains(term) || p.Name.ToUpper().Contains(term));
        }

        if (categoryId.HasValue)
        {
            query = query.Where(p => p.CategoryId == categoryId.Value);
        }

        if (isActive.HasValue)
        {
            query = query.Where(p => p.IsActive == isActive.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(p => p.Sku)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => ToDto(p))
            .ToListAsync(ct);

        return new PagedResult<ProductDto>(items, page, pageSize, total);
    }

    public async Task<ProductDto?> GetProductByIdAsync(Guid id, CancellationToken ct)
    {
        var product = await _dbContext.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        return product is null ? null : ToDto(product);
    }

    public async Task<ProductDto> CreateProductAsync(CreateProductRequest request, CancellationToken ct)
    {
        var normalizedSku = Product.NormalizeSku(request.Sku);
        if (await _dbContext.Products.AnyAsync(p => p.Sku == normalizedSku, ct))
        {
            throw new CatalogDomainException(
                $"Product with SKU '{normalizedSku}' already exists.",
                CatalogErrorKind.Conflict);
        }

        await EnsureActiveCategoryExistsAsync(request.CategoryId, ct);
        await EnsureActiveUnitExistsAsync(request.UnitOfMeasureId, ct);

        var product = new Product(
            request.Sku,
            request.Name,
            request.CategoryId,
            request.UnitOfMeasureId,
            request.Description);

        _dbContext.Products.Add(product);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Product with SKU '{normalizedSku}' already exists.",
            ct);

        return ToDto(product);
    }

    public async Task<ProductDto> UpdateProductAsync(Guid id, UpdateProductRequest request, CancellationToken ct)
    {
        var product = await _dbContext.Products.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new CatalogDomainException($"Product '{id}' was not found.", CatalogErrorKind.NotFound);

        var normalizedSku = Product.NormalizeSku(request.Sku);
        if (await _dbContext.Products.AnyAsync(p => p.Id != id && p.Sku == normalizedSku, ct))
        {
            throw new CatalogDomainException(
                $"Product with SKU '{normalizedSku}' already exists.",
                CatalogErrorKind.Conflict);
        }

        await EnsureActiveCategoryExistsAsync(request.CategoryId, ct);
        await EnsureActiveUnitExistsAsync(request.UnitOfMeasureId, ct);

        product.SetSku(request.Sku);
        product.Update(request.Name, request.CategoryId, request.UnitOfMeasureId, request.Description);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Product with SKU '{normalizedSku}' already exists.",
            ct);

        return ToDto(product);
    }

    public async Task DeactivateProductAsync(Guid id, CancellationToken ct)
    {
        var product = await _dbContext.Products.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new CatalogDomainException($"Product '{id}' was not found.", CatalogErrorKind.NotFound);

        product.Deactivate();
        await _dbContext.SaveChangesAsync(ct);
    }

    private async Task EnsureActiveCategoryExistsAsync(Guid categoryId, CancellationToken ct)
    {
        var category = await _dbContext.Categories.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == categoryId, ct)
            ?? throw new CatalogDomainException($"Category '{categoryId}' was not found.", CatalogErrorKind.NotFound);

        if (!category.IsActive)
        {
            throw new CatalogDomainException($"Category '{category.Name}' is inactive.");
        }
    }

    private async Task EnsureActiveUnitExistsAsync(Guid unitId, CancellationToken ct)
    {
        var unit = await _dbContext.UnitsOfMeasure.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == unitId, ct)
            ?? throw new CatalogDomainException($"Unit of measure '{unitId}' was not found.", CatalogErrorKind.NotFound);

        if (!unit.IsActive)
        {
            throw new CatalogDomainException($"Unit of measure '{unit.Abbreviation}' is inactive.");
        }
    }

    private async Task EnsureNoCategoryCycleAsync(Guid categoryId, Guid parentId, CancellationToken ct)
    {
        var visited = new HashSet<Guid> { categoryId };
        Guid? currentId = parentId;

        while (currentId.HasValue)
        {
            if (!visited.Add(currentId.Value))
            {
                throw new CatalogDomainException("Category hierarchy cannot contain a cycle.");
            }

            currentId = await _dbContext.Categories.AsNoTracking()
                .Where(c => c.Id == currentId.Value)
                .Select(c => c.ParentCategoryId)
                .FirstOrDefaultAsync(ct);
        }
    }

    private async Task SaveChangesHandlingUniqueViolationAsync(string conflictMessage, CancellationToken ct)
    {
        try
        {
            await _dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new CatalogDomainException(conflictMessage, CatalogErrorKind.Conflict);
        }
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex) =>
        ex.InnerException switch
        {
            PostgresException pg => pg.SqlState == PostgresErrorCodes.UniqueViolation,
            SqliteException sq => sq.SqliteErrorCode == 19,
            _ => false
        };

    private static CategoryDto ToDto(ProductCategory c) =>
        new(c.Id, c.Name, c.Description, c.ParentCategoryId, c.IsActive, c.CreatedAtUtc, c.UpdatedAtUtc);

    private static UnitOfMeasureDto ToDto(UnitOfMeasure u) =>
        new(u.Id, u.Name, u.Abbreviation, u.Precision, u.IsActive, u.CreatedAtUtc, u.UpdatedAtUtc);

    private static ProductDto ToDto(Product p) =>
        new(p.Id, p.Sku, p.Name, p.Description, p.CategoryId, p.UnitOfMeasureId, p.IsActive, p.CreatedAtUtc, p.UpdatedAtUtc);
}
