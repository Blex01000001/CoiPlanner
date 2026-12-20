using CoiPlanner.Domain.Models;
using CoiPlanner.Domain.Services;

namespace CoiPlanner.Domain.Tests;

public class ResourceMetricsTests
{
    private static T Sample<T>(string name) =>
        GameApiJson.Parse<T>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", name)));

    private static readonly GameProduct Iron = new("Product_Iron", "鐵", "countable", true);

    private static ProductStats Stats(double[] produced, double[] consumed, double quantity = 1000, double stored = 500, double capacity = 1000) =>
        new(quantity, stored, capacity, produced, consumed);

    private static HistoryResponse History(string id, double[] produced, double[] consumed) =>
        new("1-1-1", 1, "month", "1-1-1",
            new() { [id] = new() { ["produced"] = produced, ["consumed"] = consumed } }, []);

    [Fact]
    public void Parse_RealSamples_AllEndpoints()
    {
        var info = Sample<GameInfo>("game-info.json");
        Assert.False(string.IsNullOrEmpty(info.SessionId));
        Assert.Equal((1852, 7, 6), GameApiJson.ParseDate(info.Date));

        Assert.Equal("none", Sample<ServerInfo>("server-info.json").OtherOrigins);

        var catalog = Sample<ProductListResponse>("products.json");
        Assert.NotEmpty(catalog.Products);
        Assert.All(catalog.Products, p => Assert.True(p.IsUnlocked));

        var stats = Sample<StatsResponse>("products_stats_pinned.json");
        Assert.Equal(13, stats.Products.Count);
        Assert.Equal(5, stats.Products["Product_Iron"].Produced.Length);

        var history = Sample<HistoryResponse>("products_history_month.json");
        Assert.Equal(13, history.Products["Product_Iron"]["produced"].Length);

        var sources = Sample<SourcesResponse>("products_sources.json");
        Assert.Equal("lastMonth", sources.Period);
        var row = sources.Products["Product_Iron"].Produced.Rows[0];
        Assert.Equal("recipe", row.Type);
        Assert.Equal("IronCasting", row.Recipe);
        Assert.True(sources.Names.ContainsKey("IronCasting"));
    }

    [Fact]
    public void Parse_ErrorSample_IsJsonError()
    {
        var error = Sample<GameApiError>("error_404.json");

        Assert.Equal("unknownRoute", error.Error);
    }

    [Fact]
    public void BuildAll_RealSamples_NetAndRatio()
    {
        var catalog = Sample<ProductListResponse>("products.json");
        var stats = Sample<StatsResponse>("products_stats_pinned.json");

        var rows = ResourceMetrics.BuildAll(catalog.Products, stats, null);

        var iron = Assert.Single(rows, r => r.Id == "Product_Iron");
        Assert.Equal(11595, iron.Quantity);
        Assert.Equal(0, iron.NetLastMonth);   // 上月產出 360、消耗 360
        Assert.Equal(9252.0 / 9258, iron.CapacityRatio!.Value, 6);
        Assert.Null(iron.MonthsLeft);
    }

    [Fact]
    public void BuildAll_LockedProducts_OnlyWhenRequested_AsZeros()
    {
        var locked = new GameProduct("Product_MoxRod", "MOX", "countable", false);
        var stats = new StatsResponse("1-1-1", 1, new() { [Iron.Id] = Stats([0, 0, 0, 0, 0], [0, 0, 0, 0, 0]) }, []);

        var without = ResourceMetrics.BuildAll([Iron, locked], stats, null);
        var with = ResourceMetrics.BuildAll([Iron, locked], stats, null, includeLocked: true);

        Assert.Single(without);
        Assert.Equal([Iron.Id, locked.Id], with.Select(r => r.Id));
        Assert.Equal(0, with[1].Quantity);
        Assert.Null(with[1].CapacityRatio);
        Assert.Null(with[1].MonthsLeft);
    }

    [Fact]
    public void HistoryLabels_RealSamples_MatchSeriesLength()
    {
        var month = Sample<HistoryResponse>("products_history_month.json");
        var day = Sample<HistoryResponse>("products_history_day.json");
        var monthLength = month.Products["Product_Iron"]["produced"].Length;
        var dayLength = day.Products["Product_Iron"]["quantity"].Length;

        var months = HistoryLabels.Months(month.Start, monthLength);
        var days = HistoryLabels.Days(dayLength);

        Assert.Equal("1851-7", months[0]);
        Assert.Equal("1852-7", months[^1]);   // 最後一格是本月（遊戲日期 1852-7-6）
        Assert.Equal("今天", days[^1]);
        Assert.Equal("-30 天", days[0]);
    }

