using CoiPlanner.Domain.Models;

namespace CoiPlanner.Domain.Services;

/// <summary>儀表板圖表可選的時間範圍。</summary>
public enum HistoryRange { Days30, Days180, Year1, Year5, Year10 }

/// <summary>堆疊長條圖的一個類別（例如「進口」），每個月一個數量，橫軸是 <see cref="HistoryView.FlowLabels"/>。</summary>
public sealed record CategorySeries(string Name, double[] Values);

/// <summary>
/// 儀表板圖表顯示的資料：產出與消耗折線、歷史存量折線，以及每月來源／去向的堆疊長條（分類見 <see cref="FlowCategories"/>）。
/// 同一個範圍的圖共用這個範圍；流量與分類是月資料（橫軸 <see cref="FlowLabels"/>），存量可能是日資料（橫軸 <see cref="StockLabels"/>）。
/// </summary>
public sealed record HistoryView(
    List<string> FlowLabels,
    double[] Produced,
    double[] Consumed,
    List<string> StockLabels,
    double[] Quantity,
    double[] Stored,
    List<CategorySeries> Origins,
    List<CategorySeries> Sinks);

/// <summary>
/// 遊戲 API 把每個產品的產出與消耗分成幾類，stats 與 history 的 series 名稱就是這些。
/// 來源（產出）各類直接有；去向裡「工廠配方」沒有專屬序列，是總消耗減去其他各類（丟棄不算在總消耗內，另外列）。
/// </summary>
public static class FlowCategories
{
    public static readonly IReadOnlyList<(string Series, string Label)> Origins =
    [
        ("producedByBuildings", "建築生產"),
        ("producedByMining", "採礦"),
        ("producedByRecycling", "回收"),
        ("producedByResearch", "研究"),
        ("producedBySettlements", "聚落"),
        ("producedByImport", "進口"),
        ("producedByDeconstruction", "拆除"),
    ];

    /// <summary>去向裡有專屬序列的各類（不含工廠配方與丟棄）。</summary>
    public static readonly IReadOnlyList<(string Series, string Label)> SinkParts =
    [
        ("consumedByConstruction", "建設"),
        ("consumedByMaintenance", "維修"),
        ("consumedBySettlements", "聚落"),
        ("consumedByResearch", "研究"),
        ("consumedByFarms", "農場"),
        ("consumedByExport", "出口"),
        ("consumedAsFuel", "燃料"),
    ];

    public const string RecipesLabel = "工廠配方";
    public const string DumpedSeries = "dumped";
    public const string DumpedLabel = "丟棄";

    /// <summary>向 API 要的分類序列名稱（逗號分隔）。</summary>
    public static string SeriesList() =>
        string.Join(',', Origins.Select(o => o.Series).Concat(SinkParts.Select(s => s.Series)).Append(DumpedSeries));
}

/// <summary>
/// 時間範圍與遊戲 API 的對應。API 的限制：日資料只有存量（quantity、stored），而且遊戲只保留約 4 個月；
/// 產出與消耗只有月以上的資料。所以 30 天的存量用日資料，產出與消耗仍用月資料（最近 3 個月）；
/// 其他範圍兩張圖都用月資料，橫軸相同。
/// </summary>
public static class HistoryRanges
{
    public static readonly IReadOnlyList<HistoryRange> All = [HistoryRange.Days30, HistoryRange.Days180, HistoryRange.Year1, HistoryRange.Year5, HistoryRange.Year10];

    public const HistoryRange Default = HistoryRange.Year1;

    public const int DailyCount = 30;

    public static string Label(HistoryRange range) => range switch
    {
        HistoryRange.Days30 => "30 天",
        HistoryRange.Days180 => "180 天",
        HistoryRange.Year1 => "1 年",
        HistoryRange.Year5 => "5 年",
        _ => "10 年",
    };

    /// <summary>存量用日資料（只有 30 天）。其他範圍存量與產出消耗都是月資料。</summary>
    public static bool StockIsDaily(HistoryRange range) => range == HistoryRange.Days30;

