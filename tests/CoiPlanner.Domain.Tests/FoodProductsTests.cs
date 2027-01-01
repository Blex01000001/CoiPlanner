using CoiPlanner.Domain.Models;
using CoiPlanner.Domain.Services;

namespace CoiPlanner.Domain.Tests;

public class FoodProductsTests
{
    private static ResourceRow Row(string id) =>
        ResourceMetrics.Build(new GameProduct(id, id, "countable", true), new ProductStats(100, 50, 100, [1, 1], [1, 1]), null);

    [Fact]
    public void Select_KeepsOnlyFoodInFixedOrder_AndSkipsMissing()
    {
        var rows = new[] { Row("Product_Iron"), Row("Product_Bread"), Row("Product_Potato"), Row("Product_Wheat") };

        Assert.Equal(["Product_Potato", "Product_Bread"], FoodProducts.Select(rows).Select(r => r.Id));
    }

    [Fact]
    public void Ids_AllExistInTheRecordedGame()
    {
        var catalog = GameApiJson.Parse<ProductListResponse>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", "products_locked.json")));
        var known = catalog.Products.Select(p => p.Id).ToHashSet();

        Assert.All(FoodProducts.Ids, id => Assert.Contains(id, known));
    }
}