    [Fact]
    public void HistoryLabels_Months_RollOverYear()
    {
        Assert.Equal(["5-11", "5-12", "6-1"], HistoryLabels.Months("5-11-1", 3));
        Assert.Equal(["1", "2"], HistoryLabels.Months("?", 2));
    }

    [Fact]
    public void Summarize_RealSamples_SumsUnlockedRows()
    {
        var catalog = Sample<ProductListResponse>("products_locked.json");
        var stats = Sample<StatsResponse>("products_stats.json");
        var rows = ResourceMetrics.BuildAll(catalog.Products, stats, null, includeLocked: true);

        var summary = ResourceMetrics.Summarize(rows);

        Assert.Equal(stats.Products.Values.Sum(s => s.Quantity), summary.UnitsInStock);
        Assert.Equal(stats.Products.Count, summary.UnlockedProducts);   // 未解鎖的不算
        Assert.Equal(stats.Products.Values.Sum(s => s.Produced[4]), summary.LifetimeOutput);
        Assert.Equal(summary.Stored / summary.StorageCapacity, summary.StorageLoad);
        Assert.InRange(summary.ActiveProducts, 1, summary.UnlockedProducts);
    }

    [Fact]
    public void Summarize_Empty_HasNoStorageLoad()
    {
        var summary = ResourceMetrics.Summarize([]);

        Assert.Null(summary.StorageLoad);
        Assert.Equal(0, summary.ActiveProducts);
    }

    [Fact]
    public void HistoryRanges_MonthlyRanges_UseOneMonthlyResponseForBothCharts()
    {
        var monthly = Sample<HistoryResponse>("products_history_month_with_stock.json");

        var view = HistoryRanges.Build(HistoryRange.Year1, "Product_Iron", monthly, null);

        Assert.Equal(13, view.Produced.Length);   // 12 個完成的月＋本月
        Assert.Equal(view.Produced.Length, view.Quantity.Length);
        Assert.Equal(view.FlowLabels, view.StockLabels);   // 同一個橫軸
        var start = GameApiJson.ParseDate(monthly.Start)!.Value;
        Assert.Equal($"{start.Year}-{start.Month}", view.StockLabels[0]);
        Assert.StartsWith("produced,consumed,quantity,stored,", HistoryRanges.MonthSeries(HistoryRange.Year1));
        Assert.Contains("consumedByExport", HistoryRanges.MonthSeries(HistoryRange.Year1));
    }

    [Fact]
    public void HistoryRanges_Days30_StockFromDailyFlowsFromMonthly()
    {
        var monthly = Sample<HistoryResponse>("products_history_month.json");
        var daily = Sample<HistoryResponse>("products_history_day.json");

        var view = HistoryRanges.Build(HistoryRange.Days30, "Product_Iron", monthly, daily);

        Assert.Equal(31, view.Quantity.Length);   // 30 天＋今天
        Assert.Equal("今天", view.StockLabels[^1]);
        Assert.Equal(13, view.Produced.Length);
        Assert.StartsWith("produced,consumed,producedBy", HistoryRanges.MonthSeries(HistoryRange.Days30));
        Assert.DoesNotContain("quantity", HistoryRanges.MonthSeries(HistoryRange.Days30));
        Assert.True(HistoryRanges.StockIsDaily(HistoryRange.Days30));
    }

    [Fact]
    public void HistoryRanges_UnknownProduct_GivesEmptySeries()
    {
        var monthly = Sample<HistoryResponse>("products_history_month_with_stock.json");

        var view = HistoryRanges.Build(HistoryRange.Year5, "Product_Nope", monthly, null);

        Assert.Empty(view.Produced);
        Assert.Empty(view.Quantity);
    }

    [Fact]
    public void HistoryRanges_MonthCount_GrowsWithRange()
    {
        var counts = HistoryRanges.All.Select(HistoryRanges.MonthCount).ToList();

        Assert.Equal(counts.OrderBy(c => c), counts);
        Assert.Equal(120, HistoryRanges.MonthCount(HistoryRange.Year10));
        Assert.Equal(["30 天", "180 天", "1 年", "5 年", "10 年"], HistoryRanges.All.Select(HistoryRanges.Label));
    }

