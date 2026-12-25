using CoiPlanner.Domain.Models;
using CoiPlanner.Domain.Services;

namespace CoiPlanner.Domain.Tests;

/// <summary>資料檔（規劃、資料瀏覽、成本、關聯圖用的名稱）和中文對照表（資源儀表板用的名稱）必須一致。</summary>
public class GameNameConsistencyTests
{
    private static readonly GameData Data = new GameDataLoader().LoadFromDirectory(Path.Combine(AppContext.BaseDirectory, "Data"));
    private static readonly GameNames Zh = GameNames.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources/names.zh.json")));

    [Fact]
    public void ProductsWithGameId_HaveTheGameChineseName()
    {
        foreach (var p in Data.Products.Where(p => p.GameId is not null))
            Assert.True(Zh.Product(p.GameId!) == p.Name, $"物品 {p.Id}：資料「{p.Name}」≠ 對照表 {p.GameId}「{Zh.Product(p.GameId!)}」");
    }

    [Fact]
    public void MachinesWithGameId_HaveTheGameChineseName()
    {
        foreach (var m in Data.Machines.Where(m => m.GameId is not null))
            Assert.True(Zh.Machine(m.GameId!) == m.Name, $"機器 {m.Id}：資料「{m.Name}」≠ 對照表 {m.GameId}「{Zh.Machine(m.GameId!)}」");
    }

    [Fact]
    public void Recipes_AllHaveUniqueEnglishNames_WithoutCjk()
    {
        // 配方是自訂的（遊戲配方名稱是「輸入 → 輸出」句式），英文介面靠 nameEn
        foreach (var r in Data.Recipes)
        {
            Assert.False(string.IsNullOrWhiteSpace(r.NameEn), $"配方 {r.Id} 缺 nameEn");
            Assert.DoesNotMatch(@"[\u3000-\u9fff\uff00-\uffef]", r.NameEn!);
        }
        var names = Data.Recipes.Select(r => r.NameEn).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
    }

    [Fact]
    public void CustomMachineEnglishNames_AreEnglish_AndOnlyForMachinesWithoutGameId()
    {
        foreach (var m in Data.Machines.Where(m => m.NameEn is not null))
        {
            Assert.Null(m.GameId);   // 有 gameId 的機器英文名稱來自對照表
            Assert.DoesNotMatch(@"[\u3000-\u9fff\uff00-\uffef]", m.NameEn!);
        }
    }

    [Fact]
    public void GameIds_AreUnique()
    {
        var products = Data.Products.Where(p => p.GameId is not null).Select(p => p.GameId).ToList();
        var machines = Data.Machines.Where(m => m.GameId is not null).Select(m => m.GameId).ToList();
        Assert.Equal(products.Count, products.Distinct().Count());
        Assert.Equal(machines.Count, machines.Distinct().Count());
    }

    [Fact]
    public void ChineseMap_HasNoSimplifiedCharacters_AndNoDuplicateProductNames()
    {
        var simplified = "氢钢铁钛铝铀废浆压态产设备级机础阶电线厂气盐热过滤剂烟囱炼统".ToHashSet();
        foreach (var name in Zh.Machines.Values)
            Assert.DoesNotContain(name, n => simplified.Contains(n));
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources/names.zh.json"));
        Assert.DoesNotContain('氢', json);
        Assert.DoesNotContain('钢', json);
        Assert.DoesNotContain('铁', json);
        Assert.DoesNotContain('废', json);
        Assert.DoesNotContain('设', json);
    }

    [Fact]
    public void ChineseMap_ProductNamesAreUnique()
    {
        // 兩個物品同名會讓以名稱反查的地方（搜尋、來源／去向標籤）分不出來
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources/names.zh.json")));
        var dup = doc.RootElement.GetProperty("products").EnumerateObject().GroupBy(p => p.Value.GetString()).Where(g => g.Count() > 1).Select(g => g.Key);
        Assert.Empty(dup);
    }
}

public class EnglishNamesTests
{
    private static readonly GameNames En = GameNames.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources/names.en.json"))).NormalizedEnglish();

    [Theory]
    [InlineData("Construction Parts II", "Construction parts II")]
    [InlineData("Maintenance II depot", "Maintenance depot II")]
    [InlineData("Microchips stage 1 a", "Microchips stage 1a")]
    [InlineData("Rotary Kiln (gas)", "Rotary kiln (gas)")]
    [InlineData("Concrete Mixer III", "Concrete mixer III")]
    [InlineData("PCB", "PCB")]
    [InlineData("MOX rod", "MOX rod")]
    [InlineData("Distillation (stage II)", "Distillation (stage II)")]
    public void Normalize_UsesSentenceCaseAndTrailingNumerals(string raw, string expected) =>
        Assert.Equal(expected, EnglishNames.Normalize(raw));

    [Fact]
    public void NormalizedEnglishMap_IsConsistent()
    {
        var all = new List<string>();
        foreach (var id in new[] { "Product_ConstructionParts", "Product_LabEquipment4", "Product_MicrochipsStage1A" })
            all.Add(En.Product(id)!);
        Assert.Equal(["Construction parts", "Lab equipment IV", "Microchips stage 1a"], all);
        Assert.Equal("Maintenance depot II", En.Machine("MaintenanceDepotT2"));
        // 配方名稱裡嵌的物品名稱跟著換
        Assert.Equal("Construction parts + Electronics → Construction parts II", En.Recipe("Cp2Assembly"));
        // 不再有 Title Case（第二個單字以後大寫開頭，縮寫與羅馬數字除外）
        foreach (var name in En.Machines.Values.Concat(new[] { En.Product("Product_VehicleParts3")! }))
            Assert.DoesNotMatch(@"^\S+ [A-Z][a-z]+", name);
    }

    [Fact]
    public void NormalizedEnglishMap_NamesAreUnique()
    {
        var machines = En.Machines.Values.ToList();
        Assert.Equal(machines.Count, machines.Distinct().Count());
    }
}
