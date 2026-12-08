using OpenFlowErp.Modules.Catalog.Domain;

namespace OpenFlowErp.Tests.Unit;

public sealed class CatalogDomainTests
{
    [Fact]
    public void Product_NormalizesSkuToTrimmedUppercase()
    {
        var product = new Product("  sku-001 ", "Widget", Guid.NewGuid(), Guid.NewGuid());

        Assert.Equal("SKU-001", product.Sku);
        Assert.Equal("Widget", product.Name);
        Assert.True(product.IsActive);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Product_RejectsBlankSku(string sku)
    {
        Assert.Throws<CatalogDomainException>(() =>
            new Product(sku, "Widget", Guid.NewGuid(), Guid.NewGuid()));
    }

    [Fact]
    public void Product_RejectsEmptyNameCategoryOrUnit()
    {
        Assert.Throws<CatalogDomainException>(() =>
            new Product("SKU-1", "   ", Guid.NewGuid(), Guid.NewGuid()));
        Assert.Throws<CatalogDomainException>(() =>
            new Product("SKU-1", "Widget", Guid.Empty, Guid.NewGuid()));
        Assert.Throws<CatalogDomainException>(() =>
            new Product("SKU-1", "Widget", Guid.NewGuid(), Guid.Empty));
    }

    [Fact]
    public void ProductCategory_RejectsSelfParentingAndBlankName()
    {
        Assert.Throws<CatalogDomainException>(() => new ProductCategory("  "));

        var category = new ProductCategory("Hardware");
        var ex = Assert.Throws<CatalogDomainException>(() =>
            category.Update("Hardware", null, category.Id));

        Assert.Contains("own parent", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(7)]
    public void UnitOfMeasure_RejectsOutOfRangePrecision(int precision)
    {
        Assert.Throws<CatalogDomainException>(() =>
            new UnitOfMeasure("Kilogram", "kg", precision));
    }

    [Theory]
    [InlineData("", "kg")]
    [InlineData("Kilogram", "   ")]
    public void UnitOfMeasure_RejectsBlankNameOrAbbreviation(string name, string abbreviation)
    {
        Assert.Throws<CatalogDomainException>(() =>
            new UnitOfMeasure(name, abbreviation, 2));
    }
}
