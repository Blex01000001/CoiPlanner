namespace CoiPlanner.Domain.Services;

/// <summary>每月來源／去向堆疊長條圖的資料。<see cref="FirstRecordedMonth"/> 是瀏覽器最早有機器明細的月份，<see cref="MonthsWithoutBreakdown"/> 是範圍內沒有明細、改用分類的月份數。</summary>
public sealed record WhoChart(
    List<CategorySeries> Origins,
    List<CategorySeries> Sinks,
    string? FirstRecordedMonth,
    int MonthsWithoutBreakdown);

/// <summary>
/// 把每月的「誰生產、誰消耗」整理成堆疊長條圖：有快照的月份依機器與配方堆疊（例如「装配机 IV：钢 → 机械零件」），
/// 當月用即時的本月明細，沒有快照的月份（開始記錄之前、或儀表板沒開著的月份）退回 history 的分類（建築生產、進口、出口…，
/// 名稱後面加「（分類）」），總量仍然對，只是看不到是哪台機器。
/// </summary>
public static class MonthlyWho
{
    public const string CategorySuffix = "（分類）";

    /// <param name="view">這個產品的月史；<see cref="HistoryView.FlowLabels"/> 是每個月的 "年-月"。</param>
    /// <param name="snapshots">瀏覽器記下的每月明細。</param>
    /// <param name="productId">要畫的產品。</param>
    /// <param name="currentMonth">遊戲現在的月份（"年-月"）；最後一格（進行中的月份）用 <paramref name="thisMonth"/>。</param>
    /// <param name="thisMonth">本月到目前為止的明細（period=thisMonth）；null 表示還沒有。</param>
    public static WhoChart Build(HistoryView view, SourceSnapshotData snapshots, string productId, string? currentMonth, List<WhoQuantity>? thisMonth)
    {
        var n = view.FlowLabels.Count;
        var origins = new Dictionary<string, double[]>();
        var sinks = new Dictionary<string, double[]>();
        var withoutBreakdown = 0;

        static void Add(Dictionary<string, double[]> target, string label, int index, int length, double quantity)
        {
            if (quantity <= 0)
                return;
            if (!target.TryGetValue(label, out var values))
                target[label] = values = new double[length];
            values[index] += quantity;
        }

        for (var i = 0; i < n; i++)
        {
            var month = view.FlowLabels[i];
            var who = month == currentMonth && thisMonth is not null ? thisMonth : snapshots.Get(month, productId);
            if (who is not null)
            {
                foreach (var w in who)
                {
                    Add(origins, w.Label, i, n, w.Produced);
                    Add(sinks, w.Label, i, n, w.Consumed);
                }
                continue;
            }

            withoutBreakdown++;
            foreach (var c in view.Origins.Where(c => i < c.Values.Length))
                Add(origins, c.Name + CategorySuffix, i, n, c.Values[i]);
            foreach (var c in view.Sinks.Where(c => i < c.Values.Length))
                Add(sinks, c.Name + CategorySuffix, i, n, c.Values[i]);
        }

        return new WhoChart(ToSeries(origins), ToSeries(sinks), snapshots.FirstMonth, withoutBreakdown);
    }

    // 分類（沒有明細的月份）放最底下，其餘依合計由大到小
    private static List<CategorySeries> ToSeries(Dictionary<string, double[]> series) =>
        series
            .OrderBy(kv => !kv.Key.EndsWith(CategorySuffix))
            .ThenByDescending(kv => kv.Value.Sum())
            .Select(kv => new CategorySeries(kv.Key, kv.Value))
            .ToList();
}
