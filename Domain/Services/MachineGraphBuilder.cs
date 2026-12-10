using CoiPlanner.Domain.Models;

namespace CoiPlanner.Domain.Services;

/// <summary>
/// 由遊戲資料建出機器關聯圖（供布局參考，不涉及數量與速率）。
/// <list type="bullet">
/// <item>機器 A 選用的配方產出物品 P，機器 B 選用的配方需要 P，就有一條 A→B（物品 P）的邊。</item>
/// <item>每台機器選用哪些配方由使用者決定（<c>selectedRecipes</c>：機器 id → 配方 id 集合）；沒列在裡面的機器視為全部配方都選用，
/// 集合是空的就表示不選任何配方（節點仍在，但沒有邊）。</item>
/// <item><c>includedMachineIds</c>：只畫這些機器（沒傳就是全部）；沒被包含的機器既不是節點，也不參與連線。</item>
/// <item>隱藏的物品（<c>hiddenProductIds</c>，例如水、蒸汽）不產生邊；背景統計值（如空氣污染）本來就不能連線，一律不產生邊。</item>
/// <item>倉庫（<c>warehouses</c>）：只存一種物品，連到產出它的機器（機器→倉庫）和需要它的機器（倉庫→機器）；
/// 倉庫的物品是使用者自己挑的，所以不受「隱藏的物品」影響，但背景統計值仍不連。有倉庫的物品，機器之間不再畫直接連線（改成經過倉庫）。
/// 同一種物品可以有多個倉庫，每個都連到所有相關的機器。</item>
/// <item>機器自己產出自己需要的物品（自我循環）不產生邊。邊與節點的順序固定（依資料順序、物品 id），結果可重現。</item>
/// </list>
/// </summary>
public static class MachineGraphBuilder
{
    /// <summary>
    /// 預設隱藏連線的物品（到處都在用，連起來會變成一團）：水、各種蒸汽、廢氣、廢料。
    /// 「電」不是物品（耗電是機器的屬性），圖上本來就沒有電的連線。清單是使用者確認的，增減前先問。
    /// </summary>
    public static IReadOnlySet<string> DefaultHiddenProductIds { get; } = new HashSet<string>
    {
        "water", "steam_high", "steam_ultra_high", "low_steam", "spent_gas", "exhaust",
        "iron_scrap", "copper_scrap", "gold_scrap",
    };

    public const string WarehouseName = "倉庫";
    public const string WarehouseCategory = "倉庫";

    public static MachineGraph Build(
        GameData data,
        IReadOnlyDictionary<string, IReadOnlySet<string>>? selectedRecipes = null,
        IReadOnlySet<string>? hiddenProductIds = null,
        IReadOnlySet<string>? includedMachineIds = null,
        IReadOnlyList<MachineGraphWarehouse>? warehouses = null)
    {
        var products = data.Products.ToDictionary(p => p.Id);
        var stored = (warehouses ?? []).Where(w => products.ContainsKey(w.ProductId) && !products[w.ProductId].Background).ToList();
        var warehoused = stored.Select(w => w.ProductId).ToHashSet();

        var recipes = data.Recipes.ToDictionary(r => r.Id);
        var background = data.Products.Where(p => p.Background).Select(p => p.Id).ToHashSet();

        // 每種物品由哪些機器產出、被哪些機器需要（只算選用的配方）
        var producers = new Dictionary<string, List<string>>();
        var consumers = new Dictionary<string, List<string>>();
        var machines = includedMachineIds is null ? data.Machines : data.Machines.Where(m => includedMachineIds.Contains(m.Id)).ToList();
        foreach (var machine in machines)
        {
            foreach (var recipeId in machine.RecipeIds)
            {
                if (!IsSelected(selectedRecipes, machine.Id, recipeId) || !recipes.TryGetValue(recipeId, out var recipe)) continue;
                foreach (var o in recipe.Outputs) Add(producers, o.ProductId, machine.Id);
                foreach (var i in recipe.Inputs) Add(consumers, i.ProductId, machine.Id);
            }
        }

        var edges = new List<MachineGraphEdge>();
        foreach (var productId in producers.Keys.OrderBy(id => id, StringComparer.Ordinal))
        {
            if (background.Contains(productId) || hiddenProductIds?.Contains(productId) == true || warehoused.Contains(productId)) continue;
            if (!consumers.TryGetValue(productId, out var to)) continue;
            foreach (var from in producers[productId])
                foreach (var target in to)
                    if (from != target) edges.Add(new MachineGraphEdge(from, target, productId));
        }

        foreach (var warehouse in stored)
        {
            if (producers.TryGetValue(warehouse.ProductId, out var from))
                foreach (var machineId in from)
                    edges.Add(new MachineGraphEdge(machineId, warehouse.Id, warehouse.ProductId));
            if (consumers.TryGetValue(warehouse.ProductId, out var to))
                foreach (var machineId in to)
                    edges.Add(new MachineGraphEdge(warehouse.Id, machineId, warehouse.ProductId));
        }

        var nodes = machines.Select(m => new MachineGraphNode(m.Id, m.Name, m.Category)).ToList();
        nodes.AddRange(stored.Select(w => new MachineGraphNode(w.Id, $"{WarehouseName}({products[w.ProductId].Name})", WarehouseCategory)));
        return new MachineGraph(nodes, edges);
    }

    private static bool IsSelected(IReadOnlyDictionary<string, IReadOnlySet<string>>? selected, string machineId, string recipeId) =>
        selected is null || !selected.TryGetValue(machineId, out var set) || set.Contains(recipeId);

    private static void Add(Dictionary<string, List<string>> map, string productId, string machineId)
    {
        if (!map.TryGetValue(productId, out var list)) map[productId] = list = [];
        if (!list.Contains(machineId)) list.Add(machineId);
    }
}
