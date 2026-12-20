using CoiPlanner.Domain.Models;

namespace CoiPlanner.Domain.Services;

/// <summary>一個月裡某個來源或去向（一台機器跑的一個配方、燃料、進口、出口…）的數量。</summary>
public sealed record WhoQuantity(string Label, double Produced, double Consumed);

/// <summary>
/// 每月「誰生產、誰消耗」的快照。遊戲 API 只有本月、上月、今年、去年、累計的機器明細，沒有每個月的歷史，
/// 所以儀表板每個遊戲月把「上月」的明細存起來（存在瀏覽器），從開始記錄的那個月起才有。
/// 儲存格式刻意精簡（標籤只存一份，各月以標籤索引引用）：<c>Months[月份][產品] = [[標籤索引, 產出量, 消耗量], ...]</c>。
/// 一份快照屬於一場遊戲（<see cref="GameId"/>），換遊戲就丟掉。
/// </summary>
public sealed class SourceSnapshotData
{
    /// <summary>最多保留的月數（10 年），再舊的丟掉，避免瀏覽器儲存空間越用越多。</summary>
    public const int MaxMonths = 120;

    /// <summary>沒有記錄來源的數量（API 的總量比各列加總多的部分）。</summary>
    public const string UnrecordedLabel = "未記錄來源";

    public string GameId { get; set; } = "";

    public List<string> Labels { get; set; } = [];

    public Dictionary<string, Dictionary<string, List<double[]>>> Months { get; set; } = [];

    public bool HasMonth(string month) => Months.ContainsKey(month);

    /// <summary>最早有記錄的月份（"年-月"）；還沒有記錄時是 null。</summary>
    public string? FirstMonth => Months.Keys.OrderBy(MonthIndex).FirstOrDefault();

    /// <summary>
    /// 記下 <paramref name="month"/>（"年-月"）全部產品的來源與去向（<paramref name="sources"/> 是 period=lastMonth、不指定 ids 的回應）。
    /// 同一個月再記一次會覆蓋。
    /// </summary>
    public void AddMonth(string month, SourcesResponse sources)
    {
        var products = new Dictionary<string, List<double[]>>();
        foreach (var (productId, p) in sources.Products)
        {
            var entries = ToWho(p, sources.Names)
                .Select(w => new[] { LabelIndex(w.Label), w.Produced, w.Consumed })
                .ToList();
            if (entries.Count > 0)
                products[productId] = entries;
        }
        Months[month] = products;

        foreach (var old in Months.Keys.OrderBy(MonthIndex).SkipLast(MaxMonths).ToList())
            Months.Remove(old);
    }

    /// <summary>
    /// 把一個產品的來源與去向整理成「誰」的清單：同一個名稱（同機器同配方）合併，沒有記錄來源的部分用
    /// <see cref="UnrecordedLabel"/> 補上。給快照用，也給即時的本月明細用。
    /// </summary>
    public static List<WhoQuantity> ToWho(ProductSources sources, IReadOnlyDictionary<string, string> names)
    {
        var byLabel = new Dictionary<string, double[]>();
        void Add(SourceSide side, int slot)
        {
            void Accumulate(string label, double quantity)
            {
                if (!byLabel.TryGetValue(label, out var entry))
                    byLabel[label] = entry = new double[2];
                entry[slot] += quantity;
            }

            foreach (var row in side.Rows)
                Accumulate(Describe(row, names), row.Quantity);
            var missing = side.Total - side.Rows.Sum(r => r.Quantity);
            if (missing > 0.5)
                Accumulate(UnrecordedLabel, missing);
        }

        Add(sources.Produced, 0);
        Add(sources.Consumed, 1);
        return byLabel.Select(kv => new WhoQuantity(kv.Key, kv.Value[0], kv.Value[1])).ToList();
    }

    /// <summary>某個月某個產品的明細；那個月沒有記錄、或當月沒有這個產品的任何來源與去向時回傳 null。</summary>
    public List<WhoQuantity>? Get(string month, string productId)
    {
        if (!Months.TryGetValue(month, out var products))
            return null;
        if (!products.TryGetValue(productId, out var entries))
            return [];
        return entries
            .Where(e => (int)e[0] < Labels.Count)
            .Select(e => new WhoQuantity(Labels[(int)e[0]], e[1], e[2]))
            .ToList();
    }

    private int LabelIndex(string label)
    {
        var index = Labels.IndexOf(label);
        if (index >= 0)
            return index;
        Labels.Add(label);
        return Labels.Count - 1;
    }

    /// <summary>一列的顯示名稱：配方是「機器：配方」；燃料、進口、出口、建設各有名稱；實體用實體名稱；其他類型原樣顯示。</summary>
    public static string Describe(SourceRow row, IReadOnlyDictionary<string, string> names)
    {
        string Name(string? id) => id is not null && names.TryGetValue(id, out var n) ? n : id ?? "";
        return row.Type switch
        {
            "recipe" => $"{Name(row.Machine)}：{Name(row.Recipe)}",
            "fuel" => "燃料",
            "import" => "進口",
            "export" => "出口",
            "construction" => "建設",
            "entity" => string.IsNullOrEmpty(row.Entity) ? "其他實體" : Name(row.Entity),
            _ => row.Type,
        };
    }

    /// <summary>"年-月-日" 的遊戲日期往前一個月，回傳 "年-月"（一年 12 個月）；格式不對回傳 null。</summary>
    public static string? PreviousMonth(string date)
    {
        if (GameApiJson.ParseDate(date) is not { } d)
            return null;
        var index = d.Year * 12 + (d.Month - 1) - 1;
        return index < 12 ? null : $"{index / 12}-{index % 12 + 1}";   // 遊戲第 1 年第 1 月之前沒有上個月
    }

    /// <summary>"年-月-日" 取到月："年-月"。</summary>
    public static string? CurrentMonth(string date) =>
        GameApiJson.ParseDate(date) is { } d ? $"{d.Year}-{d.Month}" : null;

    private static int MonthIndex(string month)
    {
        var parts = month.Split('-');
        return parts.Length == 2 && int.TryParse(parts[0], out var y) && int.TryParse(parts[1], out var m) ? y * 12 + m : 0;
    }
}
