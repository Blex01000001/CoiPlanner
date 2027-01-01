using CoiPlanner.Domain.Models;
using CoiPlanner.Domain.Services;

namespace CoiPlanner.Services;

public enum ConnectionState { Connecting, Connected, Disconnected }

/// <summary>
/// 資源儀表板的資料與輪詢：game-info 每 3 秒、stats 每 5 秒；連不上時自動重試（間隔漸增）。
/// <c>sessionId</c> 一變（開始或載入遊戲）就丟掉所有快取。頁面離開後輪詢繼續到 <see cref="Stop"/>。
/// 全部只送 GET。事件在 UI 執行緒（WASM 只有一條）觸發。
/// </summary>
public sealed class ResourceStore(GameApiClient api, SourceSnapshotStore snapshots) : IDisposable
{
    public static readonly TimeSpan InfoInterval = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan StatsInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan[] RetryDelays = [InfoInterval, TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(30)];

    private CancellationTokenSource? _cts;
    private int _failures;
    private long _statsTick = -1;
    private string? _catalogMonth;
    private string? _historyMonth;
    private string? _snapshotMonth;
    private bool _statsDirty;

    // 詳細頁的快取：鍵含 sessionId 與日期／月份，換遊戲或換日時自然失效
    private readonly Dictionary<string, (object Value, DateTime At)> _detailCache = [];

    /// <summary>進行中的資料（本月、今天的點）重新向遊戲要的最短間隔：遊戲在跑時這些數字一直在變，換月或換日才更新會讓圖停在舊的。</summary>
    public static readonly TimeSpan InProgressRefresh = TimeSpan.FromSeconds(30);

    public ConnectionState State { get; private set; } = ConnectionState.Connecting;
    public StoreError? LastError { get; private set; }
    public GameInfo? Game { get; private set; }
    public ServerInfo? Server { get; private set; }

    /// <summary>最近一次從遊戲成功收到 game-info 或 stats 的時間（UTC）；還沒收到時是 null。</summary>
    public DateTime? LastUpdatedUtc { get; private set; }

    /// <summary>全部產品（含未解鎖），依名稱排序。</summary>
    public IReadOnlyList<GameProduct> Catalog { get; private set; } = [];

    /// <summary>遊戲裡釘選的產品 id，依釘選順序。</summary>
    public IReadOnlyList<string> PinnedIds { get; private set; } = [];

    public StatsResponse? Stats { get; private set; }

    /// <summary>清單「120 天庫存」欄的趨勢線資料：產品 id → 最近 120 天的每日存量（由舊到新，最後一格是今天）。還沒抓到時是空的。</summary>
    public IReadOnlyDictionary<string, double[]> StockTrends { get; private set; } = new Dictionary<string, double[]>();

    /// <summary>趨勢線的天數（遊戲只保留約 4 個月的日資料，所以 120 天大致是全部）。</summary>
    public const int TrendDays = 120;

    private string? _trendDate;
    private DateTime _trendFetchedAt = DateTime.MinValue;
    public HistoryResponse? RecentHistory { get; private set; }

    /// <summary>目前使用的遊戲 Web API 位址。</summary>
    public string ApiBaseUrl => api.BaseUrl;

    /// <summary>產品圖示網址；沒連上時是空字串（不送請求）。</summary>
    public string IconUrl(string productId) => Game is null ? "" : api.IconUrl(productId, Game.SessionId);

    /// <summary>換位址（web_api_start 用了別的埠）。要在 <see cref="Start"/> 之前設定。</summary>
    public void UseBaseUrl(string? url) => api.BaseUrl = string.IsNullOrWhiteSpace(url) ? GameApiClient.DefaultBaseUrl : url.Trim();

    public event Action? Changed;

    public bool IsRunning => _cts is not null;

