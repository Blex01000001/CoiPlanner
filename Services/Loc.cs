using System.Text.RegularExpressions;
using CoiPlanner.Domain.Services;

namespace CoiPlanner.Services;

public enum Language { English, Chinese }

/// <summary>
/// 介面語言（全站共用一個設定）：<c>L["key"]</c> 取文字、<c>L.Format("key", args)</c> 帶參數。
/// 預設英文，選擇存在瀏覽器（<see cref="StorageKeys.Language"/>）；字串表在 <see cref="UiStrings"/>。
/// 物品、機器、配方名稱：依介面語言查對照表（<see cref="NameBook"/>，id → 名稱），查不到就用遊戲給的名稱。
/// </summary>
public sealed class Loc(BrowserStorage storage, NameBook names, CoiPlanner.Domain.Models.GameData data)
{
    // 自訂（沒有遊戲名稱）的機器與配方：資料檔的中文名稱 → nameEn；英文介面用
    private readonly Dictionary<string, string> _customMachines = data.Machines.Where(m => m.NameEn is not null).ToDictionary(m => m.Name, m => m.NameEn!);
    private readonly Dictionary<string, string> _customRecipes = data.Recipes.Where(r => r.NameEn is not null).ToDictionary(r => r.Name, r => r.NameEn!);

    public Language Language { get; private set; } = Language.English;

    /// <summary>語言變了；頁面收到後重畫。</summary>
    public event Action? Changed;

    public bool IsChinese => Language == Language.Chinese;

    private bool _initialized;

    /// <summary>讀出瀏覽器裡存的語言（沒有就維持英文）。可重複呼叫，只有第一次會讀；語言因此改變時會通知頁面重畫。</summary>
    public async Task InitAsync()
    {
        if (_initialized)
            return;
        _initialized = true;
        if (await storage.GetStringAsync(StorageKeys.Language) is { } saved && Enum.TryParse<Language>(saved, out var language) && language != Language)
        {
            Language = language;
            Changed?.Invoke();
        }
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

    /// <summary>規劃問題的句子：訊息鍵與參數由 Domain 給，這裡依目前語言組成。</summary>
    public string Issue(CoiPlanner.Domain.Models.PlanIssue issue) => Format(issue.Key, [.. issue.Args]);

    public string Format(string key, params object[] args) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, Get(key), args);

    private string Get(string key) =>
        UiStrings.All.TryGetValue(key, out var s) ? (IsChinese ? s.Zh : s.En) : key;

    /// <summary>
    /// 物品顯示名稱：用目前介面語言的對照表（遊戲現在是別的語言也一樣）；對照表沒有這個 id（新版遊戲才有的物品）時，
    /// 用遊戲 API 給的名稱（<paramref name="gameName"/>）。
    /// </summary>
    /// <summary>英文名稱（語音固定用英文，不管介面語言）。</summary>
    public string EnglishItemName(string productId, string gameName) => names.Product(productId, false) ?? gameName;

    public string ItemName(string productId, string gameName) => names.Product(productId, IsChinese) ?? gameName;

    /// <summary>資料檔（Data/*.json）的物品名稱換成介面語言：有 <c>gameId</c> 的查對照表，沒有（自訂項目）或查不到就用資料檔的名稱。</summary>
    public string DataItemName(CoiPlanner.Domain.Models.Product product) =>
        product.GameId is { } id ? ItemName(id, product.Name) : product.Name;

    /// <summary>機器分類（資料檔的中文名稱，如「冶金」）換成介面語言；沒有翻譯就原樣。</summary>
    public string Category(string name) => Lookup("mcat." + name, name);

    /// <summary>物品單位（資料檔的中文，如「單位」）換成介面語言；沒有翻譯就原樣。</summary>
    public string Unit(string unit) => Lookup("unit." + unit, unit);

    /// <summary>維修種類（資料檔的中文，如「維修I」）換成介面語言；沒有翻譯就原樣。</summary>
    public string Maintenance(string type) => Lookup("maint." + type, type);

    /// <summary>運輸方式名稱：依 id 查字串表，沒有就用資料檔的名稱。</summary>
    public string TransportName(CoiPlanner.Domain.Models.Transport transport) => Lookup("transport." + transport.Id, transport.Name);

    private string Lookup(string key, string fallback) => UiStrings.All.ContainsKey(key) ? Get(key) : fallback;

    /// <summary>畫布 JS 用的字串表（UiStrings 裡 <c>js.</c> 開頭的鍵，傳去時去掉前綴）；JS 不存字典，換語言時重新傳。</summary>
    public Dictionary<string, string> JsStrings() => JsStrings("js.");

    /// <summary>同上，但取指定前綴的鍵（機器關聯圖用 <c>graph.js.</c>）。</summary>
    public Dictionary<string, string> JsStrings(string prefix) =>
        UiStrings.All.Keys.Where(k => k.StartsWith(prefix)).ToDictionary(k => k[prefix.Length..], Get);

    /// <summary>機器名稱（遊戲當時語言的名稱）換成介面語言；對照表沒有就原樣。</summary>
    public string MachineName(string name) =>
        !IsChinese && _customMachines.TryGetValue(name, out var en) ? en : names.Machine(name, IsChinese);

    /// <summary>配方名稱（遊戲當時語言的名稱）換成介面語言；對照表沒有就原樣。</summary>
    public string RecipeName(string name) =>
        !IsChinese && _customRecipes.TryGetValue(name, out var en) ? en : names.Recipe(name, IsChinese);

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
    /// 「機器：配方」把兩段各自換成介面語言的名稱；其他（實體名稱）是遊戲給的名稱。英文介面把中文冒號換成英文冒號。
    /// </summary>
    public string Who(string name)
    {
        const string suffix = MonthlyWho.CategorySuffix;
        if (name.EndsWith(suffix))
            return Who(name[..^suffix.Length]) + (IsChinese ? suffix : " " + this["cat.suffix"]);
        if (UiStrings.All.ContainsKey("cat." + name))
            return this["cat." + name];
        if (name.IndexOf('：') is var colon and > 0)
            return MachineName(name[..colon]) + (IsChinese ? "：" : ": ") + RecipeName(name[(colon + 1)..]);
        return name;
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
