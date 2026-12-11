using CoiPlanner.Domain.Models;
using CoiPlanner.Domain.Services;
using static CoiPlanner.Domain.Tests.TestData;

namespace CoiPlanner.Domain.Tests;

/// <summary>
/// 使用者自己連線的機器關聯圖。測試資料：鑽機（mine_alpha）產 alpha_ore；熔爐 smelt_beta（alpha_ore→beta_ingot）、
/// smelt_beta_ore（alpha_ore＋iron_ore→beta_ingot）；壓床 press_gamma（beta_ingot→gamma_plate）、reforge_gamma（gamma_plate＋alpha_ore→gamma_plate）。
/// </summary>
public class MachineGraphLinkTests
{
    private static GraphMachine Drill(string id = "m1", params string[] recipes) => new(id, "demo_drill", 1, recipes.Length == 0 ? ["mine_alpha"] : recipes);
    private static GraphMachine Furnace(string id, int number, params string[] recipes) => new(id, "demo_furnace", number, recipes);
    private static GraphMachine Press(string id, int number, params string[] recipes) => new(id, "demo_press", number, recipes);
    private static readonly IReadOnlyList<MachineGraphWarehouse> NoWarehouses = [];

    private static string[] Linkable(IReadOnlyList<GraphMachine> machines, string from, string to, IReadOnlyList<MachineGraphWarehouse>? warehouses = null) =>
        MachineGraphBuilder.LinkableProducts(Sample, machines, warehouses ?? NoWarehouses, from, to).ToArray();

    [Fact]
    public void LinkableProducts_NeedBothSidesRecipesSelected()
    {
        var machines = new[] { Drill(), Furnace("m2", 1, "smelt_beta"), Furnace("m3", 2) };

        Assert.Equal(["alpha_ore"], Linkable(machines, "m1", "m2"));
        Assert.Empty(Linkable(machines, "m1", "m3"));    // 這台熔爐沒選任何配方，什麼都不需要
        Assert.Empty(Linkable(machines, "m2", "m1"));    // 反方向：鑽機不需要 beta_ingot
        Assert.Empty(Linkable(machines, "m1", "m1"));    // 不能自己連自己
        Assert.Empty(Linkable(machines, "m1", "nope"));
    }

    [Fact]
    public void SameMachineAdded_TwiceHasIndependentRecipes()
    {
        // 兩台熔爐：1 號只跑 smelt_beta（不需要 iron_ore），2 號只跑 smelt_beta_ore（需要 alpha_ore 與 iron_ore）
        var machines = new[] { Drill(), Furnace("m2", 1, "smelt_beta"), Furnace("m3", 2, "smelt_beta_ore") };

        Assert.Equal(["alpha_ore"], Linkable(machines, "m1", "m2"));
        Assert.Equal(["alpha_ore"], Linkable(machines, "m1", "m3"));
        var graph = MachineGraphBuilder.BuildFromLinks(Sample, machines, NoWarehouses, [new GraphLink("m1", "m3", "alpha_ore")]);

        Assert.Equal(["Demo Drill #1", "Demo Furnace #1", "Demo Furnace #2"], graph.Nodes.Select(n => n.Name).ToArray());
        Assert.Equal([new MachineGraphEdge("m1", "m3", "alpha_ore")], graph.Edges);   // 只連使用者連的那一台，不會自動連 1 號
    }

    [Fact]
    public void ProductsWithNoSharedRecipeCannotBeLinked_EvenIfProductMatchesAnotherRecipe()
    {
        // 壓床只選 press_gamma：它需要 beta_ingot，不需要 alpha_ore（那是 reforge_gamma 的輸入）
        var machines = new[] { Drill(), Press("m2", 1, "press_gamma") };
        Assert.Empty(Linkable(machines, "m1", "m2"));

        machines = [Drill(), Press("m2", 1, "press_gamma", "reforge_gamma")];
        Assert.Equal(["alpha_ore"], Linkable(machines, "m1", "m2"));
    }

    [Fact]
    public void BuildFromLinks_DropsInvalidDuplicateAndSelfLinks()
    {
        var machines = new[] { Drill(), Furnace("m2", 1, "smelt_beta") };
        var good = new GraphLink("m1", "m2", "alpha_ore");
        var graph = MachineGraphBuilder.BuildFromLinks(Sample, machines, NoWarehouses,
        [
            good, good,                                  // 重複
            new GraphLink("m1", "m2", "beta_ingot"),     // 鑽機不產 beta_ingot
            new GraphLink("m2", "m2", "beta_ingot"),     // 自己連自己
            new GraphLink("m1", "gone", "alpha_ore"),    // 節點不存在
        ]);

        Assert.Equal([new MachineGraphEdge("m1", "m2", "alpha_ore")], graph.Edges);
    }

