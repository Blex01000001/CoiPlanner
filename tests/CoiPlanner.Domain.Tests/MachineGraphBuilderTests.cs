using CoiPlanner.Domain.Models;
using CoiPlanner.Domain.Services;
using static CoiPlanner.Domain.Tests.TestData;

namespace CoiPlanner.Domain.Tests;

/// <summary>
/// 測試資料：鑽機產 alpha_ore（熔爐、壓床的 reforge、研究室、發電機都要）；熔爐產 beta_ingot 給壓床；
/// 壓床的 gamma_plate 只給自己（reforge），研究室的 delta／epsilon 互相需要但都在同一台；發電機只產背景值 smog。
/// </summary>
public class MachineGraphBuilderTests
{
    private static string[] Keys(MachineGraph g) =>
        g.Edges.Select(e => $"{e.FromMachineId}>{e.ToMachineId}:{e.ProductId}").OrderBy(s => s, StringComparer.Ordinal).ToArray();

    [Fact]
    public void AllRecipes_ConnectProducersToConsumers_WithoutSelfLoopsOrBackground()
    {
        var graph = MachineGraphBuilder.Build(Sample);

        Assert.Equal(5, graph.Nodes.Count);
        Assert.Equal(
            ["demo_drill>demo_furnace:alpha_ore", "demo_drill>demo_generator:alpha_ore", "demo_drill>demo_lab:alpha_ore",
             "demo_drill>demo_press:alpha_ore", "demo_furnace>demo_press:beta_ingot"],
            Keys(graph));   // 壓床／研究室自己需要自己的產物不算；smog 是背景值
    }

    [Fact]
    public void SelectedRecipes_OnlyThoseRecipesCreateEdges()
    {
        // 壓床只選 press_gamma：不再需要 alpha_ore（那是 reforge_gamma 要的），仍需要 beta_ingot
        var selected = new Dictionary<string, IReadOnlySet<string>> { ["demo_press"] = new HashSet<string> { "press_gamma" } };
        var keys = Keys(MachineGraphBuilder.Build(Sample, selected));

        Assert.DoesNotContain("demo_drill>demo_press:alpha_ore", keys);
        Assert.Contains("demo_furnace>demo_press:beta_ingot", keys);
        Assert.Equal(4, keys.Length);
    }

    [Fact]
    public void EmptySelection_KeepsNodeButRemovesItsEdges()
    {
        var selected = new Dictionary<string, IReadOnlySet<string>> { ["demo_press"] = new HashSet<string>() };
        var graph = MachineGraphBuilder.Build(Sample, selected);

        Assert.Contains(graph.Nodes, n => n.MachineId == "demo_press");
        Assert.DoesNotContain(graph.Edges, e => e.FromMachineId == "demo_press" || e.ToMachineId == "demo_press");
    }

    [Fact]
    public void DeselectingProducerRecipe_RemovesEdgesFromThatMachine()
    {
        var selected = new Dictionary<string, IReadOnlySet<string>> { ["demo_furnace"] = new HashSet<string> { "smelt_beta_ore" } };
        var keys = Keys(MachineGraphBuilder.Build(Sample, selected));

        // smelt_beta_ore 仍輸出 beta_ingot、也仍需要 alpha_ore
        Assert.Contains("demo_furnace>demo_press:beta_ingot", keys);
        Assert.Contains("demo_drill>demo_furnace:alpha_ore", keys);
    }

    [Fact]
    public void HiddenProducts_CreateNoEdges()
    {
        var graph = MachineGraphBuilder.Build(Sample, hiddenProductIds: new HashSet<string> { "alpha_ore" });

        Assert.Equal(["demo_furnace>demo_press:beta_ingot"], Keys(graph));
    }

    [Fact]
    public void Result_IsDeterministicAndEdgesAreUnique()
    {
        var a = MachineGraphBuilder.Build(Sample);
        var b = MachineGraphBuilder.Build(Sample);

        Assert.Equal(a.Edges, b.Edges);
        Assert.Equal(a.Edges.Count, a.Edges.Distinct().Count());
    }

    [Fact]
    public void IncludedMachines_OnlyThoseAreNodesAndTakePartInEdges()
    {
        var graph = MachineGraphBuilder.Build(Sample, includedMachineIds: new HashSet<string> { "demo_drill", "demo_press" });

        Assert.Equal(["demo_drill", "demo_press"], graph.Nodes.Select(n => n.MachineId).Order().ToArray());
        Assert.Equal(["demo_drill>demo_press:alpha_ore"], Keys(graph));   // 熔爐沒被包含，所以 beta_ingot 的連線不存在
    }

    [Fact]
    public void IncludedMachines_NoneIncluded_GivesEmptyGraph()
    {
        var graph = MachineGraphBuilder.Build(Sample, includedMachineIds: new HashSet<string>());

        Assert.Empty(graph.Nodes);
        Assert.Empty(graph.Edges);
    }
}
