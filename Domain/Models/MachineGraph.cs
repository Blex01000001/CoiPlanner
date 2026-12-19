namespace CoiPlanner.Domain.Models;

/// <summary>
/// 機器關聯圖的節點：加入圖裡的一台機器或一個倉庫。<see cref="Inputs"/>／<see cref="Outputs"/> 是它已選配方的輸入／產出物品 id
/// （依配方順序、不重複、不含背景統計值；倉庫兩邊都是它存的那一種），卡片上顯示用。
/// </summary>
public sealed record MachineGraphNode(string MachineId, string Name, string Category, IReadOnlyList<string> Inputs, IReadOnlyList<string> Outputs);

/// <summary>
/// 機器關聯圖的邊：<see cref="FromMachineId"/> 的配方產出 <see cref="ProductId"/>，<see cref="ToMachineId"/> 的配方需要它。
/// 同一對機器、同一物品只有一條邊；不同物品是不同的邊。
/// </summary>
public sealed record MachineGraphEdge(string FromMachineId, string ToMachineId, string ProductId);

/// <summary>機器關聯圖：節點是所有機器，邊是機器之間的原料／成品關係。</summary>
public sealed record MachineGraph(IReadOnlyList<MachineGraphNode> Nodes, IReadOnlyList<MachineGraphEdge> Edges);

/// <summary>
/// 機器關聯圖裡的倉庫：只存一種物品，吃什麼就吐什麼，所以不屬於任何配方；可以重複加入（<see cref="Id"/> 由使用者端產生、不可重複）。
/// 它的節點 id 就是 <see cref="Id"/>，不會和機器 id 衝突（使用者端以 "warehouse-" 開頭）。
/// </summary>
public sealed record MachineGraphWarehouse(string Id, string ProductId);

/// <summary>
/// 使用者加入圖裡的一台機器：同一種機器可以加入很多台，每台各自選用配方（<see cref="RecipeIds"/>，可以是空的；畫面上一台只能選一個，存檔格式仍是清單）。
/// <see cref="Number"/> 是同一種機器的第幾台（顯示在名稱後面，由使用者端遞增、移除其他台時不重排）。
/// </summary>
public sealed record GraphMachine(string Id, string MachineId, int Number, IReadOnlyList<string> RecipeIds);

/// <summary>使用者連的一條線：<see cref="FromId"/> 這台把 <see cref="ProductId"/> 送給 <see cref="ToId"/> 那台（機器或倉庫的節點 id）。</summary>
public sealed record GraphLink(string FromId, string ToId, string ProductId);

/// <summary>機器關聯圖要存進瀏覽器的內容（不屬於規劃檔）：加入的機器、倉庫與連線。</summary>
public sealed record GraphSave(
    IReadOnlyList<GraphMachine> Machines,
    IReadOnlyList<MachineGraphWarehouse> Warehouses,
    IReadOnlyList<GraphLink> Links);
