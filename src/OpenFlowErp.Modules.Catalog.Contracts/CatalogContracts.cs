namespace OpenFlowErp.Modules.Catalog.Contracts;

public sealed record CatalogProductSummaryDto(
    Guid Id,
    string Sku,
    string Name,
    Guid CategoryId,
    Guid UnitOfMeasureId,
    string UnitAbbreviation,
    int UnitPrecision,
    bool IsActive,
    bool UnitIsActive);

public sealed record UnitPrecisionCheckResult(bool IsAllowed, string? DenialReason = null);

public interface ICatalogQueryService
{
    Task<CatalogProductSummaryDto?> GetProductByIdAsync(
        Guid productId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, CatalogProductSummaryDto>> GetProductsByIdsAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default);
}

public interface IUnitPrecisionChangeGuard
{
    Task<UnitPrecisionCheckResult> CanReducePrecisionAsync(
        Guid unitOfMeasureId,
        int newPrecision,
        IReadOnlyCollection<Guid> productIdsUsingUnit,
        CancellationToken cancellationToken = default);
}

public static class UnitPrecisionLockKey
{
    private const long DomainTag = 0x554F4D50;

    public static long FromUnitId(Guid unitOfMeasureId)
    {
        Span<byte> bytes = stackalloc byte[16];
        unitOfMeasureId.TryWriteBytes(bytes);
        var low = BitConverter.ToInt64(bytes[..8]);
        var high = BitConverter.ToInt64(bytes[8..]);
        return low ^ high ^ DomainTag;
    }
}