    [Fact]
    public void LinkBecomesInvalid_WhenRecipeDeselected_AndValidAgainWhenReselected()
    {
        var link = new GraphLink("m1", "m2", "alpha_ore");

        Assert.True(MachineGraphBuilder.IsValid(Sample, [Drill(), Furnace("m2", 1, "smelt_beta")], NoWarehouses, link));
        Assert.False(MachineGraphBuilder.IsValid(Sample, [Drill(), Furnace("m2", 1)], NoWarehouses, link));
        Assert.True(MachineGraphBuilder.IsValid(Sample, [Drill(), Furnace("m2", 1, "smelt_beta_ore")], NoWarehouses, link));
    }

    [Fact]
    public void Warehouse_PassesThroughItsOwnProductOnly_AndCanBeRepeated()
    {
        var machines = new[] { Furnace("m1", 1, "smelt_beta"), Press("m2", 1, "press_gamma") };
        var warehouses = new[] { new MachineGraphWarehouse("warehouse-1", "beta_ingot"), new MachineGraphWarehouse("warehouse-2", "beta_ingot") };

        Assert.Equal(["beta_ingot"], Linkable(machines, "m1", "warehouse-1", warehouses));
        Assert.Equal(["beta_ingot"], Linkable(machines, "warehouse-2", "m2", warehouses));
        Assert.Equal(["beta_ingot"], Linkable(machines, "warehouse-1", "warehouse-2", warehouses));
        Assert.Empty(Linkable(machines, "m2", "warehouse-1", warehouses));   // 壓床不產 beta_ingot

        var graph = MachineGraphBuilder.BuildFromLinks(Sample, machines, warehouses,
            [new GraphLink("m1", "warehouse-1", "beta_ingot"), new GraphLink("warehouse-1", "m2", "beta_ingot")]);
        Assert.Equal(["Demo Furnace #1", "Demo Press #1", "倉庫(Beta Ingot)", "倉庫(Beta Ingot)"], graph.Nodes.Select(n => n.Name).ToArray());
        Assert.Equal(2, graph.Edges.Count);
        Assert.Contains(graph.Nodes, n => n.Category == "倉庫");
    }

    [Fact]
    public void BackgroundProducts_AndUnknownMachines_AreIgnored()
    {
        // smog 是背景統計值：發電機產出它但不能連線；倉庫也不能存它
        var machines = new[] { new GraphMachine("g", "demo_generator", 1, ["burn_alpha"]), new GraphMachine("x", "no_such_machine", 1, []) };
        var graph = MachineGraphBuilder.BuildFromLinks(Sample, machines, [new MachineGraphWarehouse("w", "smog"), new MachineGraphWarehouse("w2", "nope")], []);

        Assert.Equal(["Demo Generator #1"], graph.Nodes.Select(n => n.Name).ToArray());
        Assert.Empty(Linkable(machines, "g", "w"));
    }

    [Fact]
    public void Nodes_ListSelectedRecipesInputsAndOutputs_InRecipeOrderWithoutDuplicatesOrBackground()
    {
        // 壓床選 press_gamma_alt（beta_ingot→gamma_plate＋smog）與 reforge_gamma（gamma_plate＋alpha_ore→gamma_plate）
        var machines = new[] { Press("m1", 1, "press_gamma_alt", "reforge_gamma"), Furnace("m2", 1) };
        var warehouses = new[] { new MachineGraphWarehouse("warehouse-1", "beta_ingot") };
        var nodes = MachineGraphBuilder.BuildFromLinks(Sample, machines, warehouses, []).Nodes.ToDictionary(n => n.MachineId);

        Assert.Equal(["beta_ingot", "gamma_plate", "alpha_ore"], nodes["m1"].Inputs);
        Assert.Equal(["gamma_plate"], nodes["m1"].Outputs);   // smog 是背景統計值，不列；gamma_plate 只列一次
        Assert.Empty(nodes["m2"].Inputs);                     // 沒選配方
        Assert.Empty(nodes["m2"].Outputs);
        Assert.Equal(["beta_ingot"], nodes["warehouse-1"].Inputs);
        Assert.Equal(["beta_ingot"], nodes["warehouse-1"].Outputs);
    }
}
