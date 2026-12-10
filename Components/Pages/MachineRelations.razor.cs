using CoiPlanner.Domain.Models;
using CoiPlanner.Domain.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace CoiPlanner.Components.Pages;

/// <summary>機器關聯圖頁的程式碼；畫面標記在 MachineGraph.razor（注入的服務也宣告在那裡）。</summary>
public partial class MachineRelations : IAsyncDisposable
{
    private static readonly string ScriptVersion =
        System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(MachineRelations).Assembly)?.InformationalVersion ?? "dev";

    private ElementReference _canvas;
    private IJSObjectReference? _module;
    private IJSObjectReference? _view;
    private MachineGraph _graph = new([], []);

    private string HiddenNames => string.Join("、", MachineGraphBuilder.DefaultHiddenProductIds
        .Select(id => Data.Products.FirstOrDefault(p => p.Id == id)?.Name ?? id));

    protected override void OnInitialized() =>
        _graph = MachineGraphBuilder.Build(Data, hiddenProductIds: MachineGraphBuilder.DefaultHiddenProductIds);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
            return;
        // 版本號隨每次部署改變，瀏覽器才不會沿用快取裡的舊模組（和 Planner 相同）
        _module = await JS.InvokeAsync<IJSObjectReference>("import", $"./js/machineGraph.js?v={Uri.EscapeDataString(ScriptVersion)}");
        _view = await _module.InvokeAsync<IJSObjectReference>("createGraph", _canvas, BuildPayload());
    }

    private object BuildPayload()
    {
        var products = Data.Products.ToDictionary(p => p.Id);
        return new
        {
            Nodes = _graph.Nodes.Select(n => new { Id = n.MachineId, n.Name, n.Category }),
            Edges = _graph.Edges.Select(e => new
            {
                From = e.FromMachineId,
                To = e.ToMachineId,
                e.ProductId,
                ProductName = products[e.ProductId].Name,
                Color = products[e.ProductId].Color,
            }),
        };
    }

    public async ValueTask DisposeAsync()
    {
        if (_view is not null)
        {
            await _view.InvokeVoidAsync("dispose");
            await _view.DisposeAsync();
        }
        if (_module is not null)
            await _module.DisposeAsync();
    }
}
