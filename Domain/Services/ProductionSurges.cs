using CoiPlanner.Domain.Models;

namespace CoiPlanner.Domain.Services;

/// <summary>一個產量突增：產品、本月（依已過比例換算後）比最近完整月平均多出的比例，以及平均每月產出、本月到目前為止的產出。</summary>
public sealed record ProductionSurge(ResourceRow Row, double Ratio, double AverageProduced, double CurrentProduced);

/// <summary>
/// 產量突增規則（門檻都是常數，要調整改這裡）：
/// 本月到目前為止的產出，比「最近 <see cref="Months"/> 個完整月的平均每月產出 × 本月已過比例」多出 <see cref="MinIncrease"/>（20%）以上，就算突增。
/// 本月還沒過完，所以把平均按已過比例縮小再比（和進出口樹狀圖相同，見 <see cref="TradeChanges"/>）；已過不到 10% 不判斷。
/// 平均產出是 0（原本沒在生產）不算突增。只看已解鎖、有資料的產品；沒有完整的 3 個月不判斷。
/// </summary>
public static class ProductionSurges
{
    public const int Months = 3;
    public const double MinIncrease = 0.2;

    /// <summary>history 要有 produced 月序列（最後一格是進行中的月份）；<paramref name="gameDate"/> 是遊戲日期，用來算本月已過比例。結果依增加幅度由大到小。</summary>
    public static List<ProductionSurge> Evaluate(IEnumerable<ResourceRow> rows, HistoryResponse? recentHistory, string? gameDate)
    {
        var surges = new List<ProductionSurge>();
        if (recentHistory is null || gameDate is null || TradeChanges.MonthFraction(gameDate) is not { } elapsed || elapsed < TradeChanges.MinElapsed)
            return surges;

        foreach (var row in rows.Where(r => r.IsUnlocked))
        {
            if (!recentHistory.Products.TryGetValue(row.Id, out var s) || !s.TryGetValue("produced", out var produced))
                continue;

            var finished = produced.Length - 1;
            if (finished < Months)
                continue;

            var average = Enumerable.Range(finished - Months, Months).Select(i => produced[i]).Average();
            var current = produced[finished];
            var expected = average * elapsed;
            if (expected <= 0)
                continue;

            var ratio = current / expected - 1;
            if (ratio >= MinIncrease)
                surges.Add(new ProductionSurge(row, ratio, average, current));
        }
        return surges.OrderByDescending(x => x.Ratio).ToList();
    }
}
