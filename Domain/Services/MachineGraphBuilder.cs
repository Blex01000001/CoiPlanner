using CoiPlanner.Domain.Models;

namespace CoiPlanner.Domain.Services;

/// <summary>
/// 由遊戲資料建出機器關聯圖（供布局參考，不涉及數量與速率）。
/// <list type="bullet">
/// <item>每台機器各自獨立：同一種機器可以加入很多台（<see cref="GraphMachine"/>），各自選用配方；倉庫（<see cref="MachineGraphWarehouse"/>）只存一種物品、吃什麼吐什麼，也可以重複加入。</item>
/// <item>連線全由使用者建立（<see cref="GraphLink"/>）；只有「來源已選配方的產出」同時是「目標已選配方的輸入」的物品才能連（<see cref="LinkableProducts"/>）。
/// 不會因為物品相同就自動連線。</item>
/// <item>背景統計值（如空氣污染）本來就不能連線；自己連自己不算。</item>
/// </list>
/// </summary>
public static class MachineGraphBuilder
{
    public const string WarehouseName = "倉庫";
    public const string WarehouseCategory = "倉庫";

    // ---- 使用者自己連線的圖（每台機器各自獨立、連線由使用者建立） ----

    /// <summary>一個節點（機器或倉庫）能送出、能接收的物品。</summary>
    private sealed record Endpoint(MachineGraphNode Node, IReadOnlySet<string> Outputs, IReadOnlySet<string> Inputs);

    private static Dictionary<string, Endpoint> Resolve(
        GameData data, IReadOnlyList<GraphMachine> machines, IReadOnlyList<MachineGraphWarehouse> warehouses)
    {
        var recipes = data.Recipes.ToDictionary(r => r.Id);
        var machineById = data.Machines.ToDictionary(m => m.Id);
        var products = data.Products.ToDictionary(p => p.Id);
        var result = new Dictionary<string, Endpoint>();

        foreach (var instance in machines)
        {
            if (!machineById.TryGetValue(instance.MachineId, out var machine) || result.ContainsKey(instance.Id)) continue;
            List<string> outputs = [], inputs = [];   // 依配方順序、不重複（卡片上照這個順序列）
            foreach (var recipeId in instance.RecipeIds.Where(machine.CanRun))
            {
                if (!recipes.TryGetValue(recipeId, out var recipe)) continue;
                outputs.AddRange(recipe.Outputs.Select(o => o.ProductId));
                inputs.AddRange(recipe.Inputs.Select(i => i.ProductId));
            }
            var outList = outputs.Distinct().Where(id => !products[id].Background).ToList();   // 背景統計值不能連線
            var inList = inputs.Distinct().Where(id => !products[id].Background).ToList();
            result[instance.Id] = new Endpoint(
                new MachineGraphNode(instance.Id, $"{machine.Name} #{instance.Number}", machine.Category, inList, outList),
                outList.ToHashSet(), inList.ToHashSet());
        }

        foreach (var warehouse in warehouses)
        {
            if (!products.TryGetValue(warehouse.ProductId, out var product) || product.Background || result.ContainsKey(warehouse.Id)) continue;
            IReadOnlySet<string> only = new HashSet<string> { product.Id };   // 吃什麼吐什麼：輸入輸出都是它存的那一種
            IReadOnlyList<string> list = [product.Id];
            result[warehouse.Id] = new Endpoint(
                new MachineGraphNode(warehouse.Id, $"{WarehouseName}({product.Name})", WarehouseCategory, list, list), only, only);
        }
        return result;
    }

    /// <summary>
    /// 從 <paramref name="fromId"/> 到 <paramref name="toId"/> 可以連的物品：來源已選配方的產出，同時是目標已選配方的輸入
    /// （倉庫只有它存的那一種）。自己連自己、節點不存在時是空的。依物品 id 排序。
    /// </summary>
    public static IReadOnlyList<string> LinkableProducts(
        GameData data, IReadOnlyList<GraphMachine> machines, IReadOnlyList<MachineGraphWarehouse> warehouses, string fromId, string toId)
    {
        var endpoints = Resolve(data, machines, warehouses);
        if (fromId == toId || !endpoints.TryGetValue(fromId, out var from) || !endpoints.TryGetValue(toId, out var to)) return [];
        return from.Outputs.Intersect(to.Inputs).OrderBy(id => id, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// 建出使用者連線的機器關聯圖：節點是加入的機器（名稱為「機器名 編號」）與倉庫，邊只有目前有效的連線
    /// （重複的只算一條；來源沒產出、目標不需要、自己連自己、節點不存在的連線不畫，但不會被刪掉——
    /// 使用者重新勾回配方後會恢復，是否有效用 <see cref="IsValid"/> 判斷）。邊的順序依連線的順序。
    /// </summary>
    public static MachineGraph BuildFromLinks(
        GameData data, IReadOnlyList<GraphMachine> machines, IReadOnlyList<MachineGraphWarehouse> warehouses, IReadOnlyList<GraphLink> links)
    {
        var endpoints = Resolve(data, machines, warehouses);
        var edges = links
            .Where(l => IsValid(endpoints, l))
            .Distinct()
            .Select(l => new MachineGraphEdge(l.FromId, l.ToId, l.ProductId))
            .ToList();
        return new MachineGraph(endpoints.Values.Select(e => e.Node).ToList(), edges);
    }

    /// <summary>這條連線現在是否有效（見 <see cref="BuildFromLinks"/>）。</summary>
    public static bool IsValid(
        GameData data, IReadOnlyList<GraphMachine> machines, IReadOnlyList<MachineGraphWarehouse> warehouses, GraphLink link) =>
        IsValid(Resolve(data, machines, warehouses), link);

    private static bool IsValid(Dictionary<string, Endpoint> endpoints, GraphLink link) =>
        link.FromId != link.ToId
        && endpoints.TryGetValue(link.FromId, out var from) && from.Outputs.Contains(link.ProductId)
        && endpoints.TryGetValue(link.ToId, out var to) && to.Inputs.Contains(link.ProductId);
}
