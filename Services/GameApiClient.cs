using System.Text.Json;
using CoiPlanner.Domain.Models;
using CoiPlanner.Domain.Services;

namespace CoiPlanner.Services;

/// <summary>Web API 回了錯誤（HTTP 狀態不是 200）。</summary>
public sealed class GameApiException(int statusCode, string code, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;

    /// <summary>API 的錯誤代碼（例如 unknownRoute）；不是 JSON 的錯誤是 http。</summary>
    public string Code { get; } = code;
}

/// <summary>
/// Captain of Industry 內建 Web API 的唯讀用戶端：只送 GET 到 /api/v1/*，不呼叫 POST /command。
/// 連不上（遊戲沒開、沒允許其他來源）時丟 <see cref="HttpRequestException"/>；逾時丟 <see cref="TimeoutException"/>。
/// </summary>
public sealed class GameApiClient(HttpClient http)
{
    public const string DefaultBaseUrl = "http://127.0.0.1:3073";

    /// <summary>遊戲 Web API 的位址；web_api_start 換了埠時由使用者在瀏覽器設定（<see cref="StorageKeys.GameApiBase"/>）。</summary>
    public string BaseUrl { get; set; } = DefaultBaseUrl;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

    public Task<GameInfo> GetGameInfoAsync(CancellationToken ct = default) => GetAsync<GameInfo>("game-info", ct);

    public Task<ServerInfo> GetServerInfoAsync(CancellationToken ct = default) => GetAsync<ServerInfo>("server-info", ct);

    /// <summary>產品目錄；<paramref name="pinned"/> 是遊戲裡釘選的產品（依釘選順序）。</summary>
    public Task<ProductListResponse> GetProductsAsync(bool pinned = false, bool includeLocked = false, CancellationToken ct = default) =>
        GetAsync<ProductListResponse>("products" + Query(("pinned", pinned ? "true" : null), ("includeLocked", includeLocked ? "true" : null)), ct);

    /// <summary>全部已解鎖產品的目前數量與各期流量。</summary>
    public Task<StatsResponse> GetStatsAsync(CancellationToken ct = default) =>
        GetAsync<StatsResponse>("products/stats" + Query(("series", "quantity,stored,storageCapacity,produced,consumed,producedByImport,consumedByExport")), ct);

    /// <summary><paramref name="ids"/> 為 null 時是全部已解鎖產品。</summary>
    public Task<HistoryResponse> GetHistoryAsync(
        IEnumerable<string>? ids, string resolution, string series, int count, CancellationToken ct = default) =>
        GetAsync<HistoryResponse>("products/history" + Query(
            ("ids", ids is null ? null : string.Join(',', ids)), ("resolution", resolution), ("series", series), ("count", count.ToString())), ct);

    /// <summary><paramref name="ids"/> 為 null 時是全部已解鎖產品。</summary>
    public Task<SourcesResponse> GetSourcesAsync(IEnumerable<string>? ids, string period, CancellationToken ct = default) =>
        GetAsync<SourcesResponse>("products/sources" + Query(("ids", ids is null ? null : string.Join(',', ids)), ("period", period)), ct);

    /// <summary>產品圖示網址（瀏覽器直接載入）。<c>v</c> 讓載入新遊戲後重抓；伺服器忽略它。</summary>
    public string IconUrl(string productId, string sessionId) =>
        $"{BaseUrl.TrimEnd('/')}/api/v1/icons/{Uri.EscapeDataString(productId)}?v={Uri.EscapeDataString(sessionId)}";

    private static string Query(params (string Key, string? Value)[] pairs)
    {
        var parts = pairs.Where(p => p.Value is not null).Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value!)}").ToList();
        return parts.Count == 0 ? "" : "?" + string.Join('&', parts);
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        try
        {
            using var response = await http.GetAsync($"{BaseUrl.TrimEnd('/')}/api/v1/{path}", timeout.Token);
            var text = await response.Content.ReadAsStringAsync(timeout.Token);
            if (!response.IsSuccessStatusCode)
                throw ToException((int)response.StatusCode, response.Content.Headers.ContentType?.MediaType, text);
            return GameApiJson.Parse<T>(text);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"遊戲 {Timeout.TotalSeconds:0} 秒內沒有回應");
        }
    }

    // /api 底下的錯誤是固定格式的 JSON；在讀路徑之前發生的錯誤是純文字，所以先看 Content-Type
    private static GameApiException ToException(int status, string? mediaType, string body)
    {
        if (mediaType == "application/json")
        {
            try
            {
                var error = GameApiJson.Parse<GameApiError>(body);
                return new GameApiException(status, error.Error, error.Message);
            }
            catch (JsonException)
            {
            }
        }
        return new GameApiException(status, "http", $"HTTP {status}");
    }
}
