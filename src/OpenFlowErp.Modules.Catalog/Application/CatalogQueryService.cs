using Microsoft.EntityFrameworkCore;
using OpenFlowErp.Modules.Catalog.Contracts;
using OpenFlowErp.Modules.Catalog.Persistence;

namespace OpenFlowErp.Modules.Catalog.Application;

internal sealed class CatalogQueryService : ICatalogQueryService
{
    private readonly CatalogDbContext _dbContext;

    public CatalogQueryService(CatalogDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<CatalogProductSummaryDto?> GetProductByIdAsync(
        Guid productId,
        CancellationToken cancellationToken = default)
    {
        return await (from p in _dbContext.Products.AsNoTracking()
                      join u in _dbContext.UnitsOfMeasure.AsNoTracking() on p.UnitOfMeasureId equals u.Id
                      where p.Id == productId
                      select new CatalogProductSummaryDto(
                          p.Id,
                          p.Sku,
                          p.Name,
                          p.CategoryId,
                          p.UnitOfMeasureId,
                          u.Abbreviation,
                          u.Precision,
                          p.IsActive,
                          u.IsActive))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, CatalogProductSummaryDto>> GetProductsByIdsAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default)
    {
        if (productIds.Count == 0)
        {
            return new Dictionary<Guid, CatalogProductSummaryDto>();
        }

        var distinctIds = productIds.Distinct().ToList();

        var items = await (from p in _dbContext.Products.AsNoTracking()
                           join u in _dbContext.UnitsOfMeasure.AsNoTracking() on p.UnitOfMeasureId equals u.Id
                           where distinctIds.Contains(p.Id)
                           select new CatalogProductSummaryDto(
                               p.Id,
                               p.Sku,
                               p.Name,
                               p.CategoryId,
                               p.UnitOfMeasureId,
                               u.Abbreviation,
                               u.Precision,
                               p.IsActive,
                               u.IsActive))
            .ToListAsync(cancellationToken);

        return items.ToDictionary(i => i.Id);
    }
}
