using CoiPlanner.Domain.Models;

namespace CoiPlanner.Domain.Services;

/// <summary>突增等級：依上月產出比前 3 個月平均多出的比例分三級。</summary>
public enum SurgeLevel { Small, Medium, Large }

/// <summary>一個產量突增：產品、等級、上月比前 3 個月平均多出的比例，以及前 3 個月平均每月產出、上月產出。</summary>
public sealed record ProductionSurge(ResourceRow Row, SurgeLevel Level, double Ratio, double AverageProduced, double LastMonthProduced);

/// <summary>
/// 產量突增規則（門檻都是常數，要調整改這裡）：
/// 上月（最後一個完整月）的產出，比它之前 <see cref="Months"/> 個完整月的平均每月產出多出 5%（<see cref="SmallIncrease"/>）、
/// 10%（<see cref="MediumIncrease"/>）、20%（<see cref="LargeIncrease"/>）以上，依序算小、中、大三級（取最高符合的一級）。
/// 全部用完整月比較，月初不會誤報；要有 <see cref="Months"/> + 1 個完整月才判斷。
/// 平均產出是 0（原本沒在生產）不算突增。只看已解鎖、有資料的產品。
/// </summary>
public static class ProductionSurges
{
    public const int Months = 3;
    public const double SmallIncrease = 0.05;
    public const double MediumIncrease = 0.10;
    public const double LargeIncrease = 0.20;

    /// <summary>history 要有 produced 月序列（最後一格是進行中的月份，不使用）。結果依等級再依增加幅度由大到小。</summary>
    public static List<ProductionSurge> Evaluate(IEnumerable<ResourceRow> rows, HistoryResponse? recentHistory)
    {
        var surges = new List<ProductionSurge>();
        if (recentHistory is null)
            return surges;

        foreach (var row in rows.Where(r => r.IsUnlocked))
        {
            if (!recentHistory.Products.TryGetValue(row.Id, out var s) || !s.TryGetValue("produced", out var produced))
                continue;

            // 最後一格是進行中的月份；上月 = finished - 1，再往前 Months 個月是基準
            var finished = produced.Length - 1;
            if (finished < Months + 1)
                continue;

            var average = Enumerable.Range(finished - 1 - Months, Months).Select(i => produced[i]).Average();
            if (average <= 0)
                continue;

            var lastMonth = produced[finished - 1];
            var ratio = (lastMonth - average) / average;   // 不用 lastMonth / average - 1：120/100 - 1 會差一點點而低於 0.2
            var level = ratio >= LargeIncrease ? SurgeLevel.Large
                : ratio >= MediumIncrease ? SurgeLevel.Medium
                : ratio >= SmallIncrease ? SurgeLevel.Small
                : (SurgeLevel?)null;
            if (level is { } l)
                surges.Add(new ProductionSurge(row, l, ratio, average, lastMonth));
        }
        return surges.OrderByDescending(x => x.Level).ThenByDescending(x => x.Ratio).ToList();
    }
}
