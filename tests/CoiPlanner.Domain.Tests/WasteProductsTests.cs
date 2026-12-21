using CoiPlanner.Domain.Models;
using CoiPlanner.Domain.Services;

namespace CoiPlanner.Domain.Tests;

public class WasteProductsTests
{
    private static ResourceRow Row(string id, double net) =>
        ResourceMetrics.Build(new GameProduct(id, id, "fluid", true), new ProductStats(100, 50, 100, [net > 0 ? net : 0, net > 0 ? net : 0], [net < 0 ? -net : 0, 0]), null);

    [Fact]
    public void Select_KeepsOnlyWasteInFixedOrder_AndSkipsMissing()
    {
        var rows = new[] { Row("Product_Iron", 1), Row("Product_Slag", 5), Row("Product_Exhaust", 2) };

        var waste = WasteProducts.Select(rows);

        Assert.Equal(["Product_Exhaust", "Product_Slag"], waste.Select(r => r.Id));
    }

    [Fact]
    public void IsAccumulating_WhenProducedMoreThanConsumedLastMonth()
    {
        Assert.True(WasteProducts.IsAccumulating(Row("Product_Slag", 5)));
        Assert.False(WasteProducts.IsAccumulating(Row("Product_Waste", -5)));
        Assert.False(WasteProducts.IsAccumulating(Row("Product_Waste", 0)));
    }

    [Fact]
    public void Ids_AllExistInTheRecordedGame()
    {
        var catalog = GameApiJson.Parse<ProductListResponse>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", "products_locked.json")));
        var known = catalog.Products.Select(p => p.Id).ToHashSet();

        Assert.All(WasteProducts.Ids, id => Assert.Contains(id, known));
    }
}
