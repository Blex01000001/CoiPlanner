using CoiPlanner.Domain.Models;
using CoiPlanner.Domain.Services;
using CoiPlanner.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace CoiPlanner.Components.Pages;

/// <summary>機器關聯圖頁的程式碼；畫面標記在 MachineRelations.razor（注入的服務也宣告在那裡）。</summary>
public partial class MachineRelations : IAsyncDisposable
{
    private const string MachinePrefix = "machine-";
    private const string WarehousePrefix = "warehouse-";

    private static readonly string ScriptVersion =
        System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(MachineRelations).Assembly)?.InformationalVersion ?? "dev";

    /// <summary>JS 拖出一條連線、可以連的物品不只一種時，等使用者選的那一條。</summary>

    private ElementReference _canvas;
    private IJSObjectReference? _module;
    private IJSObjectReference? _view;
    private DotNetObjectReference<MachineRelations>? _dotnetRef;
    private MudAutocomplete<Machine>? _picker;
    private MudAutocomplete<Product>? _warehousePicker;

    private Dictionary<string, Recipe> _recipes = new();
    private Dictionary<string, Product> _products = new();
    private Dictionary<string, Machine> _machineDefs = new();

    // 使用者加入的機器（同一種機器可以有很多台，各自選配方）、倉庫（只存一種物品）與連線
    private List<GraphMachine> _machines = [];
    private List<MachineGraphWarehouse> _warehouses = [];
    private List<GraphLink> _links = [];
    private MachineGraph _graph = new([], []);
    private string? _selectedId;
    private bool _loaded;

    protected override void OnInitialized()
    {
        _recipes = Data.Recipes.ToDictionary(r => r.Id);
        _products = Data.Products.ToDictionary(p => p.Id);
        _machineDefs = Data.Machines.ToDictionary(m => m.Id);
        Rebuild();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
            return;

        var saved = await Storage.GetJsonAsync<GraphSave?>(StorageKeys.GraphPlan, null);
        if (saved is not null)
            Restore(saved);
        Rebuild();
        _loaded = true;

        _dotnetRef = DotNetObjectReference.Create(this);
        // 版本號隨每次部署改變，瀏覽器才不會沿用快取裡的舊模組（和 Planner 相同）
        _module = await JS.InvokeAsync<IJSObjectReference>("import", $"./js/machineGraph.js?v={Uri.EscapeDataString(ScriptVersion)}");
        _view = await _module.InvokeAsync<IJSObjectReference>("createGraph", _canvas, BuildPayload(), _dotnetRef);
        StateHasChanged();
    }

    /// <summary>讀回存檔：資料裡已經不存在的機器、物品、配方略過；連線只留兩端都還在的（有沒有效另外判斷）。</summary>
    private void Restore(GraphSave saved)
    {
        _machines = saved.Machines
            .Where(m => _machineDefs.ContainsKey(m.MachineId) && m.Id.StartsWith(MachinePrefix) && int.TryParse(m.Id[MachinePrefix.Length..], out _))
            .GroupBy(m => m.Id).Select(g => g.First())
            .Select(m => m with { RecipeIds = m.RecipeIds.Where(_machineDefs[m.MachineId].CanRun).Take(1).ToList() })   // 一台只跑一個配方；舊存檔勾了多個的只留第一個
            .ToList();
        _warehouses = saved.Warehouses
            .Where(w => w.Id.StartsWith(WarehousePrefix) && int.TryParse(w.Id[WarehousePrefix.Length..], out _)
                        && _products.TryGetValue(w.ProductId, out var p) && !p.Background)
            .GroupBy(w => w.Id).Select(g => g.First()).ToList();
        var ids = _machines.Select(m => m.Id).Concat(_warehouses.Select(w => w.Id)).ToHashSet();
        _links = saved.Links
            .Where(l => ids.Contains(l.FromId) && ids.Contains(l.ToId) && _products.ContainsKey(l.ProductId))
            .Distinct().ToList();
    }

    /// <summary>JS 點到機器或倉庫（或點空白處，id 為 null）。</summary>
    [JSInvokable]
    public void OnNodeSelected(string? id)
    {
        _selectedId = id;
        StateHasChanged();
    }

    /// <summary>JS：選取機器或倉庫時按了 Delete，移除它（連到它的線一起刪）。</summary>
    [JSInvokable]
    public async Task OnNodeDeleteRequested(string id)
    {
        await RemoveNodeAsync(id);
        StateHasChanged();
    }

    /// <summary>JS：選取連線時按了 Delete，刪除這條連線。</summary>
    [JSInvokable]
    public async Task OnLinkDeleteRequested(string fromId, string toId, string productId)
    {
        await RemoveLinkAsync(new GraphLink(fromId, toId, productId));
        StateHasChanged();
    }

    /// <summary>
    /// JS 從物品的點拖出一條線、放在另一張卡片上：fromId 把 productId 送給 toId（從輸入點拖出時 JS 已經把方向反過來）。
    /// 對方的已選配方不需要（或不產出）這個物品就提示，不連。
    /// </summary>
    [JSInvokable]
    public async Task OnLinkRequested(string fromId, string toId, string productId)
    {
        var linkable = MachineGraphBuilder.LinkableProducts(Data, _machines, _warehouses, fromId, toId);
        var name = _products.TryGetValue(productId, out var p) ? p.Name : productId;
        if (!linkable.Contains(productId))
            Snackbar.Add($"{NodeName(fromId)} 不能把{name}送給 {NodeName(toId)}（對方的配方不需要它，或還沒勾配方）", Severity.Warning);
        else if (_links.Contains(new GraphLink(fromId, toId, productId)))
            Snackbar.Add($"{NodeName(fromId)} → {NodeName(toId)}：{name} 已經連過了", Severity.Info);
        else
            await AddLinkAsync(new GraphLink(fromId, toId, productId));
        StateHasChanged();
    }

    private async Task AddLinkAsync(GraphLink link)
    {
        if (!_links.Contains(link))
            _links.Add(link);
        await StoreAsync();
    }

    private async Task RemoveLinkAsync(GraphLink link)
    {
        _links.Remove(link);
        await StoreAsync();
    }

    private bool IsLinkValid(GraphLink link) => MachineGraphBuilder.IsValid(Data, _machines, _warehouses, link);

    private string NodeName(string id) => _graph.Nodes.FirstOrDefault(n => n.MachineId == id)?.Name ?? id;

    // ---- 加入、移除 ----

    private Task<IEnumerable<Machine>> SearchMachines(string? text, CancellationToken ct) =>
        Task.FromResult<IEnumerable<Machine>>(Data.Machines
            .Where(m => string.IsNullOrWhiteSpace(text)
                || m.Name.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)
                || m.Category.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)
                || m.Id.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.Category, StringComparer.Ordinal).ThenBy(m => m.Name, StringComparer.Ordinal));

    private async Task OnMachinePicked(Machine? machine)
    {
        if (machine is null)
            return;
        // 編號都取目前最大的下一個，移除其他台後也不會和還在的重複
        var id = $"{MachinePrefix}{NextNumber(_machines.Select(m => m.Id), MachinePrefix)}";
        var number = _machines.Where(m => m.MachineId == machine.Id).Select(m => m.Number).DefaultIfEmpty(0).Max() + 1;
        _machines.Add(new GraphMachine(id, machine.Id, number, []));   // 剛加入時不選任何配方，由使用者挑
        _selectedId = id;
        if (_picker is not null)
            await _picker.ClearAsync();
        await StoreAsync();
        await SelectInViewAsync();
    }

    private Task<IEnumerable<Product>> SearchProducts(string? text, CancellationToken ct) =>
        Task.FromResult<IEnumerable<Product>>(Data.Products
            .Where(p => !p.Background && Data.Recipes.Any(r => r.Outputs.Any(o => o.ProductId == p.Id)))
            .Where(p => string.IsNullOrWhiteSpace(text) || p.Name.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase) || p.Id.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.Name, StringComparer.Ordinal));

    private async Task OnWarehousePicked(Product? product)
    {
        if (product is null)
            return;
        _warehouses.Add(new MachineGraphWarehouse($"{WarehousePrefix}{NextNumber(_warehouses.Select(w => w.Id), WarehousePrefix)}", product.Id));
        if (_warehousePicker is not null)
            await _warehousePicker.ClearAsync();
        await StoreAsync();
    }

    private static int NextNumber(IEnumerable<string> ids, string prefix) =>
        ids.Select(id => int.Parse(id[prefix.Length..])).DefaultIfEmpty(0).Max() + 1;

    private async Task RemoveNodeAsync(string id)
    {
        _machines.RemoveAll(m => m.Id == id);
        _warehouses.RemoveAll(w => w.Id == id);
        _links.RemoveAll(l => l.FromId == id || l.ToId == id);   // 連到它的線也一起刪
        if (_selectedId == id)
            _selectedId = null;
        await StoreAsync();
    }

    private async Task ClearAllAsync()
    {
        _machines.Clear();
        _warehouses.Clear();
        _links.Clear();
        _selectedId = null;
        await StoreAsync();
    }

    private async Task SelectAsync(string id)
    {
        _selectedId = _selectedId == id ? null : id;
        await SelectInViewAsync();
    }

    private async Task SelectInViewAsync()
    {
        if (_view is not null)
            await _view.InvokeVoidAsync("select", _selectedId);
    }

    // ---- 每台機器的配方 ----

    /// <summary>選這台機器要跑的配方（一台只跑一個；null＝不選）。</summary>
    private async Task OnRecipeChosenAsync(GraphMachine machine, string? recipeId) =>
        await ReplaceRecipesAsync(machine, recipeId is null ? [] : [recipeId]);

    private async Task ReplaceRecipesAsync(GraphMachine machine, List<string> recipes)
    {
        var index = _machines.FindIndex(m => m.Id == machine.Id);
        if (index >= 0)
            _machines[index] = machine with { RecipeIds = recipes };
        await StoreAsync();
    }

    private string RecipeLabel(Recipe recipe)
    {
        string Names(IEnumerable<ItemAmount> items) => string.Join("、", items.Select(i => _products[i.ProductId].Name));
        var inputs = recipe.Inputs.Count == 0 ? "—" : Names(recipe.Inputs);
        return $"{recipe.Name}（{inputs} → {Names(recipe.Outputs)}）";
    }

    // ---- 存檔、更新圖 ----

    private void Rebuild() => _graph = MachineGraphBuilder.BuildFromLinks(Data, _machines, _warehouses, _links);

    private async Task StoreAsync()
    {
        await Storage.SetJsonAsync(StorageKeys.GraphPlan, new GraphSave(_machines, _warehouses, _links));
        Rebuild();
        if (_view is not null)
            await _view.InvokeVoidAsync("update", BuildPayload());
    }

    private object BuildPayload() => new
    {
        Nodes = _graph.Nodes.Select(n => new
        {
            Id = n.MachineId,
            n.Name,
            n.Category,
            Warehouse = n.Category == MachineGraphBuilder.WarehouseCategory,
            Inputs = n.Inputs.Select(ItemPayload),
            Outputs = n.Outputs.Select(ItemPayload),
        }),
        Edges = _graph.Edges.Select(e => new
        {
            From = e.FromMachineId,
            To = e.ToMachineId,
            e.ProductId,
            ProductName = _products[e.ProductId].Name,
            Color = _products[e.ProductId].Color,
        }),
    };

    private object ItemPayload(string productId) => new { Id = productId, Name = _products[productId].Name, Color = _products[productId].Color };

    public async ValueTask DisposeAsync()
    {
        if (_view is not null)
        {
            await _view.InvokeVoidAsync("dispose");
            await _view.DisposeAsync();
        }
        if (_module is not null)
            await _module.DisposeAsync();
        _dotnetRef?.Dispose();
    }
}
