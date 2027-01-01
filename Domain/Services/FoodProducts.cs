namespace CoiPlanner.Domain.Services;

/// <summary>
/// 資源清單「食物」分頁的內容（遊戲的產品 id，固定清單：API 沒有分類欄位）。
/// 只放可以直接吃的食物與包裝食品（玉米是使用者指定要放的）；原料（小麥、大豆、麵粉、糖、食用油、整鸡、碎肉等）不算。
/// 新食物要手動加進來。
/// </summary>
public static class FoodProducts
{
    public static readonly IReadOnlyList<string> Ids =
    [
        "Product_Potato",
        "Product_Corn",
        "Product_Fruit",
        "Product_Vegetables",
        "Product_Bread",
        "Product_Meat",
        "Product_Eggs",
        "Product_Sausage",
        "Product_Tofu",
        "Product_Snack",
        "Product_Cake",
        "Product_FoodPack",
    ];

    /// <summary>從資源列挑出食物，依 <see cref="Ids"/> 的順序；遊戲裡沒有的 id 略過。</summary>
    public static List<ResourceRow> Select(IEnumerable<ResourceRow> rows)
    {
        var byId = rows.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());
        return Ids.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
    }
}
