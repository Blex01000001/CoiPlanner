using CoiPlanner.Domain.Models;

namespace CoiPlanner.Domain.Services;

public enum HeatmapKind { Net, StockLevel, Waste }

/// <summary>熱力圖的一列：<see cref="Values"/> 是真正的數量（tooltip 用），<see cref="Colors"/> 是每格的顏色值（-1 紅到 +1 綠，依這一列自己的範圍換算，沒有資料是 null）。</summary>
public sealed record HeatmapRow(string Id, string Name, double?[] Values, double?[] Colors);

/// <summary><see cref="Daily"/>＝橫軸是天（庫存水位在 30 天範圍用日資料），否則是月。</summary>
public sealed record HeatmapData(List<string> Labels, List<HeatmapRow> Rows, bool Daily = false);

/// <summary>
/// 儀表板的熱力圖：每列一個資源、每欄一個月，一眼看出哪個資源在哪個月出問題。
/// 不同資源的數量差很多，所以顏色依「這一列自己」換算，實際數量看 tooltip。
/// 淨增減：產出 − 消耗（完整月），綠＝增加、紅＝減少；庫存水位：月底存量在這一列最近一年的高低（含現在）；
/// <c>limit</c> 只限制淨增減與庫存水位的列數（取最紅的前幾列，列很多時用）。
/// 廢棄物：同樣是淨增減，但方向相反（累積＝紅）。history 要有 produced、consumed、quantity 三個月序列，count 是範圍的月數 + 1（最後一格是進行中的月份，見 <see cref="HistoryRanges.MonthCount"/>）。
/// 範圍跟著上面的折線圖（30 天到 10 年）；30 天時庫存水位改用 <c>daily</c>（日存量，30 天），其他圖仍是月資料。整段都塞進面板寬度，不橫向捲動。
/// </summary>
public static class Heatmaps
{
    public const string Series = "produced,consumed,quantity";

    public static HeatmapData Build(HeatmapKind kind, IEnumerable<ResourceRow> rows, HistoryResponse? history, int? limit = null, HistoryResponse? daily = null)
    {
        if (history is null)
            return new HeatmapData([], []);

        var isDaily = kind == HeatmapKind.StockLevel && daily is not null;
        var data = isDaily ? daily! : history;
        var source = kind == HeatmapKind.Waste ? WasteProducts.Select(rows) : rows.Where(r => r.IsUnlocked).ToList();
        var length = data.Products.Values
            .Select(s => s.Values.Select(v => v.Length).DefaultIfEmpty(0).Max()).DefaultIfEmpty(0).Max();
        if (length == 0)
            return new HeatmapData([], []);

        // 標籤：整段序列從 start 起算；流量不含最後一格（進行中的月份，還沒算完），存量含到現在
        var allLabels = isDaily ? HistoryLabels.Days(length) : HistoryLabels.Months(data.Start, length);
        var count = kind == HeatmapKind.StockLevel ? length : length - 1;
        if (count < 1)
            return new HeatmapData([], []);
        var labels = allLabels.Take(count).ToList();

        var result = new List<HeatmapRow>();
        foreach (var row in source)
        {
            if (!data.Products.TryGetValue(row.Id, out var s))
                continue;
            var values = kind == HeatmapKind.StockLevel ? Stock(s, count) : Net(s, count);
            if (values is null)
                continue;
            var colors = kind == HeatmapKind.StockLevel ? StockColors(values) : NetColors(values, kind == HeatmapKind.Waste);
            if (kind != HeatmapKind.Waste && colors.All(c => c is null or 0))
                continue;   // 整年都沒有變化的資源沒有資訊，不佔一列
            result.Add(new HeatmapRow(row.Id, row.Name, values, colors));
        }

        // 淨增減與庫存：最近三格最紅的排最上面；廢棄物保持固定順序
        if (kind != HeatmapKind.Waste)
            result = result.OrderBy(r => Recent(r.Colors)).ThenBy(r => r.Name, StringComparer.CurrentCulture).ToList();
        if (kind != HeatmapKind.Waste && limit is { } max)
            result = result.Take(max).ToList();
        return new HeatmapData(labels, result, isDaily);
    }

    private static double Recent(double?[] colors)
    {
        var last = colors.Reverse().Where(c => c is not null).Take(3).Select(c => c!.Value).ToList();
        return last.Count == 0 ? 0 : last.Average();
    }

    private static double?[]? Net(Dictionary<string, double[]> s, int count)
    {
        if (!s.TryGetValue("produced", out var produced) || !s.TryGetValue("consumed", out var consumed))
            return null;
        var values = new double?[count];
        for (var i = 0; i < count; i++)
            values[i] = i < produced.Length && i < consumed.Length ? produced[i] - consumed[i] : null;
        return values;
    }

    private static double?[]? Stock(Dictionary<string, double[]> s, int count)
    {
        if (!s.TryGetValue("quantity", out var quantity))
            return null;
        var values = new double?[count];
        for (var i = 0; i < count; i++)
            values[i] = i < quantity.Length ? quantity[i] : null;
        return values;
    }

    /// <summary>淨增減依這一列最大的絕對值換算到 -1..1；<paramref name="invert"/>（廢棄物）時累積算紅。</summary>
    internal static double?[] NetColors(double?[] values, bool invert)
    {
        var scale = values.Where(v => v is not null).Select(v => Math.Abs(v!.Value)).DefaultIfEmpty(0).Max();
        return values.Select(v => v is null ? (double?)null : scale == 0 ? 0 : (invert ? -v.Value : v.Value) / scale).ToArray();
    }

    /// <summary>庫存依這一列的最低與最高換算：最低紅、最高綠；整年不變是 0。</summary>
    internal static double?[] StockColors(double?[] values)
    {
        var known = values.Where(v => v is not null).Select(v => v!.Value).ToList();
        if (known.Count == 0)
            return values.Select(_ => (double?)null).ToArray();
        var min = known.Min();
        var max = known.Max();
        return values.Select(v => v is null ? (double?)null : max == min ? 0 : 2 * (v.Value - min) / (max - min) - 1).ToArray();
    }
}