    public void Start()
    {
        if (_cts is not null)
            return;
        _cts = new CancellationTokenSource();
        _ = InfoLoopAsync(_cts.Token);
        _ = StatsLoopAsync(_cts.Token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    public void Dispose() => Stop();

    /// <summary>目前資料表的列（含未解鎖時，未解鎖的補成全 0）。</summary>
    public List<ResourceRow> BuildRows(bool includeLocked) =>
        Stats is null ? [] : ResourceMetrics.BuildAll(Catalog.Where(p => includeLocked || p.IsUnlocked), Stats, RecentHistory, includeLocked);

    private async Task InfoLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await PollInfoAsync(ct);
                _failures = 0;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e) when (e is HttpRequestException or TimeoutException or GameApiException or System.Text.Json.JsonException)
            {
                _failures++;
                Disconnect(Describe(e));
            }

            var delay = _failures == 0 ? InfoInterval : RetryDelays[Math.Min(_failures, RetryDelays.Length - 1)];
            try { await Task.Delay(delay, ct); } catch (OperationCanceledException) { return; }
        }
    }

    private async Task PollInfoAsync(CancellationToken ct)
    {
        var info = await api.GetGameInfoAsync(ct);
        var sessionChanged = Game is not null && Game.SessionId != info.SessionId;
        var firstConnect = State != ConnectionState.Connected;

        if (sessionChanged)
            ResetSession();

        Game = info;
        LastUpdatedUtc = DateTime.UtcNow;
        State = ConnectionState.Connected;
        LastError = null;

        if (firstConnect || sessionChanged || Server is null)
            Server = await api.GetServerInfoAsync(ct);

        // 產品會在遊戲中解鎖，所以每個遊戲月重抓一次目錄與最近月史；釘選可能隨時改，隨 stats 一起抓
        var month = MonthKey(info.Date);
        if (_catalogMonth != month || Catalog.Count == 0)
        {
            var all = await api.GetProductsAsync(includeLocked: true, ct: ct);
            Catalog = all.Products.OrderBy(p => p.Name, StringComparer.CurrentCulture).ToList();
            _catalogMonth = month;
            _statsDirty = true;
        }
        // 每個遊戲月記一次「上月」的機器明細（沒記過才會真的向遊戲要）；失敗不影響其他資料
        if (_snapshotMonth != month)
        {
            try
            {
                await snapshots.RecordAsync(info, ct);
                _snapshotMonth = month;
            }
            catch (Exception e) when (e is HttpRequestException or TimeoutException or GameApiException or System.Text.Json.JsonException)
            {
            }
        }
        if (_historyMonth != month)
        {
            RecentHistory = await api.GetHistoryAsync(null, "month", "produced,consumed,quantity,producedByImport,consumedByExport", ResourceMetrics.RecentMonths, ct);
            _historyMonth = month;
            _statsDirty = true;
        }
        Changed?.Invoke();
    }

    private async Task StatsLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            // 第一次資料還沒到時短間隔重試，連上後馬上有畫面
            try { await Task.Delay(Stats is null ? TimeSpan.FromMilliseconds(500) : StatsInterval, ct); } catch (OperationCanceledException) { return; }

            // 遊戲執行中，同一個 tick 代表同一份資料；暫停時仍可能被指令改變，所以照常抓
            if (State != ConnectionState.Connected || Game is null || (Game.Tick == _statsTick && !Game.IsPaused && !_statsDirty))
                continue;
            try
            {
                var tick = Game.Tick;
                var pinned = await api.GetProductsAsync(pinned: true, ct: ct);
                Stats = await api.GetStatsAsync(ct);
                PinnedIds = pinned.Products.Select(p => p.Id).ToList();
                _statsTick = tick;
                _statsDirty = false;
                LastUpdatedUtc = DateTime.UtcNow;
                Changed?.Invoke();
                await RefreshTrendsAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e) when (e is HttpRequestException or TimeoutException or GameApiException or System.Text.Json.JsonException)
            {
                // 下一輪重試；連線狀態由 game-info 的輪詢判斷
                LastError = Describe(e);
            }
        }
    }

    // 趨勢線每個遊戲日才會變，而且一次要全部產品的 120 天（約 100 KB），所以換日後最多每 20 秒抓一次；失敗就保留舊的，不影響其他資料
    private async Task RefreshTrendsAsync(CancellationToken ct)
    {
        if (Game is null || (_trendDate == Game.Date && StockTrends.Count > 0) || DateTime.UtcNow - _trendFetchedAt < TimeSpan.FromSeconds(20))
            return;
        try
        {
            var response = await api.GetHistoryAsync(null, "day", "quantity", TrendDays, ct);
            StockTrends = response.Products
                .Where(p => p.Value.TryGetValue("quantity", out _))
                .ToDictionary(p => p.Key, p => p.Value["quantity"]);
            _trendDate = Game.Date;
            _trendFetchedAt = DateTime.UtcNow;
            Changed?.Invoke();
        }
        catch (Exception e) when (e is HttpRequestException or TimeoutException or GameApiException or System.Text.Json.JsonException)
        {
            _trendFetchedAt = DateTime.UtcNow;   // 下次輪詢再試，不要每 5 秒都重打
        }
    }

    private void Disconnect(StoreError reason)
    {
        State = ConnectionState.Disconnected;
        LastError = reason;
        Changed?.Invoke();
    }

    private void ResetSession()
    {
        Catalog = [];
        PinnedIds = [];
        Stats = null;
        RecentHistory = null;
        StockTrends = new Dictionary<string, double[]>();
        _trendDate = null;
        _trendFetchedAt = DateTime.MinValue;
        Server = null;
        _catalogMonth = _historyMonth = _snapshotMonth = null;
        _statsTick = -1;
        _detailCache.Clear();
    }

    private static StoreError Describe(Exception e) => e switch
    {
        TimeoutException => new("err.timeout"),
        GameApiException g => new("err.game", g.Message),
        System.Text.Json.JsonException => new("err.format"),
        _ => new("err.connect"),
    };

    /// <summary>"年-月-日" 取到月；格式不對時原樣當鍵。</summary>
    internal static string MonthKey(string date) =>
        GameApiJson.ParseDate(date) is { } d ? $"{d.Year}-{d.Month}" : date;

    // 詳細頁（點選產品）資料，按需取得並快取

    /// <summary>瀏覽器記下的每月機器明細。</summary>
    public SourceSnapshotData SourceSnapshots => snapshots.Data;

    /// <summary>本月到目前為止這個產品的明細（誰生產、誰消耗），圖上最後一根長條用；換日才重抓。</summary>
    public async Task<List<WhoQuantity>> GetThisMonthWhoAsync(string productId, CancellationToken ct = default)
    {
        var sources = await CachedAsync($"thisMonth|{productId}", Game?.Date ?? "", () => api.GetSourcesAsync([productId], "thisMonth", ct), InProgressRefresh);
        return sources.Products.TryGetValue(productId, out var p) ? SourceSnapshotData.ToWho(p, sources.Names) : [];
    }

    /// <summary>上月這個產品的明細（誰生產、誰消耗），給右欄的產出／消耗面板用；一個遊戲月才重抓。</summary>
    public async Task<List<WhoQuantity>> GetLastMonthWhoAsync(string productId, CancellationToken ct = default)
    {
        var sources = await CachedAsync($"lastMonth|{productId}", MonthKey(Game?.Date ?? ""), () => api.GetSourcesAsync([productId], "lastMonth", ct));
        return sources.Products.TryGetValue(productId, out var p) ? SourceSnapshotData.ToWho(p, sources.Names) : [];
    }

    /// <summary>
    /// 兩張折線圖（產出與消耗、歷史存量）的資料。30 天的存量用日資料，其他範圍都用月資料（見 <see cref="HistoryRanges"/>）；
    /// 日資料換日才重抓，月資料換月才重抓。
    /// </summary>
    public Task<HistoryView> GetHistoryViewAsync(string productId, HistoryRange range, CancellationToken ct = default) =>
        CachedAsync($"history|{productId}|{range}", HistoryRanges.StockIsDaily(range) ? Game?.Date ?? "" : MonthKey(Game?.Date ?? ""), async () =>
        {
            var monthly = await api.GetHistoryAsync([productId], "month", HistoryRanges.MonthSeries(range), HistoryRanges.MonthCount(range), ct);
            var daily = HistoryRanges.StockIsDaily(range)
                ? await api.GetHistoryAsync([productId], "day", "quantity,stored", HistoryRanges.DailyCount, ct)
                : null;
            return HistoryRanges.Build(range, productId, monthly, daily);
        }, InProgressRefresh);

    /// <summary>熱力圖用：全部產品在這個範圍內每月的產出、消耗、存量（含進行中的月份），範圍和折線圖共用（<see cref="HistoryRanges.MonthCount"/>）。按需抓，一個遊戲月內快取；進行中的存量點每 30 秒可重抓。</summary>
    public Task<HistoryResponse> GetHeatmapHistoryAsync(HistoryRange range, CancellationToken ct = default) =>
        CachedAsync($"heatmap|{range}", MonthKey(Game?.Date ?? ""), () => api.GetHistoryAsync(null, "month", Heatmaps.Series, HistoryRanges.MonthCount(range) + 1, ct), InProgressRefresh);

    /// <summary>30 天範圍的庫存水位熱力圖：全部產品最近 30 天的每日存量（日資料只有存量）。換日才重抓。</summary>
    public Task<HistoryResponse> GetHeatmapDailyAsync(CancellationToken ct = default) =>
        CachedAsync("heatmapDaily", Game?.Date ?? "", () => api.GetHistoryAsync(null, "day", "quantity", HistoryRanges.DailyCount, ct));

    // 快取鍵含場次與日期／月份（換遊戲、換日、換月自然失效）；maxAge 讓進行中的資料（本月的點、今天的點）超過時間也重抓。
    private async Task<T> CachedAsync<T>(string key, string stamp, Func<Task<T>> fetch, TimeSpan? maxAge = null) where T : class
    {
        var fullKey = $"{Game?.SessionId}|{key}|{stamp}";
        if (_detailCache.TryGetValue(fullKey, out var hit) && (maxAge is null || DateTime.UtcNow - hit.At < maxAge))
            return (T)hit.Value;
        var value = await fetch();
        // 同一個產品舊日期的項目沒用了，一起丟掉，避免越積越多
        foreach (var stale in _detailCache.Keys.Where(k => k.Contains($"|{key}|") && k != fullKey).ToList())
            _detailCache.Remove(stale);
        _detailCache[fullKey] = (value, DateTime.UtcNow);
        return value;
    }
}

/// <summary>連線或更新失敗的原因：<see cref="Key"/> 是 <see cref="UiStrings"/> 的鍵（畫面依目前語言翻譯），<see cref="Detail"/> 是遊戲回傳的原文（有的話代入 {0}）。</summary>
public sealed record StoreError(string Key, string? Detail = null);
