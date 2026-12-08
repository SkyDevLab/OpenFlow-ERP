namespace OpenFlowErp.Modules.Catalog.Application;

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record CategoryDto(
    Guid Id,
    string Name,
    string? Description,
    Guid? ParentCategoryId,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record CreateCategoryRequest(string Name, string? Description, Guid? ParentCategoryId);

public sealed record UpdateCategoryRequest(string Name, string? Description, Guid? ParentCategoryId);

public sealed record UnitOfMeasureDto(
    Guid Id,
    string Name,
    string Abbreviation,
    int Precision,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record CreateUnitOfMeasureRequest(string Name, string Abbreviation, int Precision);

public sealed record UpdateUnitOfMeasureRequest(string Name, string Abbreviation, int Precision);

public sealed record ProductDto(
    Guid Id,
    string Sku,
    string Name,
    string? Description,
    Guid CategoryId,
    Guid UnitOfMeasureId,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc);

public sealed record CreateProductRequest(
    string Sku,
    string Name,
    string? Description,
    Guid CategoryId,
    Guid UnitOfMeasureId);

public sealed record UpdateProductRequest(
    string Sku,
    string Name,
    string? Description,
    Guid CategoryId,
    Guid UnitOfMeasureId);
