using OpenFlowErp.Core.Security;

namespace OpenFlowErp.Modules.Catalog;

public static class CatalogPermissions
{
    public const string ModuleName = "catalog";

    public const string ProductsRead = "catalog.products.read";
    public const string ProductsCreate = "catalog.products.create";
    public const string ProductsUpdate = "catalog.products.update";
    public const string ProductsDelete = "catalog.products.delete";

    public const string CategoriesRead = "catalog.categories.read";
    public const string CategoriesCreate = "catalog.categories.create";
    public const string CategoriesUpdate = "catalog.categories.update";
    public const string CategoriesDelete = "catalog.categories.delete";

    public const string UnitsRead = "catalog.units.read";
    public const string UnitsCreate = "catalog.units.create";
    public const string UnitsUpdate = "catalog.units.update";
    public const string UnitsDelete = "catalog.units.delete";

    public static IReadOnlyCollection<PermissionDefinition> All { get; } =
    [
        new(ProductsRead, ModuleName, "Read Products", "View products and catalog details."),
        new(ProductsCreate, ModuleName, "Create Products", "Create new catalog products."),
        new(ProductsUpdate, ModuleName, "Update Products", "Update existing catalog products."),
        new(ProductsDelete, ModuleName, "Deactivate Products", "Deactivate catalog products."),
        new(CategoriesRead, ModuleName, "Read Categories", "View product categories."),
        new(CategoriesCreate, ModuleName, "Create Categories", "Create new product categories."),
        new(CategoriesUpdate, ModuleName, "Update Categories", "Update existing product categories."),
        new(CategoriesDelete, ModuleName, "Deactivate Categories", "Deactivate product categories."),
        new(UnitsRead, ModuleName, "Read Units of Measure", "View units of measure and precision."),
        new(UnitsCreate, ModuleName, "Create Units of Measure", "Create new units of measure."),
        new(UnitsUpdate, ModuleName, "Update Units of Measure", "Update existing units of measure."),
        new(UnitsDelete, ModuleName, "Deactivate Units of Measure", "Deactivate units of measure.")
    ];
}
