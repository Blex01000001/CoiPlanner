using CoiPlanner.Domain.Models;

namespace CoiPlanner.Domain.Services;

/// <summary>儀表板圖表可選的時間範圍。</summary>
public enum HistoryRange { Days30, Days180, Year1, Year5, Year10 }

/// <summary>兩張折線圖（產出與消耗、歷史存量）顯示的資料。同一個範圍的兩張圖共用這個範圍，各自有橫軸標籤。</summary>
public sealed record HistoryView(
    List<string> FlowLabels,
    double[] Produced,
    double[] Consumed,
    List<string> StockLabels,
    double[] Quantity,
    double[] Stored);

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

    /// <summary>月資料要的序列：30 天只要流量（存量另外用日資料），其他範圍連存量一起要。</summary>
    public static string MonthSeries(HistoryRange range) =>
        StockIsDaily(range) ? "produced,consumed" : "produced,consumed,quantity,stored";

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

        if (StockIsDaily(range))
        {
            var d = daily?.Products.GetValueOrDefault(productId);
            var quantity = d?.GetValueOrDefault("quantity") ?? [];
            return new HistoryView(flowLabels, produced, consumed, HistoryLabels.Days(quantity.Length), quantity, d?.GetValueOrDefault("stored") ?? []);
        }

        var q = m?.GetValueOrDefault("quantity") ?? [];
        return new HistoryView(flowLabels, produced, consumed, HistoryLabels.Months(monthly.Start, q.Length), q, m?.GetValueOrDefault("stored") ?? []);
    }
}
