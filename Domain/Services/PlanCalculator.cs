using CoiPlanner.Domain.Models;

namespace CoiPlanner.Domain.Services;

/// <summary>
/// 依 <see cref="GameData"/> 檢查產線規劃（機器節點、資源來源與連線），並算出每個節點的額定速率與每條連線的運輸上限。
/// </summary>
public sealed class PlanCalculator
{
    private readonly Dictionary<string, Product> _products;
    private readonly Dictionary<string, Recipe> _recipes;
    private readonly Dictionary<string, Machine> _machines;
    private readonly Dictionary<string, Transport> _transportsByKind;

    public PlanCalculator(GameData data)
    {
        _products = data.Products.ToDictionary(p => p.Id);
        _recipes = data.Recipes.ToDictionary(r => r.Id);
        _machines = data.Machines.ToDictionary(m => m.Id);
        _transportsByKind = data.Transports.ToDictionary(t => t.Kind);
    }

    public PlanResult Calculate(ProductionPlan plan)
    {
        var issues = new List<PlanIssue>();
        var nodeResults = new List<NodeResult>();
        // 機器節點與資源來源共用同一組 id；只有通過檢查的才會記錄產出／消耗的物品，供連線檢查使用
        var ids = new HashSet<string>();
        var produces = new Dictionary<string, HashSet<string>>();
        var consumes = new Dictionary<string, HashSet<string>>();

        foreach (var node in plan.Nodes)
        {
            if (!ids.Add(node.Id))
            {
                issues.Add(new("issue.duplicateNode", [node.Id], node.Id));
                continue;
            }

            var recipe = CheckNode(node, issues);
            if (recipe is null)
                continue;

            produces[node.Id] = recipe.Outputs.Select(o => o.ProductId).ToHashSet();
            consumes[node.Id] = recipe.Inputs.Select(i => i.ProductId).ToHashSet();
            var machine = _machines[node.MachineId];
            nodeResults.Add(new NodeResult(
                node.Id,
                recipe.Inputs.Select(i => new ProductRate(i.ProductId, recipe.InputPerMinute(i.ProductId) * node.Count)).ToList(),
                recipe.Outputs.Select(o => new ProductRate(o.ProductId, recipe.OutputPerMinute(o.ProductId) * node.Count)).ToList(),
                machine.PowerUseKw * recipe.PowerMultiplier * node.Count,
                machine.PowerGenerationKw * node.Count,
                machine.Workers * node.Count,
                machine.MaintenanceType,
                machine.MaintenancePerMinute * node.Count));
        }

        foreach (var source in plan.Sources)
        {
            if (!ids.Add(source.Id))
            {
                issues.Add(new("issue.duplicateNode", [source.Id], source.Id));
                continue;
            }

            if (!CheckSource(source, issues))
                continue;

            produces[source.Id] = [source.ProductId];
            consumes[source.Id] = [];
            nodeResults.Add(new NodeResult(source.Id, [], [new ProductRate(source.ProductId, source.RatePerMinute)]));
        }

        var capacities = new double?[plan.Edges.Count];
        for (var i = 0; i < plan.Edges.Count; i++)
            capacities[i] = CheckEdge(plan.Edges[i], i, ids, produces, consumes, issues);

        // 電力是全域的，不屬於單一節點，所以這個問題沒有 NodeId
        var powerUse = nodeResults.Sum(n => n.PowerUseKw);
        var powerGeneration = nodeResults.Sum(n => n.PowerGenerationKw);
        if (powerUse > powerGeneration + 1e-9)
            issues.Add(new("issue.powerShortage", [Num(powerUse), Num(powerGeneration)]));

        return new PlanResult(nodeResults, issues, capacities);
    }

    private bool CheckSource(ResourceSource source, List<PlanIssue> issues)
    {
        var ok = true;
        if (!_products.ContainsKey(source.ProductId))
        {
            issues.Add(new("issue.sourceProductMissing", [source.Id, source.ProductId], source.Id));
            ok = false;
        }
        if (source.RatePerMinute < 0)
        {
            issues.Add(new("issue.sourceNegative", [source.Id], source.Id));
            ok = false;
        }
        return ok;
    }

