namespace CoiPlanner.Domain.Services;

public enum TradeChangeKind
{
    /// <summary>沒有比較（累計沒有「上一期」，或上一期的資料拿不到）。</summary>
    None,

    /// <summary>有變化幅度（<see cref="TradeChange.Ratio"/>，例如 0.12 是增加 12%，−0.3 是減少 30%）。</summary>
    Change,

    /// <summary>上一期是 0、這一期有數量：新出現的，沒有百分比可算。</summary>
    New,

    /// <summary>進行中的期間（本月、今年）才剛開始，已過的時間太短，換算出來的百分比不可信。</summary>
    Insufficient,
}

/// <summary>這一期和上一期比較的結果（進出口樹狀圖的顏色深淺與方塊上的百分比用）。</summary>
public sealed record TradeChange(TradeChangeKind Kind, double Ratio = 0)
{
    public static readonly TradeChange NoComparison = new(TradeChangeKind.None);
}

/// <summary>
/// 和上一期的比較。進行中的期間（本月、今年）還沒過完，直接和完整的上一期比會永遠偏低，所以把上一期按
/// 「這一期已經過了多少比例」縮小再比（等於比同一段時間的進度）。遊戲日曆一個月 30 天、一年 12 個月（360 天）。
/// </summary>
public static class TradeChanges
{
    public const int DaysPerMonth = 30;
    public const int MonthsPerYear = 12;

    /// <summary>已過比例低於這個值的進行中期間不算百分比（例如月初第 1、2 天）。</summary>
    public const double MinElapsed = 0.1;

    /// <summary>本月已經過了多少比例（0～1）；日期格式不對回傳 null。一天算到一半，所以第 1 天是 1/60。</summary>
    public static double? MonthFraction(string date) =>
        GameApiJson.ParseDate(date) is { } d ? Math.Clamp((d.Day - 0.5) / DaysPerMonth, 0, 1) : null;

    /// <summary>今年已經過了多少比例（0～1）；日期格式不對回傳 null。</summary>
    public static double? YearFraction(string date) =>
        GameApiJson.ParseDate(date) is { } d
            ? Math.Clamp(((d.Month - 1) * DaysPerMonth + d.Day - 0.5) / (DaysPerMonth * MonthsPerYear), 0, 1)
            : null;

    /// <summary>
    /// <paramref name="current"/> 對 <paramref name="previous"/>（上一期完整的量，拿不到是 null）。
    /// <paramref name="elapsed"/> 是這一期已經過的比例；完整的期間（上月）用 1，累計沒有上一期就不要呼叫、直接用 <see cref="TradeChange.NoComparison"/>。
    /// </summary>
    public static TradeChange Compute(double current, double? previous, double? elapsed)
    {
        if (previous is null || elapsed is null)
            return TradeChange.NoComparison;
        if (elapsed < MinElapsed)
            return new TradeChange(TradeChangeKind.Insufficient);

        var expected = previous.Value * elapsed.Value;
        if (expected <= 0)
            return current > 0 ? new TradeChange(TradeChangeKind.New) : TradeChange.NoComparison;
        return new TradeChange(TradeChangeKind.Change, current / expected - 1);
    }
}
