using System.Text.Json;
using Microsoft.JSInterop;

namespace CoiPlanner.Services;

/// <summary>瀏覽器 localStorage 用到的鍵名，集中在這裡，避免散落各頁面。這些資料只存在使用者自己的瀏覽器裡。</summary>
public static class StorageKeys
{
    /// <summary>產線規劃的自動存檔（ProductionPlan 的 JSON）。</summary>
    public const string Plan = "coiplanner.plan";

    /// <summary>配方成本頁：原料權重（物品 id → 權重）。</summary>
    public const string CostWeights = "coiplanner.costWeights";

    /// <summary>配方成本頁：指定的中間物品做法（物品 id → 配方 id）。</summary>
    public const string CostRecipes = "coiplanner.costRecipes";

    /// <summary>配方成本頁：上次選擇的目標物品 id。</summary>
    public const string CostProduct = "coiplanner.costProduct";

    /// <summary>機器關聯圖：使用者加入的機器（各自選用的配方）、倉庫與連線（<c>GraphSave</c> 的 JSON）。</summary>
    public const string GraphPlan = "coiplanner.graphPlan";

    /// <summary>資源儀表板：每月「誰生產、誰消耗」快照（<c>SourceSnapshotData</c> 的 JSON，只保留最近 120 個月）。</summary>
    public const string SourceSnapshots = "coiplanner.sourceSnapshots";

    /// <summary>資源儀表板：自選分頁的資源 id（依選擇順序的 JSON 字串陣列）。</summary>
    public const string ResourceCustom = "coiplanner.resourceCustom";

    /// <summary>資源儀表板：進出口樹狀圖選的期間（<c>ProductStats</c> 的期間索引：0 本月、1 上月、2 今年、4 累計）。</summary>
    public const string ResourceTradePeriod = "coiplanner.resourceTradePeriod";

    /// <summary>資源儀表板：圖表選的時間範圍（<c>HistoryRange</c> 的名稱）。</summary>
    public const string ResourceRange = "coiplanner.resourceRange";

    /// <summary>資源儀表板：語音提示的設定（<c>SpeechSettings</c> 的 JSON：開關、音量、音調、語速、語音）。</summary>
    public const string Speech = "coiplanner.speech";

    /// <summary>介面語言（<c>Language</c> 的名稱：English／Chinese；沒有時是英文）。</summary>
    public const string Language = "coiplanner.language";

    /// <summary>資源儀表板：遊戲 Web API 的位址（預設 http://127.0.0.1:3073；web_api_start 用了別的埠時才需要）。</summary>
    public const string GameApiBase = "coiplanner.gameApiBase";
}

/// <summary>
/// 讀寫瀏覽器的 localStorage。讀 JSON 時內容壞掉或不存在一律回傳預設值，不丟例外：
/// 這些都是使用者的偏好或自動存檔，壞掉時用預設值繼續就好（規劃檔另有自己的讀取與提示，見 Planner）。
/// </summary>
public sealed class BrowserStorage(IJSRuntime js)
{
    public ValueTask<string?> GetStringAsync(string key) => js.InvokeAsync<string?>("localStorage.getItem", key);

    public ValueTask SetStringAsync(string key, string value) => js.InvokeVoidAsync("localStorage.setItem", key, value);

    public ValueTask RemoveAsync(string key) => js.InvokeVoidAsync("localStorage.removeItem", key);

    /// <summary>讀出 JSON 並轉成 T；沒有資料或內容壞掉時回傳 fallback。</summary>
    public async Task<T> GetJsonAsync<T>(string key, T fallback)
    {
        var json = await GetStringAsync(key);
        if (string.IsNullOrEmpty(json))
            return fallback;
        try
        {
            return JsonSerializer.Deserialize<T>(json) ?? fallback;
        }
        catch (JsonException)
        {
            return fallback;
        }
    }

    public ValueTask SetJsonAsync<T>(string key, T value) => SetStringAsync(key, JsonSerializer.Serialize(value));
}
