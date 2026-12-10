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
    // 機器 id → 選用的配方 id；沒有的機器代表全部配方都選用（只記錄和預設不同的機器）
    private Dictionary<string, HashSet<string>> _selectedRecipes = new();
    private HashSet<string> _hidden = new(MachineGraphBuilder.DefaultHiddenProductIds);
    private string? _selectedMachineId;
    private bool _showHidden;

    private Machine? SelectedMachine => _selectedMachineId is null ? null : Data.Machines.FirstOrDefault(m => m.Id == _selectedMachineId);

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

        var recipes = await Storage.GetJsonAsync(StorageKeys.GraphRecipes, new Dictionary<string, string[]>());
        var knownMachines = Data.Machines.ToDictionary(m => m.Id);
        _selectedRecipes = recipes
            .Where(kv => knownMachines.ContainsKey(kv.Key))
            .ToDictionary(kv => kv.Key, kv => kv.Value.Where(knownMachines[kv.Key].CanRun).ToHashSet());
        var hidden = await Storage.GetJsonAsync<string[]?>(StorageKeys.GraphHidden, null);
        if (hidden is not null)
            _hidden = hidden.Where(_products.ContainsKey).ToHashSet();
        Rebuild();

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
            _selectedRecipes.ToDictionary(kv => kv.Key, kv => (IReadOnlySet<string>)kv.Value), _hidden);

    private async Task ApplyAsync()
    {
        Rebuild();
        if (_view is not null)
            await _view.InvokeVoidAsync("update", BuildPayload());
    }

    private bool IsRecipeSelected(Machine machine, string recipeId) =>
        !_selectedRecipes.TryGetValue(machine.Id, out var set) || set.Contains(recipeId);

    private async Task OnRecipeToggled(Machine machine, string recipeId, bool selected)
    {
        var set = _selectedRecipes.TryGetValue(machine.Id, out var existing) ? existing : machine.RecipeIds.ToHashSet();
        if (selected) set.Add(recipeId); else set.Remove(recipeId);
        await StoreRecipesAsync(machine, set);
    }

    private async Task SetAllRecipes(Machine machine, bool selected) =>
        await StoreRecipesAsync(machine, selected ? machine.RecipeIds.ToHashSet() : []);

    private async Task StoreRecipesAsync(Machine machine, HashSet<string> set)
    {
        if (set.Count == machine.RecipeIds.Count)
            _selectedRecipes.Remove(machine.Id);   // 全選＝預設，不必記
        else
            _selectedRecipes[machine.Id] = set;
        await Storage.SetJsonAsync(StorageKeys.GraphRecipes, _selectedRecipes.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray()));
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