    private Recipe? CheckNode(Node node, List<PlanIssue> issues)
    {
        var ok = true;
        if (node.Count <= 0)
        {
            issues.Add(new("issue.nodeCount", [node.Id], node.Id));
            ok = false;
        }
        if (!_machines.TryGetValue(node.MachineId, out var machine))
        {
            issues.Add(new("issue.nodeMachineMissing", [node.Id, node.MachineId], node.Id));
            ok = false;
        }
        if (!_recipes.TryGetValue(node.RecipeId, out var recipe))
        {
            issues.Add(new("issue.nodeRecipeMissing", [node.Id, node.RecipeId], node.Id));
            ok = false;
        }
        if (machine is not null && recipe is not null && !machine.CanRun(recipe.Id))
        {
            issues.Add(new("issue.machineCannotRun", [machine.Name, recipe.Name], node.Id));
            ok = false;
        }
        return ok ? recipe : null;
    }

    /// <summary>檢查連線；沒有問題時回傳這條線每分鐘的運輸上限，有問題時回傳 null。</summary>
    private double? CheckEdge(Edge edge, int index, HashSet<string> ids,
        Dictionary<string, HashSet<string>> produces, Dictionary<string, HashSet<string>> consumes,
        List<PlanIssue> issues)
    {
        var before = issues.Count;
        var capacity = CheckTransport(edge, index, issues);

        if (!_products.ContainsKey(edge.ProductId))
            issues.Add(new("issue.edgeProductMissing", [index, edge.ProductId], EdgeIndex: index));
        if (edge.SourceNodeId == edge.TargetNodeId)
            issues.Add(new("issue.edgeSelfLoop", [index], EdgeIndex: index));

        if (!ids.Contains(edge.SourceNodeId))
            issues.Add(new("issue.edgeSourceMissing", [index, edge.SourceNodeId], EdgeIndex: index));
        else if (produces.TryGetValue(edge.SourceNodeId, out var outputs) && !outputs.Contains(edge.ProductId))
            issues.Add(new("issue.edgeSourceNoOutput", [index, edge.SourceNodeId, edge.ProductId], EdgeIndex: index));

        if (!ids.Contains(edge.TargetNodeId))
            issues.Add(new("issue.edgeTargetMissing", [index, edge.TargetNodeId], EdgeIndex: index));
        else if (consumes.TryGetValue(edge.TargetNodeId, out var inputs) && !inputs.Contains(edge.ProductId))
            issues.Add(new("issue.edgeTargetNoInput", [index, edge.TargetNodeId, edge.ProductId], EdgeIndex: index));

        // 端點節點本身有錯（例如機器不存在）時不在 produces/consumes 中，這條線也不計算流量
        var endpointsOk = produces.ContainsKey(edge.SourceNodeId) && consumes.ContainsKey(edge.TargetNodeId);
        return issues.Count == before && endpointsOk ? capacity : null;
    }

    /// <summary>連線的運輸方式必須是物品型態對應的那一種，等級必須存在。</summary>
    private double? CheckTransport(Edge edge, int index, List<PlanIssue> issues)
    {
        if (!_products.TryGetValue(edge.ProductId, out var product))
            return null;
        if (product.Background)
        {
            issues.Add(new("issue.edgeBackground", [index, product.Name], EdgeIndex: index));
            return null;
        }
        if (product.Kind is null || !_transportsByKind.TryGetValue(product.Kind, out var transport))
        {
            issues.Add(new("issue.edgeNoTransport", [index, product.Name], EdgeIndex: index));
            return null;
        }
        if (edge.Transport != transport.Id)
        {
            issues.Add(string.IsNullOrEmpty(edge.Transport)
                ? new("issue.edgeTransportUnset", [index, product.Name, transport.Name], EdgeIndex: index)
                : new("issue.edgeWrongTransport", [index, product.Name, transport.Name, edge.Transport], EdgeIndex: index));
            return null;
        }
        if (transport.CapacityPerMinute(edge.Tier) is not { } capacity)
        {
            issues.Add(new("issue.edgeNoTier", [index, transport.Name, edge.Tier, transport.TiersPerMinute.Count], EdgeIndex: index));
            return null;
        }
        return capacity;
    }

    /// <summary>訊息裡的數字：最多兩位小數，不帶千分位（和語言無關）。</summary>
    private static string Num(double value) => value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}
