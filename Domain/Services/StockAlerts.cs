using CoiPlanner.Domain.Models;

namespace CoiPlanner.Domain.Services;

public enum AlertLevel { Warning, Critical }

/// <summary>一個存量警報：產品、等級、還能撐幾個月，以及判斷用的平均每月淨消耗。</summary>
public sealed record StockAlert(ResourceRow Row, AlertLevel Level, double MonthsLeft, double AverageNetPerMonth);

/// <summary>
/// 存量警報規則（門檻都是常數，要調整改這裡）：
/// 最近 <see cref="Months"/> 個完整月每個月的淨產量（產出 − 消耗）都是負的，而且存量逐月下降（這幾個月底與現在，嚴格遞減），
/// 就用「現在的存量 ÷ 最近這幾個月平均每月淨消耗」估算還能撐幾個月：
/// 不到 <see cref="CriticalMonths"/> 個月是危急，不到 <see cref="WarningMonths"/> 個月是警告，更久不警報。
/// 只看已解鎖、有資料的產品；資料不夠（遊戲剛開始、沒有完整的 3 個月）不警報。
/// </summary>
public static class StockAlerts
{
    public const int Months = 3;
    public const double CriticalMonths = 3;
    public const double WarningMonths = 12;

    /// <summary>history 要有 produced、consumed、quantity 三個月序列（resolution=month，count 至少 <see cref="Months"/>）。結果依剩餘月數由少到多。</summary>
    public static List<StockAlert> Evaluate(IEnumerable<ResourceRow> rows, HistoryResponse? recentHistory)
    {
        var alerts = new List<StockAlert>();
        if (recentHistory is null)
            return alerts;

        foreach (var row in rows.Where(r => r.IsUnlocked))
        {
            if (!recentHistory.Products.TryGetValue(row.Id, out var s)
                || !s.TryGetValue("produced", out var produced)
                || !s.TryGetValue("consumed", out var consumed)
                || !s.TryGetValue("quantity", out var quantity))
                continue;

            // 序列最後一格是進行中的月份：流量只取前面的完整月，存量要完整月月底加上現在（Months + 1 個點）
            var finished = Math.Min(produced.Length, consumed.Length) - 1;
            if (finished < Months || quantity.Length < Months + 1)
                continue;

            var nets = Enumerable.Range(finished - Months, Months).Select(i => produced[i] - consumed[i]).ToList();
            if (nets.Any(n => n >= 0))
                continue;

            var points = quantity.TakeLast(Months + 1).ToList();
            var falling = Enumerable.Range(1, Months).All(i => points[i] < points[i - 1]);
            if (!falling)
                continue;

            var average = nets.Average();
            var monthsLeft = Math.Max(row.Quantity, 0) / -average;
            if (monthsLeft >= WarningMonths)
                continue;

            alerts.Add(new StockAlert(row, monthsLeft < CriticalMonths ? AlertLevel.Critical : AlertLevel.Warning, monthsLeft, average));
        }
        return alerts.OrderBy(a => a.MonthsLeft).ToList();
    }

    /// <summary>
    /// 語音警報用：目前危急、而且上一次評估時還不在危急清單裡的警報（持續危急不重複）。
    /// <paramref name="previous"/> 會被更新成現在危急的產品 id，掉出危急後再進入會再報一次。
    /// </summary>
    public static List<StockAlert> NewlyCritical(IEnumerable<StockAlert> alerts, HashSet<string> previous)
    {
        var critical = alerts.Where(a => a.Level == AlertLevel.Critical).ToList();
        var fresh = critical.Where(a => !previous.Contains(a.Row.Id)).ToList();
        previous.Clear();
        foreach (var a in critical)
            previous.Add(a.Row.Id);
        return fresh;
    }
}