    [Fact]
    public void SourceBreakdown_RealSample_TwoBarsWithSegmentsPerSource()
    {
        var sources = Sample<SourcesResponse>("products_sources.json");

        var diesel = SourceBreakdown.Build(sources.Products["Product_Diesel"], sources.Names);

        Assert.Equal(["產出 504", "消耗 77"], diesel.Categories);
        // 產出：三個配方；消耗：燃料 65 與橡膠配方 12
        Assert.Equal(504, diesel.Series.Sum(s => s.Values[0]));
        Assert.Equal(77, diesel.Series.Sum(s => s.Values[1]));
        Assert.Contains(diesel.Series, s => s.Name == "燃料" && s.Values[1] == 65);
        Assert.DoesNotContain(diesel.Series, s => s.Name == SourceBreakdown.UnrecordedName);
        // 大的區段在前
        Assert.True(diesel.Series[0].Values.Sum() >= diesel.Series[1].Values.Sum());
    }

    [Fact]
    public void SourceBreakdown_RowsShortOfTotal_AddsUnrecordedSegment()
    {
        var side = new SourceSide(100, [new SourceRow("recipe", 60, "R", "M", null)]);
        var none = new SourceSide(0, []);

        var result = SourceBreakdown.Build(new ProductSources(side, none), new Dictionary<string, string> { ["R"] = "配方", ["M"] = "機器" });

        Assert.Equal("機器：配方", result.Series[0].Name);
        Assert.Equal(40, result.Series[^1].Values[0]);
        Assert.Equal(SourceBreakdown.UnrecordedName, result.Series[^1].Name);
    }

    [Fact]
    public void SourceBreakdown_SameSourceOnBothSides_IsOneSeries()
    {
        var produced = new SourceSide(10, [new SourceRow("recipe", 10, "R", "M", null)]);
        var consumed = new SourceSide(4, [new SourceRow("recipe", 4, "R", "M", null)]);

        var result = SourceBreakdown.Build(new ProductSources(produced, consumed), new Dictionary<string, string>());

        var only = Assert.Single(result.Series);
        Assert.Equal([10.0, 4.0], only.Values);
    }

    [Fact]
    public void HistoryRanges_RealSample_OriginsAndSinksSumToTotals()
    {
        var monthly = Sample<HistoryResponse>("products_history_month_with_stock.json");

        foreach (var id in monthly.Products.Keys)
        {
            var view = HistoryRanges.Build(HistoryRange.Year1, id, monthly, null);

            for (var i = 0; i < view.Produced.Length; i++)
                Assert.Equal(view.Produced[i], view.Origins.Sum(s => s.Values[i]), 6);   // 來源各類加起來就是總產出

            // 去向：各類（不含丟棄）加起來等於總消耗；每個月的總消耗大於等於其他各類
            for (var i = 0; i < view.Consumed.Length; i++)
            {
                var withoutDumped = view.Sinks.Where(s => s.Name != FlowCategories.DumpedLabel).Sum(s => s.Values[i]);
                Assert.Equal(view.Consumed[i], withoutDumped, 6);
            }
        }
    }

    [Fact]
    public void HistoryRanges_Categories_DropAllZeroSeries_AndLabelInChinese()
    {
        var monthly = Sample<HistoryResponse>("products_history_month_with_stock.json");

        var diesel = HistoryRanges.Build(HistoryRange.Year1, "Product_Diesel", monthly, null);

        Assert.Equal(["建築生產"], diesel.Origins.Select(o => o.Name));   // 柴油只有建築生產，其他類別全是 0
        Assert.Contains(diesel.Sinks, s => s.Name == FlowCategories.RecipesLabel);
        Assert.Contains(diesel.Sinks, s => s.Name == "燃料");
        Assert.DoesNotContain(diesel.Sinks, s => s.Name == "出口");
    }

