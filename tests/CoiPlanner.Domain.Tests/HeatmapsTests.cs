using CoiPlanner.Domain.Models;
using CoiPlanner.Domain.Services;

namespace CoiPlanner.Domain.Tests;

public class HeatmapsTests
{
    private static ResourceRow Row(string id) =>
        ResourceMetrics.Build(new GameProduct(id, id, "fluid", true), new ProductStats(100, 50, 100, [1, 1], [1, 1]), null);

    private static HistoryResponse History(params (string Id, double[] Produced, double[] Consumed, double[] Quantity)[] items) =>
        new("1851-3-1", 0, "month", "1850-12-1",
            items.ToDictionary(i => i.Id, i => new Dictionary<string, double[]> { ["produced"] = i.Produced, ["consumed"] = i.Consumed, ["quantity"] = i.Quantity }),
            []);

    [Fact]
    public void Net_DropsTheInProgressMonth_AndScalesEachRowByItsOwnMax()
    {
        var history = History(("a", [10, 0, 5, 99], [0, 10, 5, 99], [0, 0, 0, 0]), ("b", [0, 0, 0, 0], [0, 0, 0, 0], [0, 0, 0, 0]));

        var data = Heatmaps.Build(HeatmapKind.Net, [Row("a"), Row("b")], history);

        Assert.Equal(["1850-12", "1851-1", "1851-2"], data.Labels);
        var a = Assert.Single(data.Rows);   // b 整年沒變化，不佔一列
        Assert.Equal([10d, -10d, 0d], a.Values);
        Assert.Equal([1d, -1d, 0d], a.Colors);
    }

    [Fact]
    public void Net_PutsTheRowsWithTheMostRecentLossesFirst()
    {
        var history = History(("up", [5, 5, 5, 0], [0, 0, 0, 0], [0, 0, 0, 0]), ("down", [0, 0, 0, 0], [5, 5, 5, 0], [0, 0, 0, 0]));

        var data = Heatmaps.Build(HeatmapKind.Net, [Row("up"), Row("down")], history);

        Assert.Equal(["down", "up"], data.Rows.Select(r => r.Id));
    }

    [Fact]
    public void Stock_IncludesCurrentMonth_LowestRedHighestGreen()
    {
        var history = History(("a", [0, 0, 0, 0], [0, 0, 0, 0], [50, 100, 0, 100]));

        var data = Heatmaps.Build(HeatmapKind.StockLevel, [Row("a")], history);

        Assert.Equal(4, data.Labels.Count);
        Assert.Equal([0d, 1d, -1d, 1d], data.Rows[0].Colors);
    }

    [Fact]
    public void Waste_UsesTheFixedList_AndAccumulationIsRed()
    {
        var history = History(("Product_Slag", [10, 0, 0, 0], [0, 10, 0, 0], [0, 0, 0, 0]), ("Product_Iron", [1, 1, 1, 1], [0, 0, 0, 0], [0, 0, 0, 0]));

        var data = Heatmaps.Build(HeatmapKind.Waste, [Row("Product_Slag"), Row("Product_Iron")], history);

        var slag = Assert.Single(data.Rows);
        Assert.Equal("Product_Slag", slag.Id);
        Assert.Equal([-1d, 1d, 0d], slag.Colors);
    }

    [Fact]
    public void Limit_KeepsTheWorstRows()
    {
        var history = History(("up", [5, 5, 5, 0], [0, 0, 0, 0], [0, 0, 0, 0]), ("down", [0, 0, 0, 0], [5, 5, 5, 0], [0, 0, 0, 0]));

        var data = Heatmaps.Build(HeatmapKind.Net, [Row("up"), Row("down")], history, 1);

        Assert.Equal(["down"], data.Rows.Select(r => r.Id));
    }

    [Fact]
    public void Stock_WithDailyData_UsesTheDailyQuantitiesAndDayLabels()
    {
        var monthly = History(("a", [0, 0, 0, 0], [0, 0, 0, 0], [1, 2, 3, 4]));
        var daily = new HistoryResponse("1851-3-1", 0, "day", "1851-2-1",
            new() { ["a"] = new() { ["quantity"] = [10, 20, 10] } }, []);

        var data = Heatmaps.Build(HeatmapKind.StockLevel, [Row("a")], monthly, null, daily);

        Assert.True(data.Daily);
        Assert.Equal(HistoryLabels.Days(3), data.Labels);
        var row = Assert.Single(data.Rows);
        Assert.Equal([10d, 20d, 10d], row.Values);
        Assert.Equal([-1d, 1d, -1d], row.Colors);
    }

    [Fact]
    public void Stock_WithoutDailyData_StaysMonthly()
    {
        var monthly = History(("a", [0, 0, 0, 0], [0, 0, 0, 0], [1, 2, 3, 4]));

        var data = Heatmaps.Build(HeatmapKind.StockLevel, [Row("a")], monthly);

        Assert.False(data.Daily);
        Assert.Equal(4, data.Labels.Count);
    }

    [Fact]
    public void NoHistory_GivesAnEmptyMap()
    {
        Assert.Empty(Heatmaps.Build(HeatmapKind.Net, [Row("a")], null).Rows);
    }
}
