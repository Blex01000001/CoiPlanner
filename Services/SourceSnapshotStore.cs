using CoiPlanner.Domain.Models;
using CoiPlanner.Domain.Services;
using Microsoft.JSInterop;

namespace CoiPlanner.Services;

/// <summary>
/// 每月「誰生產、誰消耗」快照的讀寫（見 <see cref="SourceSnapshotData"/>）：每個遊戲月向遊戲要一次全部產品的「上月」明細，
/// 存進瀏覽器 localStorage。只在儀表板開著、輪詢進行的時候記錄，沒開著的月份就沒有（圖上會標示）。
/// 換遊戲（gameId 不同）就丟掉舊的。儲存空間不夠或被禁用時只是記不下來，不影響儀表板其他功能。
/// </summary>
public sealed class SourceSnapshotStore(GameApiClient api, BrowserStorage storage)
{
    public SourceSnapshotData Data { get; private set; } = new();

    private bool _loaded;

    /// <summary>
    /// 確認「上個月」的快照已經記下；沒有就向遊戲要並存起來。遊戲月份改變、或剛連上時呼叫。
    /// 回傳這次有沒有新記下一個月（呼叫端據此更新畫面）。
    /// </summary>
    public async Task<bool> RecordAsync(GameInfo game, CancellationToken ct)
    {
        await EnsureLoadedAsync(game.GameId);

        var previous = SourceSnapshotData.PreviousMonth(game.Date);
        if (previous is null || Data.HasMonth(previous))
            return false;

        var sources = await api.GetSourcesAsync(null, "lastMonth", ct);
        Data.AddMonth(previous, sources);
        await SaveAsync();
        return true;
    }

    private async Task EnsureLoadedAsync(string gameId)
    {
        if (!_loaded)
        {
            _loaded = true;
            Data = await storage.GetJsonAsync(StorageKeys.SourceSnapshots, new SourceSnapshotData());
        }
        if (Data.GameId != gameId)
            Data = new SourceSnapshotData { GameId = gameId };
    }

    private async Task SaveAsync()
    {
        try
        {
            await storage.SetJsonAsync(StorageKeys.SourceSnapshots, Data);
        }
        catch (JSException)
        {
            // 超過瀏覽器儲存上限或被禁用：這次記不下來，圖上就沒有那個月的機器明細
        }
    }
}
