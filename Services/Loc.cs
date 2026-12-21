using System.Text.RegularExpressions;
using CoiPlanner.Domain.Services;

namespace CoiPlanner.Services;

public enum Language { English, Chinese }

/// <summary>
/// 介面語言（目前只有資源儀表板使用）：<c>L["key"]</c> 取文字、<c>L.Format("key", args)</c> 帶參數。
/// 預設英文，選擇存在瀏覽器（<see cref="StorageKeys.Language"/>）；字串表在 <see cref="UiStrings"/>。
/// 物品、機器、配方的名稱不在這裡：它們來自遊戲 API（遊戲目前的語言）；<see cref="ItemName"/> 是之後「物品名稱隨介面切換」的接入點。
/// </summary>
public sealed class Loc(BrowserStorage storage)
{
    public Language Language { get; private set; } = Language.English;

    /// <summary>語言變了；頁面收到後重畫。</summary>
    public event Action? Changed;

    public bool IsChinese => Language == Language.Chinese;

    /// <summary>讀出瀏覽器裡存的語言（沒有就維持英文）。只需要呼叫一次。</summary>
    public async Task InitAsync()
    {
        if (await storage.GetStringAsync(StorageKeys.Language) is { } saved && Enum.TryParse<Language>(saved, out var language))
            Language = language;
    }

    public async Task SetAsync(Language language)
    {
        if (language == Language)
            return;
        Language = language;
        await storage.SetStringAsync(StorageKeys.Language, language.ToString());
        Changed?.Invoke();
    }

    public string this[string key] => Get(key);

    public string Format(string key, params object[] args) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, Get(key), args);

    private string Get(string key) =>
        UiStrings.All.TryGetValue(key, out var s) ? (IsChinese ? s.Zh : s.En) : key;

    /// <summary>
    /// 物品顯示名稱。目前直接用遊戲 API 給的名稱（<paramref name="gameName"/>）；
    /// 之後做「物品名稱隨介面切換」時，在這裡依 <paramref name="productId"/> 查對照表即可，呼叫端不用改。
    /// </summary>
    public string ItemName(string productId, string gameName) => gameName;

    public string Range(HistoryRange range) => this[range switch
    {
        HistoryRange.Days30 => "range.days30",
        HistoryRange.Days180 => "range.days180",
        HistoryRange.Year1 => "range.year1",
        HistoryRange.Year5 => "range.year5",
        _ => "range.year10",
    }];

    /// <summary>
    /// 來源／去向的名稱。Domain 用中文名稱當固定的鍵（也存在瀏覽器的快照裡），顯示時才換成目前語言：
    /// 已知的分類查字串表（「建築生產（分類）」會翻成「Buildings (category)」）；
    /// 其他（機器：配方、實體名稱）是遊戲給的名稱，只把中文冒號換成英文冒號。
    /// </summary>
    public string Who(string name)
    {
        const string suffix = MonthlyWho.CategorySuffix;
        if (name.EndsWith(suffix))
            return Who(name[..^suffix.Length]) + (IsChinese ? suffix : " " + this["cat.suffix"]);
        if (UiStrings.All.ContainsKey("cat." + name))
            return this["cat." + name];
        return IsChinese ? name : name.Replace("：", ": ");
    }

    /// <summary>圖表橫軸的日標籤（Domain 產生中文的「今天」「-N 天」）。</summary>
    public string DayLabel(string label)
    {
        if (IsChinese)
            return label;
        if (label == "今天")
            return this["day.today"];
        var m = Regex.Match(label, @"^-(\d+) 天$");
        return m.Success ? $"-{m.Groups[1].Value} d" : label;
    }
}
