using CoiPlanner.Domain.Models;
using CoiPlanner.Domain.Services;

namespace CoiPlanner.Domain.Tests;

public class GameNamesTests
{
    private static string Read(string relative) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, relative));

    [Fact]
    public void FromJson_ReadsSections_AndUnknownIdsAreNull()
    {
        var names = GameNames.FromJson("""
            { "language": "en", "products": { "Product_Iron": "Iron" }, "machines": { "CasterT2": "Metal caster II" }, "recipes": { "IronCasting": "Molten iron → Iron" } }
            """);

        Assert.Equal("en", names.Language);
        Assert.Equal("Iron", names.Product("Product_Iron"));
        Assert.Equal("Metal caster II", names.Machine("CasterT2"));
        Assert.Equal("Molten iron → Iron", names.Recipe("IronCasting"));
        Assert.Null(names.Product("Product_FromANewerGame"));
    }

    [Fact]
    public void FromJson_MissingSections_AreEmpty()
    {
        var names = GameNames.FromJson("""{ "language": "en" }""");

        Assert.Equal(0, names.ProductCount);
        Assert.Null(names.Product("Product_Iron"));
        Assert.Equal(0, GameNames.Empty.ProductCount);
    }

    [Fact]
    public void CommittedEnglishMap_CoversEveryProductOfTheRecordedGame()
    {
        var names = GameNames.FromJson(Read("Resources/names.en.json"));
        var recorded = GameApiJson.Parse<ProductListResponse>(Read("Samples/products_locked.json"));

        var missing = recorded.Products.Where(p => names.Product(p.Id) is null).Select(p => p.Id).ToList();

        Assert.Equal("en", names.Language);
        Assert.True(missing.Count == 0, "英文對照表缺這些產品（遊戲更新後要重新匯出）：" + string.Join(", ", missing));
    }

    [Fact]
    public void CommittedEnglishMap_IsReallyEnglishAndNotEmpty()
    {
        var names = GameNames.FromJson(Read("Resources/names.en.json"));
        var recorded = GameApiJson.Parse<ProductListResponse>(Read("Samples/products_locked.json"));

        var english = recorded.Products.Select(p => names.Product(p.Id)!).ToList();

        Assert.All(english, n => Assert.False(string.IsNullOrWhiteSpace(n)));
        Assert.True(english.Count(n => n.Any(c => c > 127)) < english.Count * 0.05, "名稱大多不是英文：匯出時遊戲沒有切成英文？");
        Assert.Equal("Iron", names.Product("Product_Iron"));
        Assert.NotNull(names.Machine("CasterT2"));
    }
}
