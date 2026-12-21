using System.Text.RegularExpressions;
using CoiPlanner.Domain.Services;

namespace CoiPlanner.Services;

public enum Language { English, Chinese }

/// <summary>
/// 介面語言（目前只有資源儀表板使用）：<c>L["key"]</c> 取文字、<c>L.Format("key", args)</c> 帶參數。
/// 預設英文，選擇存在瀏覽器（<see cref="StorageKeys.Language"/>）；字串表在 <see cref="UiStrings"/>。
/// 物品名稱：介面是英文時查英文對照表（<see cref="GameNames"/>，id → 名稱），查不到就用遊戲給的名稱；介面是中文時用遊戲給的名稱（目前沒有中文對照表）。
/// </summary>
public sealed class Loc(BrowserStorage storage, GameNames englishNames)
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
    /// 物品顯示名稱：介面是英文時用英文對照表（遊戲現在是中文也一樣顯示英文）；對照表沒有這個 id（新版遊戲才有的物品）、
    /// 或介面是中文時，用遊戲 API 給的名稱（<paramref name="gameName"/>）。
    /// </summary>
    public string ItemName(string productId, string gameName) =>
        !IsChinese && englishNames.Product(productId) is { } name ? name : gameName;

    /// <summary>
    /// 搜尋用：名稱含 <paramref name="query"/> 就算符合，不分大小寫；顯示的名稱和遊戲給的名稱都可以搜
    /// （英文介面搜得到中文遊戲名稱，反過來也是），所以換語言不會讓原本打得出來的字搜不到。
    /// </summary>
    public bool NameMatches(string productId, string gameName, string query) =>
        string.IsNullOrWhiteSpace(query)
        || ItemName(productId, gameName).Contains(query.Trim(), StringComparison.CurrentCultureIgnoreCase)
        || gameName.Contains(query.Trim(), StringComparison.CurrentCultureIgnoreCase);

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
