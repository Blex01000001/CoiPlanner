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
        Assert.Equal(stats.Products.Values.Sum(s => s.Produced[3]), summary.LastYearOutput);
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
    public void Stats_RealSample_HasImportAndExportArrays()
    {
        var stats = Sample<StatsResponse>("products_stats.json");

        Assert.All(stats.Products.Values, p =>
        {
            Assert.Equal(5, p.ProducedByImport!.Length);
            Assert.Equal(5, p.ConsumedByExport!.Length);
        });
    }

    [Fact]
    public void TradeLines_PickProductsWithQuantityLargestFirst()
    {
        var catalog = Sample<ProductListResponse>("products.json");
        var stats = Sample<StatsResponse>("products_stats.json");
        var rows = ResourceMetrics.BuildAll(catalog.Products, stats, null);

        var imports = ResourceMetrics.Imports(rows, ProductStats.LastMonth);
        var lifetimeExports = ResourceMetrics.Exports(rows, ProductStats.Lifetime);

        Assert.All(imports, l => Assert.True(l.Quantity > 0));
        Assert.Equal(imports.OrderByDescending(l => l.Quantity).Select(l => l.Row.Id), imports.Select(l => l.Row.Id));
        Assert.Equal(
            stats.Products.Values.Count(p => p.ProducedByImport![ProductStats.LastMonth] > 0), imports.Count);
        Assert.Equal(stats.Products.Values.Sum(p => p.ConsumedByExport![ProductStats.Lifetime]), lifetimeExports.Sum(l => l.Quantity));
    }

    [Fact]
    public void TradeLines_RowWithoutTradeData_IsSkipped()
    {
        var row = ResourceMetrics.Build(Iron, Stats([0, 0, 0, 0, 0], [0, 0, 0, 0, 0]), null);

        Assert.Empty(ResourceMetrics.Imports([row], ProductStats.LastMonth));
        Assert.Empty(ResourceMetrics.Exports([row], ProductStats.ThisYear));
    }

    [Fact]
    public void TradeChanges_CompletePeriod_ComparesDirectly()
    {
        var change = TradeChanges.Compute(150, 100, 1);

        Assert.Equal(TradeChangeKind.Change, change.Kind);
        Assert.Equal(0.5, change.Ratio, 6);
        Assert.Equal(-0.25, TradeChanges.Compute(75, 100, 1).Ratio, 6);
    }

    [Fact]
    public void TradeChanges_InProgressPeriod_ScalesThePreviousByElapsedShare()
    {
        // 本月過了一半：上月 100 按一半算是 50，現在 75 → 比同期多 50%
        var change = TradeChanges.Compute(75, 100, 0.5);

        Assert.Equal(0.5, change.Ratio, 6);
    }

    [Fact]
    public void TradeChanges_MissingOrEmptyPrevious_AndTooEarly()
    {
        Assert.Equal(TradeChangeKind.None, TradeChanges.Compute(10, null, 1).Kind);                 // 拿不到上一期
        Assert.Equal(TradeChangeKind.None, TradeChanges.Compute(10, 100, null).Kind);               // 日期不對
        Assert.Equal(TradeChangeKind.New, TradeChanges.Compute(10, 0, 1).Kind);                     // 上一期是 0
        Assert.Equal(TradeChangeKind.None, TradeChanges.Compute(0, 0, 1).Kind);                     // 兩期都是 0
        Assert.Equal(TradeChangeKind.Insufficient, TradeChanges.Compute(10, 100, 0.05).Kind);       // 月初太早
    }

    [Theory]
    [InlineData("1858-5-1", 0.5 / 30)]
    [InlineData("1858-5-30", 29.5 / 30)]
    [InlineData("abc", null)]
    public void TradeChanges_MonthFraction(string date, double? expected)
    {
        var actual = TradeChanges.MonthFraction(date);

        if (expected is null)
            Assert.Null(actual);
        else
            Assert.Equal(expected.Value, actual!.Value, 6);
    }

    [Fact]
    public void TradeChanges_YearFraction_CountsThirtyDayMonths()
    {
        Assert.Equal((3 * 30 + 10 - 0.5) / 360, TradeChanges.YearFraction("1858-4-10")!.Value, 6);
    }

    [Fact]
    public void TradeLines_ChangePerPeriod_UsesMonthBeforeFromHistory()
    {
        var iron = new GameProduct("Product_Iron", "鐵", "countable", true);
        var stats = new ProductStats(0, 0, 0, [0, 0, 0, 0, 0], [0, 0, 0, 0, 0],
            ProducedByImport: [30, 120, 500, 400, 9000], ConsumedByExport: null);
        // 近期月史 [三個月前, 兩個月前, 上月, 本月]：兩個月前進口 100
        var history = new HistoryResponse("1-1-1", 1, "month", "1-1-1", new()
        {
            [iron.Id] = new() { ["producedByImport"] = [90, 100, 120, 30] },
        }, []);
        var row = ResourceMetrics.Build(iron, stats, history);

        var lastMonth = ResourceMetrics.Imports([row], ProductStats.LastMonth, "1858-5-15").Single();
        var thisMonth = ResourceMetrics.Imports([row], ProductStats.ThisMonth, "1858-5-15").Single();
        var thisYear = ResourceMetrics.Imports([row], ProductStats.ThisYear, "1858-5-15").Single();
        var lifetime = ResourceMetrics.Imports([row], ProductStats.Lifetime, "1858-5-15").Single();

        Assert.Equal(0.2, lastMonth.Change.Ratio, 6);                       // 120 比 100 多 20%
        Assert.Equal(30 / (120 * (14.5 / 30)) - 1, thisMonth.Change.Ratio, 6); // 本月按已過的 14.5 天換算
        Assert.Equal(TradeChangeKind.Change, thisYear.Change.Kind);            // 500 比去年 400（按比例）
        Assert.Equal(TradeChangeKind.None, lifetime.Change.Kind);              // 累計沒有上一期
        Assert.Equal(TradeChangeKind.None, ResourceMetrics.Imports([row], ProductStats.ThisMonth).Single().Change.Kind);   // 沒有遊戲日期
    }

    [Theory]
    [InlineData("Product_Hydrogen", "HYDR")]
    [InlineData("Product_Steel", "STEE")]
    [InlineData("Product_Copper", "COPP")]
    [InlineData("Product_Limestone", "LIME")]
    [InlineData("Product_Coal", "COAL")]
    [InlineData("Product_FuelGas", "FUEG")]
    [InlineData("Product_ConcreteSlab", "CONS")]
    [InlineData("Product_VehicleParts", "VEHP")]
    [InlineData("Product_ConstructionParts4", "CONP4")]
    [InlineData("Product_Electronics2", "ELEC2")]
    [InlineData("Product_Fertilizer2", "FERT2")]
    [InlineData("Product_PCB", "PCB")]
    [InlineData("Product_MicrochipsStage1A", "MICS1A")]
    [InlineData("Product_Virtual_PollutedAir", "VIRPA")]
    [InlineData("Product_IronScrapPressed", "IROSP")]
    [InlineData("Product_IronScrap", "IROS")]
    public void ProductCodes_Abbreviate_FollowsTheOfficialStyle(string id, string expected) =>
        Assert.Equal(expected, ProductCodes.Abbreviate(id));

    [Fact]
    public void ProductCodes_RealCatalog_AllNonEmptyAndMostlyDistinct()
    {
        var catalog = Sample<ProductListResponse>("products_locked.json");

        var codes = catalog.Products.Select(p => ProductCodes.Abbreviate(p.Id)).ToList();

        Assert.All(codes, c => Assert.False(string.IsNullOrWhiteSpace(c)));
        Assert.All(codes, c => Assert.True(c.Length <= 8, c));
        var duplicates = catalog.Products.GroupBy(p => ProductCodes.Abbreviate(p.Id)).Where(g => g.Count() > 1)
            .Select(g => g.Key + "=" + string.Join("/", g.Select(p => p.Id))).ToList();
        Assert.True(codes.Distinct().Count() > codes.Count * 0.9, "縮寫大多不重複；重複的：" + string.Join("; ", duplicates));
    }

    [Fact]
    public void Sparkline_ScalesToBox_TopIsMax()
    {
        var points = Sparkline.Points([0, 5, 10], 100, 10, padding: 0);

        Assert.Equal("0,10 50,5 100,0", points);
    }

    [Fact]
    public void Sparkline_FlatSeriesIsHorizontalMiddleLine_AndTooShortIsEmpty()
    {
        Assert.Equal("0,5 100,5", Sparkline.Points([7, 7], 100, 10));
        Assert.Equal("", Sparkline.Points([7], 100, 10));
        Assert.Equal("", Sparkline.Points([], 100, 10));
    }

    [Fact]
    public void Sparkline_RealTrendSample_HasOnePointPerDay()
    {
        var trend = Sample<HistoryResponse>("products_trend_120.json");
        var series = trend.Products["Product_Iron"]["quantity"];

        var points = Sparkline.Points(series, 80, 16);

        Assert.True(series.Length >= 100);   // 120 天（遊戲只保留約 4 個月）
        Assert.Equal(series.Length, points.Split(' ').Length);
    }

    // 警報用的月史：produced／consumed／quantity 各 4 格（3 個完整月＋現在）
    private static HistoryResponse AlertHistory(string id, double[] produced, double[] consumed, double[] quantity) =>
        new("1-1-1", 1, "month", "1-1-1", new() { [id] = new() { ["produced"] = produced, ["consumed"] = consumed, ["quantity"] = quantity } }, []);

    private static ResourceRow AlertRow(double quantity) =>
        ResourceMetrics.Build(Iron, Stats([0, 0, 0, 0, 0], [0, 0, 0, 0, 0], quantity: quantity), null);

    [Fact]
    public void StockAlerts_NegativeNetAndFallingStock_MonthsLeftFromAverage()
    {
        // 三個月淨 -10、-20、-30（平均 -20），存量逐月下降到現在 100 → 還能撐 5 個月 → 警告
        var history = AlertHistory(Iron.Id, [0, 0, 0, 0], [10, 20, 30, 5], [400, 300, 200, 100]);

        var alert = Assert.Single(StockAlerts.Evaluate([AlertRow(100)], history));

        Assert.Equal(AlertLevel.Warning, alert.Level);
        Assert.Equal(5, alert.MonthsLeft);
        Assert.Equal(-20, alert.AverageNetPerMonth);
    }

    [Fact]
    public void StockAlerts_LessThanThreeMonthsLeft_IsCritical()
    {
        var history = AlertHistory(Iron.Id, [0, 0, 0, 0], [10, 20, 30, 5], [400, 300, 200, 30]);

        Assert.Equal(AlertLevel.Critical, Assert.Single(StockAlerts.Evaluate([AlertRow(30)], history)).Level);
    }

    [Fact]
    public void StockAlerts_TwelveMonthsOrMore_NoAlert()
    {
        var history = AlertHistory(Iron.Id, [0, 0, 0, 0], [10, 20, 30, 5], [4000, 3000, 2000, 1000]);   // 1000 ÷ 20 = 50 個月

        Assert.Empty(StockAlerts.Evaluate([AlertRow(1000)], history));
    }

    [Theory]
    [InlineData(new double[] { 10, 20, 30, 5 }, new double[] { 0, 0, 35, 5 }, new double[] { 400, 300, 200, 100 })]   // 第三個月淨產量是 +5，不是負的
    [InlineData(new double[] { 10, 20, 30, 5 }, new double[] { 0, 0, 0, 0 }, new double[] { 400, 300, 350, 100 })]   // 存量中間回升
    [InlineData(new double[] { 10, 20, 30, 5 }, new double[] { 0, 0, 0, 0 }, new double[] { 400, 300, 200, 200 })]   // 存量持平不算下降
    public void StockAlerts_RuleNotMet_NoAlert(double[] consumed, double[] produced, double[] quantity)
    {
        var history = AlertHistory(Iron.Id, produced, consumed, quantity);

        Assert.Empty(StockAlerts.Evaluate([AlertRow(100)], history));
    }

    [Fact]
    public void StockAlerts_NotEnoughHistoryOrNoHistory_NoAlert()
    {
        var shortHistory = AlertHistory(Iron.Id, [0, 0], [10, 5], [200, 100]);

        Assert.Empty(StockAlerts.Evaluate([AlertRow(100)], shortHistory));
        Assert.Empty(StockAlerts.Evaluate([AlertRow(100)], null));
    }

    [Fact]
    public void StockAlerts_SortedByMonthsLeft_AndLockedProductsSkipped()
    {
        var a = new GameProduct("A", "甲", "countable", true);
        var b = new GameProduct("B", "乙", "countable", true);
        var locked = new GameProduct("L", "丙", "countable", false);
        ResourceRow Row(GameProduct p, double quantity) => ResourceMetrics.Build(p, Stats([0, 0, 0, 0, 0], [0, 0, 0, 0, 0], quantity: quantity), null);
        var history = new HistoryResponse("1-1-1", 1, "month", "1-1-1", new()
        {
            ["A"] = new() { ["produced"] = [0, 0, 0, 0], ["consumed"] = [10, 10, 10, 1], ["quantity"] = [100, 90, 80, 70] },   // 70 ÷ 10 = 7 個月
            ["B"] = new() { ["produced"] = [0, 0, 0, 0], ["consumed"] = [10, 10, 10, 1], ["quantity"] = [100, 90, 80, 20] },   // 2 個月
            ["L"] = new() { ["produced"] = [0, 0, 0, 0], ["consumed"] = [10, 10, 10, 1], ["quantity"] = [100, 90, 80, 10] },
        }, []);

        var alerts = StockAlerts.Evaluate([Row(a, 70), Row(b, 20), Row(locked, 10)], history);

        Assert.Equal(["B", "A"], alerts.Select(x => x.Row.Id));
    }

    [Fact]
    public void StockAlerts_NewlyCritical_ReportsOnlyOnEntry()
    {
        var a = new GameProduct("A", "甲", "countable", true);
        var b = new GameProduct("B", "乙", "countable", true);
        ResourceRow Row(GameProduct p, double quantity) => ResourceMetrics.Build(p, Stats([0, 0, 0, 0, 0], [0, 0, 0, 0, 0], quantity: quantity), null);
        var history = new HistoryResponse("1-1-1", 1, "month", "1-1-1", new()
        {
            ["A"] = new() { ["produced"] = [0, 0, 0, 0], ["consumed"] = [10, 10, 10, 1], ["quantity"] = [100, 90, 80, 20] },   // 2 個月：危急
            ["B"] = new() { ["produced"] = [0, 0, 0, 0], ["consumed"] = [10, 10, 10, 1], ["quantity"] = [100, 90, 80, 70] },   // 7 個月：警告
        }, []);
        var previous = new HashSet<string>();

        var first = StockAlerts.NewlyCritical(StockAlerts.Evaluate([Row(a, 20), Row(b, 70)], history), previous);
        var again = StockAlerts.NewlyCritical(StockAlerts.Evaluate([Row(a, 20), Row(b, 70)], history), previous);
        var cleared = StockAlerts.NewlyCritical([], previous);
        var reentered = StockAlerts.NewlyCritical(StockAlerts.Evaluate([Row(a, 20)], history), previous);

        Assert.Equal(["A"], first.Select(x => x.Row.Id));
        Assert.Empty(again);
        Assert.Empty(cleared);
        Assert.Equal(["A"], reentered.Select(x => x.Row.Id));
    }

    // 突增用的月史：produced 是「前 3 個完整月、上月、進行中的本月」
    private static HistoryResponse SurgeHistory(params double[] produced) =>
        new("1-1-16", 1, "month", "1-1-16", new() { [Iron.Id] = new() { ["produced"] = produced } }, []);

    [Fact]
    public void ProductionSurges_LastMonthAboveAverage_IsReportedWithRatio()
    {
        // 前 3 個月平均 100，上月 125 → +25%；最後一格（本月進行中）不看
        var surge = Assert.Single(ProductionSurges.Evaluate([AlertRow(0)], SurgeHistory(90, 100, 110, 125, 3)));

        Assert.Equal(100, surge.AverageProduced);
        Assert.Equal(125, surge.LastMonthProduced);
        Assert.Equal(0.25, surge.Ratio, 6);
        Assert.Equal(SurgeLevel.Large, surge.Level);
    }

    [Theory]
    [InlineData(120, SurgeLevel.Large)]
    [InlineData(119, SurgeLevel.Medium)]
    [InlineData(110, SurgeLevel.Medium)]
    [InlineData(109, SurgeLevel.Small)]
    [InlineData(105, SurgeLevel.Small)]
    public void ProductionSurges_ThresholdsPickHighestMatchingLevel(double lastMonth, SurgeLevel expected) =>
        Assert.Equal(expected, Assert.Single(ProductionSurges.Evaluate([AlertRow(0)], SurgeHistory(100, 100, 100, lastMonth, 0))).Level);

    [Theory]
    [InlineData(104)]   // 不到 5%
    [InlineData(100)]
    [InlineData(10)]    // 減產
    public void ProductionSurges_BelowThreshold_NoSurge(double lastMonth) =>
        Assert.Empty(ProductionSurges.Evaluate([AlertRow(0)], SurgeHistory(100, 100, 100, lastMonth, 0)));

    [Fact]
    public void ProductionSurges_NoBaselineOrNotEnoughMonths_NoSurge()
    {
        Assert.Empty(ProductionSurges.Evaluate([AlertRow(0)], SurgeHistory(0, 0, 0, 50, 0)));    // 原本沒在生產
        Assert.Empty(ProductionSurges.Evaluate([AlertRow(0)], SurgeHistory(100, 100, 150, 0)));   // 只有 3 個完整月
        Assert.Empty(ProductionSurges.Evaluate([AlertRow(0)], null));
    }

    [Fact]
    public void ProductionSurges_SortedByLevelThenRatio()
    {
        var a = new GameProduct("A", "甲", "countable", true);
        var b = new GameProduct("B", "乙", "countable", true);
        var c = new GameProduct("C", "丙", "countable", true);
        ResourceRow Row(GameProduct p) => ResourceMetrics.Build(p, Stats([0, 0, 0, 0, 0], [0, 0, 0, 0, 0], quantity: 0), null);
        var history = new HistoryResponse("1-1-16", 1, "month", "1-1-16", new()
        {
            ["A"] = new() { ["produced"] = [100, 100, 100, 107, 0] },
            ["B"] = new() { ["produced"] = [100, 100, 100, 150, 0] },
            ["C"] = new() { ["produced"] = [100, 100, 100, 130, 0] },
        }, []);

        var surges = ProductionSurges.Evaluate([Row(a), Row(b), Row(c)], history);

        Assert.Equal(["B", "C", "A"], surges.Select(x => x.Row.Id));
    }

    [Fact]
    public void SourceSnapshots_AddMonth_StoresPerProductSegmentsWithSharedLabels()
    {
        var sources = Sample<SourcesResponse>("products_sources.json");
        var data = new SourceSnapshotData { GameId = "g" };

        data.AddMonth("1852-6", sources);

        var iron = data.Get("1852-6", "Product_Iron")!;
        Assert.Contains(iron, w => w.Label.Contains("：") && w.Produced == 360 && w.Consumed == 0);   // 金属铸造机：铁水 → 铁
        Assert.Contains(iron, w => w.Consumed == 360 && w.Produced == 0);
        Assert.Equal(data.Labels.Count, data.Labels.Distinct().Count());   // 標籤只存一份
        Assert.Null(data.Get("1852-5", "Product_Iron"));   // 沒有記錄的月份
        Assert.Equal("1852-6", data.FirstMonth);
    }

    [Fact]
    public void SourceSnapshots_RowsShortOfTotal_AddsUnrecorded_AndSurvivesJsonRoundTrip()
    {
        var sources = new SourcesResponse("1-1-1", 1, "lastMonth", new()
        {
            ["P"] = new ProductSources(
                new SourceSide(100, [new SourceRow("recipe", 60, "R", "M", null)]),
                new SourceSide(5, [new SourceRow("export", 5, null, null, null)])),
        }, new() { ["R"] = "配方", ["M"] = "機器" }, []);
        var data = new SourceSnapshotData { GameId = "g" };
        data.AddMonth("5-3", sources);

        var again = System.Text.Json.JsonSerializer.Deserialize<SourceSnapshotData>(System.Text.Json.JsonSerializer.Serialize(data))!;
        var who = again.Get("5-3", "P")!;

        Assert.Equal("g", again.GameId);
        Assert.Contains(who, w => w.Label == "機器：配方" && w.Produced == 60);
        Assert.Contains(who, w => w.Label == SourceSnapshotData.UnrecordedLabel && w.Produced == 40);
        Assert.Contains(who, w => w.Label == "出口" && w.Consumed == 5);
    }

    [Fact]
    public void SourceSnapshots_OldMonthsArePruned()
    {
        var empty = new SourcesResponse("1-1-1", 1, "lastMonth", [], [], []);
        var data = new SourceSnapshotData();

        for (var i = 0; i < SourceSnapshotData.MaxMonths + 5; i++)
            data.AddMonth($"{1850 + i / 12}-{i % 12 + 1}", empty);

        Assert.Equal(SourceSnapshotData.MaxMonths, data.Months.Count);
        Assert.False(data.HasMonth("1850-1"));
    }

    [Theory]
    [InlineData("1858-5-1", "1858-4")]
    [InlineData("1858-1-20", "1857-12")]
    [InlineData("1-1-5", null)]
    [InlineData("abc", null)]
    public void SourceSnapshots_PreviousMonth_RollsOverYear(string date, string? expected) =>
        Assert.Equal(expected, SourceSnapshotData.PreviousMonth(date));

    [Fact]
    public void MonthlyWho_UsesSnapshotsThenLiveThisMonth_AndFallsBackToCategories()
    {
        var view = new HistoryView(
            ["1858-3", "1858-4", "1858-5"], [10, 20, 5], [8, 20, 3], ["1858-3", "1858-4", "1858-5"], [0, 0, 0], [0, 0, 0],
            [new CategorySeries("建築生產", [10, 20, 5])], [new CategorySeries("工廠配方", [8, 20, 3])]);
        var data = new SourceSnapshotData();
        data.AddMonth("1858-4", new SourcesResponse("1-1-1", 1, "lastMonth", new()
        {
            ["P"] = new ProductSources(new SourceSide(20, [new SourceRow("recipe", 20, "R", "M", null)]), new SourceSide(0, [])),
        }, new() { ["R"] = "配方", ["M"] = "裝配機 IV" }, []));
        List<WhoQuantity> live = [new WhoQuantity("裝配機 IV：配方", 5, 0), new WhoQuantity("出口", 0, 3)];

        var chart = MonthlyWho.Build(view, data, "P", "1858-5", live);

        var origin = chart.Origins.Single(s => s.Name == "裝配機 IV：配方");
        Assert.Equal([0.0, 20.0, 5.0], origin.Values);                          // 3 月沒有快照→分類；4 月快照；5 月即時
        Assert.Equal([10.0, 0.0, 0.0], chart.Origins.Single(s => s.Name == "建築生產" + MonthlyWho.CategorySuffix).Values);
        Assert.Equal("出口", chart.Sinks.Single(s => s.Name == "出口").Name);
        Assert.Equal(1, chart.MonthsWithoutBreakdown);
        Assert.Equal("1858-4", chart.FirstRecordedMonth);
        Assert.StartsWith("建築生產", chart.Origins[0].Name);                      // 分類在最底下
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
