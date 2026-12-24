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
