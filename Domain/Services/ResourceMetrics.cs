using CoiPlanner.Domain.Models;

namespace CoiPlanner.Domain.Services;

/// <summary>資源表的一列：遊戲 API 的數字加上算出來的指標。所有量都是遊戲裡的月量。</summary>
public sealed record ResourceRow(
    string Id,
    string Name,
    string Kind,
    bool IsUnlocked,
    double Quantity,
    double Stored,
    double StorageCapacity,
    double ProducedLastMonth,
    double ConsumedLastMonth,
    double NetLastMonth,
    double? CapacityRatio,
    double? MonthsLeft,
    bool MonthsLeftUsesAverage)
{
    /// <summary>上月淨產量為負（消耗比產出多）。</summary>
    public bool IsNetNegative => NetLastMonth < 0;

    /// <summary>倉庫容量使用率超過 90%（快滿了）。</summary>
    public bool IsNearFull => CapacityRatio is > ResourceMetrics.NearFullRatio;
}

/// <summary>由 stats（與 history）算出資源表。不碰 HTTP 與畫面。</summary>
public static class ResourceMetrics
{
    /// <summary>容量使用率超過這個值標黃。</summary>
    public const double NearFullRatio = 0.9;

    /// <summary>上月沒有任何產出與消耗時，用最近幾個完整月的平均。</summary>
    public const int RecentMonths = 3;

    /// <summary>容量為 0（沒有倉庫）時沒有使用率。</summary>
    public static double? CapacityRatio(double stored, double capacity) =>
        capacity > 0 ? stored / capacity : null;

    /// <summary>
    /// 以淨消耗估算存量還能撐幾個月；淨產量不是負的（不會減少）時沒有答案。
    /// </summary>
    public static double? MonthsLeft(double quantity, double netPerMonth) =>
        netPerMonth < 0 ? Math.Max(quantity, 0) / -netPerMonth : null;

    /// <summary>
    /// history 月序列的最近完整月平均淨產量（產出減消耗）。序列最後一格是進行中的月份，不算。
    /// 沒有完整月時回傳 null。
    /// </summary>
    public static double? RecentAverageNet(double[]? produced, double[]? consumed, int months = RecentMonths)
    {
        if (produced is null || consumed is null)
            return null;
        var finished = Math.Min(produced.Length, consumed.Length) - 1;
        var take = Math.Min(finished, months);
        if (take <= 0)
            return null;
        double sum = 0;
        for (var i = finished - take; i < finished; i++)
            sum += produced[i] - consumed[i];
        return sum / take;
    }

    /// <summary>
    /// 建立資料列。<paramref name="recentHistory"/> 是 resolution=month 的 history（可為 null）；
    /// 上月產出與消耗都是 0（例如剛換月）時，可撐月數改用最近完整月的平均淨產量。
    /// </summary>
    public static ResourceRow Build(GameProduct product, ProductStats stats, HistoryResponse? recentHistory)
    {
        var produced = At(stats.Produced, ProductStats.LastMonth);
        var consumed = At(stats.Consumed, ProductStats.LastMonth);
        var net = produced - consumed;

        var basisNet = net;
        var usesAverage = false;
        if (produced == 0 && consumed == 0
            && recentHistory?.Products.TryGetValue(product.Id, out var series) == true)
        {
            series.TryGetValue("produced", out var p);
            series.TryGetValue("consumed", out var c);
            if (RecentAverageNet(p, c) is { } average)
            {
                basisNet = average;
                usesAverage = true;
            }
        }

        return new ResourceRow(
            product.Id, product.Name, product.Kind, product.IsUnlocked,
            stats.Quantity, stats.Stored, stats.StorageCapacity,
            produced, consumed, net,
            CapacityRatio(stats.Stored, stats.StorageCapacity),
            MonthsLeft(stats.Quantity, basisNet),
            usesAverage);
    }

    /// <summary>
    /// 合併產品目錄與 stats，順序依目錄。stats 只含已解鎖的產品；未解鎖的（includeLocked 時才列）數量一定是 0，
    /// 直接用全 0 補上，不必再向遊戲要。目錄裡有、stats 沒有的已解鎖產品（剛解鎖、目錄還沒更新）略過。
    /// </summary>
    public static List<ResourceRow> BuildAll(
        IEnumerable<GameProduct> catalog, StatsResponse stats, HistoryResponse? recentHistory, bool includeLocked = false)
    {
        var rows = new List<ResourceRow>();
        foreach (var product in catalog)
        {
            if (stats.Products.TryGetValue(product.Id, out var s))
                rows.Add(Build(product, s, recentHistory));
            else if (includeLocked && !product.IsUnlocked)
                rows.Add(Build(product, new ProductStats(0, 0, 0, new double[5], new double[5]), null));
        }
        return rows;
    }

    private static double At(double[] values, int index) => index < values.Length ? values[index] : 0;
}
