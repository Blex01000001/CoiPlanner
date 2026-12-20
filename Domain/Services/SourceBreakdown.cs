using CoiPlanner.Domain.Models;

namespace CoiPlanner.Domain.Services;

/// <summary>堆疊長條圖的一個區段來源（例如某台機器跑某個配方）；<see cref="Values"/> 依序對應 <see cref="SourceBreakdown.Categories"/>（產出、消耗）。</summary>
public sealed record SourceSeries(string Name, double[] Values);

/// <summary>
/// 一個產品上月的來源與去向，整理成「兩根堆疊長條」：一根是產出（各配方、機器各占多少），一根是消耗。
/// </summary>
public sealed record SourceBreakdown(List<string> Categories, List<SourceSeries> Series)
{
    /// <summary>沒有記錄來源的數量（API 的總量比各列加總多的部分）。</summary>
    public const string UnrecordedName = "未記錄來源";

    public static SourceBreakdown Build(ProductSources sources, IReadOnlyDictionary<string, string> names)
    {
        // 同一個標籤（同機器同配方）合併；順序依兩側合計由大到小，大的在底部
        var totals = new Dictionary<string, double[]>();
        void Add(SourceSide side, int index)
        {
            foreach (var row in side.Rows)
            {
                var label = Describe(row, names);
                if (!totals.TryGetValue(label, out var values))
                    totals[label] = values = new double[2];
                values[index] += row.Quantity;
            }
            var missing = side.Total - side.Rows.Sum(r => r.Quantity);
            if (missing > 0.5)
            {
                if (!totals.TryGetValue(UnrecordedName, out var values))
                    totals[UnrecordedName] = values = new double[2];
                values[index] += missing;
            }
        }

        Add(sources.Produced, 0);
        Add(sources.Consumed, 1);

        var series = totals
            .OrderBy(kv => kv.Key == UnrecordedName)   // 未記錄的放最上面
            .ThenByDescending(kv => kv.Value.Sum())
            .Select(kv => new SourceSeries(kv.Key, kv.Value))
            .ToList();

        return new SourceBreakdown(
            [$"產出 {sources.Produced.Total:N0}", $"消耗 {sources.Consumed.Total:N0}"],
            series);
    }

    /// <summary>一列的顯示名稱：配方是「機器：配方」，燃料、實體各有名稱；其他類型原樣顯示。</summary>
    public static string Describe(SourceRow row, IReadOnlyDictionary<string, string> names)
    {
        string Name(string? id) => id is not null && names.TryGetValue(id, out var n) ? n : id ?? "";
        return row.Type switch
        {
            "recipe" => $"{Name(row.Machine)}：{Name(row.Recipe)}",
            "fuel" => "燃料",
            "entity" => string.IsNullOrEmpty(row.Entity) ? "其他實體" : Name(row.Entity),
            _ => row.Type,
        };
    }
}
