using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenFlowErp.Modules.Inventory.Domain;
using OpenFlowErp.Modules.Inventory.Persistence;

namespace OpenFlowErp.Modules.Inventory.Application;

internal sealed class InventoryCatalogService
{
    private readonly InventoryDbContext _dbContext;

    public InventoryCatalogService(InventoryDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // ---- Warehouses ----

    public async Task<PagedResult<WarehouseDto>> GetWarehousesAsync(
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var query = _dbContext.Warehouses.AsNoTracking();
        if (isActive.HasValue)
        {
            query = query.Where(w => w.IsActive == isActive.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(w => w.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(w => ToDto(w))
            .ToListAsync(ct);

        return new PagedResult<WarehouseDto>(items, page, pageSize, total);
    }

    public async Task<WarehouseDto?> GetWarehouseByIdAsync(Guid id, CancellationToken ct)
    {
        var warehouse = await _dbContext.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, ct);
        return warehouse is null ? null : ToDto(warehouse);
    }

    public async Task<WarehouseDto> CreateWarehouseAsync(CreateWarehouseRequest request, CancellationToken ct)
    {
        var normalizedCode = Warehouse.NormalizeCode(request.Code);
        if (await _dbContext.Warehouses.AnyAsync(w => w.Code == normalizedCode, ct))
        {
            throw new InventoryDomainException(
                $"Warehouse with code '{normalizedCode}' already exists.",
                InventoryErrorKind.Conflict);
        }

        var warehouse = new Warehouse(request.Code, request.Name, request.Description, request.Address);
        _dbContext.Warehouses.Add(warehouse);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Warehouse with code '{normalizedCode}' already exists.",
            ct);

        return ToDto(warehouse);
    }

    public async Task<WarehouseDto> UpdateWarehouseAsync(Guid id, UpdateWarehouseRequest request, CancellationToken ct)
    {
        var warehouse = await _dbContext.Warehouses.FirstOrDefaultAsync(w => w.Id == id, ct)
            ?? throw new InventoryDomainException($"Warehouse '{id}' was not found.", InventoryErrorKind.NotFound);

        var normalizedCode = Warehouse.NormalizeCode(request.Code);
        if (await _dbContext.Warehouses.AnyAsync(w => w.Id != id && w.Code == normalizedCode, ct))
        {
            throw new InventoryDomainException(
                $"Warehouse with code '{normalizedCode}' already exists.",
                InventoryErrorKind.Conflict);
        }

        warehouse.SetCode(request.Code);
        warehouse.Update(request.Name, request.Description, request.Address);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Warehouse with code '{normalizedCode}' already exists.",
            ct);

        return ToDto(warehouse);
    }

    public async Task DeactivateWarehouseAsync(Guid id, CancellationToken ct)
    {
        var warehouse = await _dbContext.Warehouses.FirstOrDefaultAsync(w => w.Id == id, ct)
            ?? throw new InventoryDomainException($"Warehouse '{id}' was not found.", InventoryErrorKind.NotFound);

        warehouse.Deactivate();
        await _dbContext.SaveChangesAsync(ct);
    }

    // ---- Storage Locations ----

    public async Task<PagedResult<StorageLocationDto>> GetLocationsByWarehouseAsync(
        Guid warehouseId,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var query = _dbContext.StorageLocations.AsNoTracking().Where(l => l.WarehouseId == warehouseId);
        if (isActive.HasValue)
        {
            query = query.Where(l => l.IsActive == isActive.Value);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(l => l.Code)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(l => ToDto(l))
            .ToListAsync(ct);

        return new PagedResult<StorageLocationDto>(items, page, pageSize, total);
    }

    public async Task<StorageLocationDto?> GetLocationByIdAsync(Guid id, CancellationToken ct)
    {
        var location = await _dbContext.StorageLocations.AsNoTracking().FirstOrDefaultAsync(l => l.Id == id, ct);
        return location is null ? null : ToDto(location);
    }

    public async Task<StorageLocationDto> CreateLocationAsync(
        Guid warehouseId,
        CreateStorageLocationRequest request,
        CancellationToken ct)
    {
        await EnsureActiveWarehouseExistsAsync(warehouseId, ct);

        var normalizedCode = StorageLocation.NormalizeCode(request.Code);
        if (await _dbContext.StorageLocations.AnyAsync(l => l.WarehouseId == warehouseId && l.Code == normalizedCode, ct))
        {
            throw new InventoryDomainException(
                $"Storage location with code '{normalizedCode}' already exists in warehouse '{warehouseId}'.",
                InventoryErrorKind.Conflict);
        }

        if (request.ParentLocationId.HasValue)
        {
            await EnsureActiveLocationInWarehouseAsync(request.ParentLocationId.Value, warehouseId, ct);
        }

        var location = new StorageLocation(warehouseId, request.Code, request.Name, request.ParentLocationId);
        _dbContext.StorageLocations.Add(location);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Storage location with code '{normalizedCode}' already exists in warehouse '{warehouseId}'.",
            ct);

        return ToDto(location);
    }

    public async Task<StorageLocationDto> UpdateLocationAsync(
        Guid id,
        UpdateStorageLocationRequest request,
        CancellationToken ct)
    {
        var location = await _dbContext.StorageLocations.FirstOrDefaultAsync(l => l.Id == id, ct)
            ?? throw new InventoryDomainException($"Storage location '{id}' was not found.", InventoryErrorKind.NotFound);

        var normalizedCode = StorageLocation.NormalizeCode(request.Code);
        if (await _dbContext.StorageLocations.AnyAsync(
            l => l.Id != id && l.WarehouseId == location.WarehouseId && l.Code == normalizedCode, ct))
        {
            throw new InventoryDomainException(
                $"Storage location with code '{normalizedCode}' already exists in warehouse '{location.WarehouseId}'.",
                InventoryErrorKind.Conflict);
        }

        if (request.ParentLocationId.HasValue)
        {
            await EnsureActiveLocationInWarehouseAsync(request.ParentLocationId.Value, location.WarehouseId, ct);
            await EnsureNoLocationCycleAsync(id, request.ParentLocationId.Value, ct);
        }

        location.SetCode(request.Code);
        location.Update(request.Name, request.ParentLocationId);
        await SaveChangesHandlingUniqueViolationAsync(
            $"Storage location with code '{normalizedCode}' already exists in warehouse '{location.WarehouseId}'.",
            ct);

        return ToDto(location);
    }

    public async Task DeactivateLocationAsync(Guid id, CancellationToken ct)
    {
        var location = await _dbContext.StorageLocations.FirstOrDefaultAsync(l => l.Id == id, ct)
            ?? throw new InventoryDomainException($"Storage location '{id}' was not found.", InventoryErrorKind.NotFound);

        location.Deactivate();
        await _dbContext.SaveChangesAsync(ct);
    }

    // ---- Validation & Mapping Helpers ----

    private async Task EnsureActiveWarehouseExistsAsync(Guid warehouseId, CancellationToken ct)
    {
        var warehouse = await _dbContext.Warehouses.AsNoTracking().FirstOrDefaultAsync(w => w.Id == warehouseId, ct)
            ?? throw new InventoryDomainException($"Warehouse '{warehouseId}' was not found.", InventoryErrorKind.NotFound);

        if (!warehouse.IsActive)
        {
            throw new InventoryDomainException($"Warehouse '{warehouse.Code}' is inactive.");
        }
    }

    private async Task EnsureActiveLocationInWarehouseAsync(Guid locationId, Guid warehouseId, CancellationToken ct)
    {
        var location = await _dbContext.StorageLocations.AsNoTracking().FirstOrDefaultAsync(l => l.Id == locationId, ct)
            ?? throw new InventoryDomainException($"Storage location '{locationId}' was not found.", InventoryErrorKind.NotFound);

        if (location.WarehouseId != warehouseId)
        {
            throw new InventoryDomainException(
                $"Storage location '{location.Code}' does not belong to warehouse '{warehouseId}'.");
        }

        if (!location.IsActive)
        {
            throw new InventoryDomainException($"Storage location '{location.Code}' is inactive.");
        }
    }

    private async Task EnsureNoLocationCycleAsync(Guid locationId, Guid parentId, CancellationToken ct)
    {
        var currentId = (Guid?)parentId;
        var visited = new HashSet<Guid> { locationId };

        while (currentId.HasValue)
        {
            if (!visited.Add(currentId.Value))
            {
                throw new InventoryDomainException("Storage location hierarchy cannot contain a cycle.");
            }

            currentId = await _dbContext.StorageLocations.AsNoTracking()
                .Where(l => l.Id == currentId.Value)
                .Select(l => l.ParentLocationId)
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
            throw new InventoryDomainException(conflictMessage, InventoryErrorKind.Conflict);
        }
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        if (ex.InnerException is PostgresException pgEx)
        {
            return pgEx.SqlState == PostgresErrorCodes.UniqueViolation;
        }

        if (ex.InnerException is SqliteException sqliteEx)
        {
            return sqliteEx.SqliteErrorCode == 19 && sqliteEx.SqliteExtendedErrorCode is 2067 or 1555;
        }

        return false;
    }

    private static WarehouseDto ToDto(Warehouse w) =>
        new(w.Id, w.Code, w.Name, w.Description, w.Address, w.IsActive, w.CreatedAtUtc, w.UpdatedAtUtc);

    private static StorageLocationDto ToDto(StorageLocation l) =>
        new(l.Id, l.WarehouseId, l.Code, l.Name, l.ParentLocationId, l.IsActive, l.CreatedAtUtc, l.UpdatedAtUtc);
}