    [Fact]
    public void HistoryRanges_RecipesSink_IsConsumedMinusOtherParts_NeverNegative()
    {
        var monthly = new HistoryResponse("1-1-1", 1, "month", "1-1-1", new()
        {
            ["P"] = new()
            {
                ["produced"] = [10, 10], ["consumed"] = [10, 5],
                ["consumedByExport"] = [4, 9],   // 第二個月比總消耗還多（不該發生），工廠配方不能變負
                ["consumedAsFuel"] = [1, 0], ["dumped"] = [3, 0],
            },
        }, []);

        var view = HistoryRanges.Build(HistoryRange.Days180, "P", monthly, null);

        Assert.Equal([5.0, 0.0], view.Sinks.Single(s => s.Name == FlowCategories.RecipesLabel).Values);
        Assert.Equal([3.0, 0.0], view.Sinks.Single(s => s.Name == FlowCategories.DumpedLabel).Values);
    }

    [Fact]
    public void ServerInfo_AllowsOtherOrigins_OnlyForGetModes()
    {
        Assert.False(new ServerInfo("1-1-1", 1, 3073, "none").AllowsOtherOrigins);
        Assert.True(new ServerInfo("1-1-1", 1, 3073, "get").AllowsOtherOrigins);
        Assert.True(new ServerInfo("1-1-1", 1, 3073, "getAndPost").AllowsOtherOrigins);
    }

    [Fact]
    public void CapacityRatio_NoStorage_IsNull()
    {
        Assert.Null(ResourceMetrics.CapacityRatio(10, 0));
        Assert.Equal(0.5, ResourceMetrics.CapacityRatio(50, 100));
    }

    [Fact]
    public void MonthsLeft_NegativeNet_DividesQuantity()
    {
        Assert.Equal(5, ResourceMetrics.MonthsLeft(100, -20));
        Assert.Null(ResourceMetrics.MonthsLeft(100, 0));
        Assert.Null(ResourceMetrics.MonthsLeft(100, 30));
    }

    [Fact]
    public void Build_NetNegative_UsesLastMonthNet()
    {
        var row = ResourceMetrics.Build(Iron, Stats([5, 100, 0, 0, 0], [8, 150, 0, 0, 0], quantity: 500), null);

        Assert.Equal(-50, row.NetLastMonth);
        Assert.True(row.IsNetNegative);
        Assert.Equal(10, row.MonthsLeft);
        Assert.False(row.MonthsLeftUsesAverage);
    }

    [Fact]
    public void Build_LastMonthEmpty_FallsBackToRecentAverage()
    {
        // 最近完整月淨產量 -30、-60、-90，最後一格（進行中）不算；上月（stats）全 0
        var history = History(Iron.Id, [0, 100, 100, 100, 7], [0, 130, 160, 190, 9]);

        var row = ResourceMetrics.Build(Iron, Stats([0, 0, 0, 0, 0], [0, 0, 0, 0, 0], quantity: 600), history);

        Assert.Equal(0, row.NetLastMonth);
        Assert.Equal(10, row.MonthsLeft);   // 600 ÷ 60
        Assert.True(row.MonthsLeftUsesAverage);
    }

    [Fact]
    public void Build_LastMonthHasFlow_IgnoresHistory()
    {
        var history = History(Iron.Id, [0, 0, 0, 0, 0], [0, 900, 900, 900, 0]);

        var row = ResourceMetrics.Build(Iron, Stats([0, 10, 0, 0, 0], [0, 20, 0, 0, 0], quantity: 100), history);

        Assert.Equal(10, row.MonthsLeft);
        Assert.False(row.MonthsLeftUsesAverage);
    }

    [Fact]
    public void RecentAverageNet_FewerThanThreeFinishedMonths_UsesWhatExists()
    {
        // 完整月只有兩個（淨 0、-20），最後一格是進行中的月份；平均 -10
        Assert.Equal(-10, ResourceMetrics.RecentAverageNet([0, 10, 5], [0, 30, 1]));
    }

    [Fact]
    public void RecentAverageNet_NoFinishedMonth_IsNull()
    {
        Assert.Null(ResourceMetrics.RecentAverageNet([7], [9]));
        Assert.Null(ResourceMetrics.RecentAverageNet(null, null));
    }

    [Fact]
    public void Flags_NearFullIsAboveNinetyPercent()
    {
        var full = ResourceMetrics.Build(Iron, Stats([0, 0, 0, 0, 0], [0, 0, 0, 0, 0], stored: 950, capacity: 1000), null);
        var edge = ResourceMetrics.Build(Iron, Stats([0, 0, 0, 0, 0], [0, 0, 0, 0, 0], stored: 900, capacity: 1000), null);

        Assert.True(full.IsNearFull);
        Assert.False(edge.IsNearFull);
    }
}