    /// <summary>向 API 要的月數（完成的月份；回傳會多一格進行中的本月）。</summary>
    public static int MonthCount(HistoryRange range) => range switch
    {
        HistoryRange.Days30 => 3,
        HistoryRange.Days180 => 6,
        HistoryRange.Year1 => 12,
        HistoryRange.Year5 => 60,
        _ => 120,
    };

    /// <summary>月資料要的序列：流量與各分類；30 天的存量另外用日資料，其他範圍連存量一起要。</summary>
    public static string MonthSeries(HistoryRange range) =>
        (StockIsDaily(range) ? "produced,consumed," : "produced,consumed,quantity,stored,") + FlowCategories.SeriesList();

    /// <summary>
    /// 組出圖表資料。<paramref name="monthly"/> 是 resolution=month；30 天時另需要 <paramref name="daily"/>（resolution=day）。
    /// 產品不在回應裡或缺序列時，該序列是空陣列。
    /// </summary>
    public static HistoryView Build(HistoryRange range, string productId, HistoryResponse monthly, HistoryResponse? daily)
    {
        var m = monthly.Products.GetValueOrDefault(productId);
        var produced = m?.GetValueOrDefault("produced") ?? [];
        var consumed = m?.GetValueOrDefault("consumed") ?? [];
        var flowLabels = HistoryLabels.Months(monthly.Start, produced.Length);
        var origins = BuildOrigins(m, produced.Length);
        var sinks = BuildSinks(m, consumed);

        if (StockIsDaily(range))
        {
            var d = daily?.Products.GetValueOrDefault(productId);
            var quantity = d?.GetValueOrDefault("quantity") ?? [];
            return new HistoryView(flowLabels, produced, consumed, HistoryLabels.Days(quantity.Length), quantity, d?.GetValueOrDefault("stored") ?? [], origins, sinks);
        }

        var q = m?.GetValueOrDefault("quantity") ?? [];
        return new HistoryView(flowLabels, produced, consumed, HistoryLabels.Months(monthly.Start, q.Length), q, m?.GetValueOrDefault("stored") ?? [], origins, sinks);
    }

    // 來源：只留整段範圍內有數量的類別，圖例才不會塞滿全是 0 的項目
    private static List<CategorySeries> BuildOrigins(Dictionary<string, double[]>? series, int length)
    {
        var result = new List<CategorySeries>();
        foreach (var (name, label) in FlowCategories.Origins)
        {
            var values = series?.GetValueOrDefault(name);
            if (values is { Length: > 0 } && values.Any(v => v != 0))
                result.Add(new CategorySeries(label, Fit(values, length)));
        }
        return result;
    }

    // 去向：工廠配方 ＝ 總消耗 − 其他各類（不小於 0）；丟棄不在總消耗內，另外列
    private static List<CategorySeries> BuildSinks(Dictionary<string, double[]>? series, double[] consumed)
    {
        var parts = FlowCategories.SinkParts
            .Select(p => (p.Label, Values: Fit(series?.GetValueOrDefault(p.Series) ?? [], consumed.Length)))
            .ToList();

        var recipes = new double[consumed.Length];
        for (var i = 0; i < consumed.Length; i++)
            recipes[i] = Math.Max(0, consumed[i] - parts.Sum(p => p.Values[i]));

        var result = new List<CategorySeries>();
        if (recipes.Any(v => v != 0))
            result.Add(new CategorySeries(FlowCategories.RecipesLabel, recipes));
        result.AddRange(parts.Where(p => p.Values.Any(v => v != 0)).Select(p => new CategorySeries(p.Label, p.Values)));
        var dumped = series?.GetValueOrDefault(FlowCategories.DumpedSeries);
        if (dumped is { Length: > 0 } && dumped.Any(v => v != 0))
            result.Add(new CategorySeries(FlowCategories.DumpedLabel, Fit(dumped, consumed.Length)));
        return result;
    }

    // 序列長度和流量對不上時（不該發生）補 0 或截斷，避免圖表錯位
    private static double[] Fit(double[] values, int length) =>
        values.Length == length ? values : Enumerable.Range(0, length).Select(i => i < values.Length ? values[i] : 0).ToArray();
}
