using SlineBook.Domain.Catalogs;
using SlineBook.Domain.Common;

namespace SlineBook.Domain.Tests;

public class CatalogItemTests
{
    [Fact]
    public void Create_trims_and_normalizes_code_and_search_text()
    {
        var item = CatalogItem.Create(" units ", "  kg ", " Ki-lô-gam ", "  Đơn vị khối lượng  ");

        item.CatalogType.ShouldBe("units");
        item.Code.ShouldBe("kg");
        item.CodeNormalized.ShouldBe("KG");
        item.Name.ShouldBe("Ki-lô-gam");
        item.Description.ShouldBe("Đơn vị khối lượng");
        item.IsActive.ShouldBeTrue();
        item.SearchText.ShouldBe("kg ki-lo-gam don vi khoi luong");
    }

    [Theory]
    [InlineData("", "C01", "Tên")]
    [InlineData("units", "", "Tên")]
    [InlineData("units", "C01", "")]
    public void Create_rejects_empty_required_fields(string type, string code, string name)
    {
        Should.Throw<DomainException>(() => CatalogItem.Create(type, code, name));
    }

    [Fact]
    public void Create_rejects_overlong_fields()
    {
        Should.Throw<DomainException>(() => CatalogItem.Create(new string('a', CatalogItem.TypeMaxLength + 1), "C1", "Name"));
        Should.Throw<DomainException>(() => CatalogItem.Create("units", new string('a', CatalogItem.CodeMaxLength + 1), "Name"));
        Should.Throw<DomainException>(() => CatalogItem.Create("units", "C1", new string('a', CatalogItem.NameMaxLength + 1)));
        Should.Throw<DomainException>(() => CatalogItem.Create("units", "C1", "Name", new string('a', CatalogItem.DescriptionMaxLength + 1)));
    }

    [Fact]
    public void Update_changes_fields_and_recomputes_normalized_values()
    {
        var item = CatalogItem.Create("warehouses", "k01", "Kho chính", "Kho Hà Nội");

        item.Update(" k02 ", "Kho Đà Nẵng", null, isActive: false);

        item.Code.ShouldBe("k02");
        item.CodeNormalized.ShouldBe("K02");
        item.Name.ShouldBe("Kho Đà Nẵng");
        item.Description.ShouldBeNull();
        item.IsActive.ShouldBeFalse();
        item.SearchText.ShouldBe("k02 kho da nang");
    }
}
