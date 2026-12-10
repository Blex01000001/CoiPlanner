using CoiPlanner.Domain.Models;
using CoiPlanner.Domain.Services;
using CoiPlanner.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;


namespace CoiPlanner.Components.Pages;

/// <summary>機器關聯圖頁的程式碼；畫面標記在 MachineRelations.razor（注入的服務也宣告在那裡）。</summary>
public partial class MachineRelations : IAsyncDisposable
{
    private static readonly string ScriptVersion =
        System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(MachineRelations).Assembly)?.InformationalVersion ?? "dev";

    private ElementReference _canvas;
    private IJSObjectReference? _module;
    private IJSObjectReference? _view;
    private DotNetObjectReference<MachineRelations>? _dotnetRef;

    private Dictionary<string, Recipe> _recipes = new();
    private Dictionary<string, Product> _products = new();
    private MachineGraph _graph = new([], []);
    // 使用者加入圖裡的機器：機器 id → 選用的配方 id（剛加入時是空的）
    private Dictionary<string, HashSet<string>> _machines = new();
    private MudBlazor.MudAutocomplete<Machine>? _picker;
    private MudBlazor.MudAutocomplete<Product>? _warehousePicker;
    // 倉庫：只存一種物品，可以重複加入（id 為 warehouse-編號）
    private List<MachineGraphWarehouse> _warehouses = [];
    private bool _loaded;
    private HashSet<string> _hidden = new(MachineGraphBuilder.DefaultHiddenProductIds);
    private string? _selectedMachineId;
    private bool _showHidden;

    private Machine? SelectedMachine => _selectedMachineId is null ? null : Data.Machines.FirstOrDefault(m => m.Id == _selectedMachineId);

    private IEnumerable<Machine> AddedMachines =>
        Data.Machines.Where(m => _machines.ContainsKey(m.Id)).OrderBy(m => m.Category, StringComparer.Ordinal).ThenBy(m => m.Name, StringComparer.Ordinal);

    // 可以連線的物品＝非背景統計值、有配方產出的物品
    private IEnumerable<Product> LinkableProducts =>
        Data.Products.Where(p => !p.Background && Data.Recipes.Any(r => r.Outputs.Any(o => o.ProductId == p.Id)));

    protected override void OnInitialized()
    {
        _recipes = Data.Recipes.ToDictionary(r => r.Id);
        _products = Data.Products.ToDictionary(p => p.Id);
        Rebuild();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
            return;

        var saved = await Storage.GetJsonAsync(StorageKeys.GraphMachines, new Dictionary<string, string[]>());
        var knownMachines = Data.Machines.ToDictionary(m => m.Id);
        _machines = saved
            .Where(kv => knownMachines.ContainsKey(kv.Key))
            .ToDictionary(kv => kv.Key, kv => kv.Value.Where(knownMachines[kv.Key].CanRun).ToHashSet());
        var warehouses = await Storage.GetJsonAsync(StorageKeys.GraphWarehouses, new Dictionary<string, string>());
        _warehouses = warehouses
            .Where(kv => kv.Key.StartsWith(WarehousePrefix) && int.TryParse(kv.Key[WarehousePrefix.Length..], out _) && _products.TryGetValue(kv.Value, out var p) && !p.Background)
            .Select(kv => new MachineGraphWarehouse(kv.Key, kv.Value)).ToList();
        var hidden = await Storage.GetJsonAsync<string[]?>(StorageKeys.GraphHidden, null);
        if (hidden is not null)
            _hidden = hidden.Where(_products.ContainsKey).ToHashSet();
        Rebuild();
        _loaded = true;

        _dotnetRef = DotNetObjectReference.Create(this);
        // 版本號隨每次部署改變，瀏覽器才不會沿用快取裡的舊模組（和 Planner 相同）
        _module = await JS.InvokeAsync<IJSObjectReference>("import", $"./js/machineGraph.js?v={Uri.EscapeDataString(ScriptVersion)}");
        _view = await _module.InvokeAsync<IJSObjectReference>("createGraph", _canvas, BuildPayload(), _dotnetRef);
        StateHasChanged();
    }

    /// <summary>JS 點到機器（或點空白處，id 為 null）。</summary>
    [JSInvokable]
    public void OnNodeSelected(string? id)
    {
        _selectedMachineId = id;
        StateHasChanged();
    }

    private void Rebuild() =>
        _graph = MachineGraphBuilder.Build(Data,
            _machines.ToDictionary(kv => kv.Key, kv => (IReadOnlySet<string>)kv.Value), _hidden,
            _machines.Keys.ToHashSet(), _warehouses);

    private async Task ApplyAsync()
    {
        Rebuild();
        if (_view is not null)
            await _view.InvokeVoidAsync("update", BuildPayload());
    }

    private bool IsRecipeSelected(Machine machine, string recipeId) =>
        _machines.TryGetValue(machine.Id, out var set) && set.Contains(recipeId);

    private Task<IEnumerable<Machine>> SearchMachines(string? text, CancellationToken ct) =>
        Task.FromResult<IEnumerable<Machine>>(Data.Machines
            .Where(m => !_machines.ContainsKey(m.Id))
            .Where(m => string.IsNullOrWhiteSpace(text)
                || m.Name.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)
                || m.Category.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)
                || m.Id.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.Category, StringComparer.Ordinal).ThenBy(m => m.Name, StringComparer.Ordinal));

    private async Task OnMachinePicked(Machine? machine)
    {
        if (machine is null || _machines.ContainsKey(machine.Id))
            return;
        _machines[machine.Id] = [];   // 剛加入時不選任何配方，由使用者挑
        _selectedMachineId = machine.Id;
        if (_picker is not null)
            await _picker.ClearAsync();
        await StoreAsync();
        await SelectInViewAsync();
    }

    private const string WarehousePrefix = "warehouse-";

    private Task<IEnumerable<Product>> SearchProducts(string? text, CancellationToken ct) =>
        Task.FromResult<IEnumerable<Product>>(LinkableProducts
            .Where(p => string.IsNullOrWhiteSpace(text) || p.Name.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase) || p.Id.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.Name, StringComparer.Ordinal));

    private async Task OnWarehousePicked(Product? product)
    {
        if (product is null)
            return;
        // 編號取目前最大的下一個，移除後也不會和還在的倉庫重複
        var next = _warehouses.Select(w => int.Parse(w.Id[WarehousePrefix.Length..])).DefaultIfEmpty(0).Max() + 1;
        _warehouses.Add(new MachineGraphWarehouse($"{WarehousePrefix}{next}", product.Id));
        if (_warehousePicker is not null)
            await _warehousePicker.ClearAsync();
        await StoreAsync();
    }

    private async Task RemoveWarehouseAsync(MachineGraphWarehouse warehouse)
    {
        _warehouses.Remove(warehouse);
        await StoreAsync();
    }

    private async Task RemoveMachineAsync(Machine machine)
    {
        _machines.Remove(machine.Id);
        if (_selectedMachineId == machine.Id)
            _selectedMachineId = null;
        await StoreAsync();
    }

    private async Task ClearAllAsync()
    {
        _machines.Clear();
        _warehouses.Clear();
        _selectedMachineId = null;
        await StoreAsync();
    }

    private async Task SelectAsync(string id)
    {
        _selectedMachineId = _selectedMachineId == id ? null : id;
        await SelectInViewAsync();
    }

    private async Task SelectInViewAsync()
    {
        if (_view is not null)
            await _view.InvokeVoidAsync("select", _selectedMachineId);
    }

    private async Task OnRecipeToggled(Machine machine, string recipeId, bool selected)
    {
        var set = _machines[machine.Id];
        if (selected) set.Add(recipeId); else set.Remove(recipeId);
        await StoreAsync();
    }

    private async Task SetAllRecipes(Machine machine, bool selected)
    {
        _machines[machine.Id] = selected ? machine.RecipeIds.ToHashSet() : [];
        await StoreAsync();
    }

    private async Task StoreAsync()
    {
        await Storage.SetJsonAsync(StorageKeys.GraphMachines, _machines.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray()));
        await Storage.SetJsonAsync(StorageKeys.GraphWarehouses, _warehouses.ToDictionary(w => w.Id, w => w.ProductId));
        await ApplyAsync();
    }

    private async Task OnHiddenToggled(string productId, bool hidden)
    {
        if (hidden) _hidden.Add(productId); else _hidden.Remove(productId);
        await Storage.SetJsonAsync(StorageKeys.GraphHidden, _hidden.ToArray());
        await ApplyAsync();
    }

    private async Task ResetHiddenAsync()
    {
        _hidden = new HashSet<string>(MachineGraphBuilder.DefaultHiddenProductIds);
        await Storage.RemoveAsync(StorageKeys.GraphHidden);
        await ApplyAsync();
    }

    private string RecipeLabel(Recipe recipe)
    {
        string Names(IEnumerable<ItemAmount> items) => string.Join("、", items.Select(i => _products[i.ProductId].Name));
        var inputs = recipe.Inputs.Count == 0 ? "—" : Names(recipe.Inputs);
        return $"{recipe.Name}（{inputs} → {Names(recipe.Outputs)}）";
    }

    private object BuildPayload() => new
    {
        Nodes = _graph.Nodes.Select(n => new { Id = n.MachineId, n.Name, n.Category }),
        Edges = _graph.Edges.Select(e => new
        {
            From = e.FromMachineId,
            To = e.ToMachineId,
            e.ProductId,
            ProductName = _products[e.ProductId].Name,
            Color = _products[e.ProductId].Color,
        }),
    };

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
