namespace CoiPlanner.Domain.Services;

/// <summary>
/// 廢棄物面板要看的產品（遊戲的產品 id）。排放、處理、焚化在遊戲裡都算「消耗」，
/// 所以上月「產出 − 消耗」大於 0 就是在累積。虛擬的污染量（空氣、水）只有產出、沒有消耗，永遠是累積。
/// </summary>
public static class WasteProducts
{
    public static readonly IReadOnlyList<string> Ids =
    [
        "Product_Exhaust",
        "Product_WasteWater",
        "Product_Waste",
        "Product_WastePressed",
        "Product_RetiredWaste",
        "Product_Slag",
        "Product_SlagCrushed",
        "Product_Virtual_PollutedAir",
        "Product_Virtual_PollutedWater",
    ];

    /// <summary>從資源列挑出廢棄物，依 <see cref="Ids"/> 的順序；遊戲裡沒有的 id 略過。</summary>
    public static List<ResourceRow> Select(IEnumerable<ResourceRow> rows)
    {
        var byId = rows.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());
        return Ids.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
    }

    /// <summary>上月產出比消耗多（沒處理完，在累積）。</summary>
    public static bool IsAccumulating(ResourceRow row) => row.NetLastMonth > 0;
}
