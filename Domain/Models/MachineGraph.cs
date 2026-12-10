namespace CoiPlanner.Domain.Models;

/// <summary>機器關聯圖的節點：一種機器（不是規劃裡的一台）。</summary>
public sealed record MachineGraphNode(string MachineId, string Name, string Category);

/// <summary>
/// 機器關聯圖的邊：<see cref="FromMachineId"/> 的配方產出 <see cref="ProductId"/>，<see cref="ToMachineId"/> 的配方需要它。
/// 同一對機器、同一物品只有一條邊；不同物品是不同的邊。
/// </summary>
public sealed record MachineGraphEdge(string FromMachineId, string ToMachineId, string ProductId);

/// <summary>機器關聯圖：節點是所有機器，邊是機器之間的原料／成品關係。</summary>
public sealed record MachineGraph(IReadOnlyList<MachineGraphNode> Nodes, IReadOnlyList<MachineGraphEdge> Edges);
