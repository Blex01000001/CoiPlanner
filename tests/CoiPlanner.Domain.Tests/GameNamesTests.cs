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

    [Fact]
    public void CommittedChineseMap_CoversEveryProductAndIsChinese()
    {
        var names = GameNames.FromJson(Read("Resources/names.zh.json"));
        var recorded = GameApiJson.Parse<ProductListResponse>(Read("Samples/products_locked.json"));

        var missing = recorded.Products.Where(p => names.Product(p.Id) is null).Select(p => p.Id).ToList();

        Assert.True(missing.Count == 0, "中文對照表缺這些產品（遊戲更新後要重新匯出）：" + string.Join(", ", missing));
        Assert.Equal("鐵", names.Product("Product_Iron"));
        Assert.NotNull(names.Machine("CasterT2"));
    }

    [Fact]
    public void NameBook_TranslatesMachineAndRecipeNames_FromEitherLanguage()
    {
        var book = new NameBook(GameNames.FromJson(Read("Resources/names.en.json")), GameNames.FromJson(Read("Resources/names.zh.json")));
        var en = GameNames.FromJson(Read("Resources/names.en.json"));
        var zh = GameNames.FromJson(Read("Resources/names.zh.json"));

        Assert.Equal(zh.Machine("CasterT2"), book.Machine(en.Machine("CasterT2")!, chinese: true));
        Assert.Equal(en.Machine("CasterT2"), book.Machine(zh.Machine("CasterT2")!, chinese: false));
        Assert.Equal(en.Recipe("IronCasting"), book.Recipe(zh.Recipe("IronCasting")!, chinese: false));
        Assert.Equal("不在表裡的機器", book.Machine("不在表裡的機器", chinese: false));
    }

    [Fact]
    public void NameBook_Empty_ReturnsNamesUnchanged()
    {
        Assert.Equal("X", NameBook.Empty.Machine("X", chinese: true));
        Assert.Null(NameBook.Empty.Product("Product_Iron", chinese: false));
    }
}
