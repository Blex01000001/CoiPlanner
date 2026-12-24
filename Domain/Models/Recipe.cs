namespace CoiPlanner.Domain.Models;

/// <summary>配方：每個週期消耗 Inputs、產出 Outputs。</summary>
public sealed record Recipe
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>英文名稱（選填）：給沒有遊戲名稱（<c>gameId</c>）的自訂機器與配方，英文介面用；沒有就顯示 <see cref="Name"/>。</summary>
    public string? NameEn { get; init; }
    public IReadOnlyList<ItemAmount> Inputs { get; init; } = [];
    public IReadOnlyList<ItemAmount> Outputs { get; init; } = [];
    public required double CycleSeconds { get; init; }

    /// <summary>遊戲中尚未解鎖（需要研究）的配方。目前只記錄資料並在資料瀏覽與配方成本頁標示，不影響規劃、模擬與計算。</summary>
    public bool Locked { get; init; }

    /// <summary>執行這個配方時，機器耗電（<see cref="Machine.PowerUseKw"/>）的倍率；發電量不受影響。</summary>
    public double PowerMultiplier { get; init; } = 1;

    /// <summary>單台機器每分鐘的週期數。</summary>
    public double CyclesPerMinute => 60.0 / CycleSeconds;

    /// <summary>單台機器每分鐘消耗指定物品的數量；配方未使用該物品時為 0。</summary>
    public double InputPerMinute(string productId) =>
        Inputs.Where(i => i.ProductId == productId).Sum(i => i.Quantity) * CyclesPerMinute;

    /// <summary>單台機器每分鐘產出指定物品的數量；配方未產出該物品時為 0。</summary>
    public double OutputPerMinute(string productId) =>
        Outputs.Where(o => o.ProductId == productId).Sum(o => o.Quantity) * CyclesPerMinute;
}
