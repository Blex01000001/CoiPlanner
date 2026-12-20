using System.Text.Json.Serialization;

namespace CoiPlanner.Domain.Models;

// Captain of Industry 內建 Web API（/api/v1，只讀）的回應格式。實際回傳樣本在 samples/。
// 日期是「年-月-日」文字（例如 "1852-7-6"）；流量陣列是 [本月, 上月, 今年, 去年, 累計]。

/// <summary>/game-info。<see cref="SessionId"/> 每次開始或載入遊戲都會改變，換了就要丟掉之前的快取。</summary>
public sealed record GameInfo(
    string Date,
    long Tick,
    bool IsPaused,
    double Speed,
    string GameId,
    string SessionId);

/// <summary>/server-info。<see cref="OtherOrigins"/> 是 none、get 或 getAndPost；從其他網站（例如 GitHub Pages）讀取至少要 get。</summary>
public sealed record ServerInfo(string Date, long Tick, int Port, string OtherOrigins)
{
    /// <summary>其他來源的網頁能不能讀取（none 時瀏覽器會擋掉所有請求）。</summary>
    public bool AllowsOtherOrigins => OtherOrigins is "get" or "getAndPost";
}

/// <summary>/products 的一個產品。名稱是遊戲目前的語言。</summary>
public sealed record GameProduct(string Id, string Name, string Kind, bool IsUnlocked);

public sealed record ProductListResponse(
    string Date,
    long Tick,
    List<GameProduct> Products,
    List<string> UnknownIds);

/// <summary>/products/stats 一個產品的數字。Produced／Consumed 是 [本月, 上月, 今年, 去年, 累計]。</summary>
public sealed record ProductStats(
    double Quantity,
    double Stored,
    double StorageCapacity,
    double[] Produced,
    double[] Consumed,
    double[]? ProducedByImport = null,
    double[]? ConsumedByExport = null)
{
    /// <summary>期間的索引（陣列是 [本月, 上月, 今年, 去年, 累計]）。</summary>
    public const int ThisMonth = 0;
    public const int LastMonth = 1;
    public const int ThisYear = 2;
    public const int Lifetime = 4;
}

public sealed record StatsResponse(
    string Date,
    long Tick,
    Dictionary<string, ProductStats> Products,
    List<string> UnknownIds);

/// <summary>/products/history。每個序列由舊到新，最後一格是進行中的期間（月：本月；日：今天）。</summary>
public sealed record HistoryResponse(
    string Date,
    long Tick,
    string Resolution,
    string Start,
    Dictionary<string, Dictionary<string, double[]>> Products,
    List<string> UnknownIds);

/// <summary>來源或去向的一列。<c>Type</c> 是 recipe、fuel、entity 等；recipe 列有 <c>Recipe</c> 與 <c>Machine</c>。</summary>
public sealed record SourceRow(string Type, double Quantity, string? Recipe, string? Machine, string? Entity);

public sealed record SourceSide(double Total, List<SourceRow> Rows);

public sealed record ProductSources(SourceSide Produced, SourceSide Consumed);

/// <summary>/products/sources。<see cref="Names"/> 把配方與機器 id 對成名稱。</summary>
public sealed record SourcesResponse(
    string Date,
    long Tick,
    string Period,
    Dictionary<string, ProductSources> Products,
    Dictionary<string, string> Names,
    List<string> UnknownIds);

/// <summary>Web API 的錯誤回應（/api 底下一律是 JSON）。</summary>
public sealed record GameApiError(string Error, string Message);
