using System.Text.Json;

namespace CoiPlanner.Domain.Services;

/// <summary>
/// 遊戲名稱對照表：遊戲穩定的 id（Product_Iron、IronCasting、CasterT2）→ 某個語言的名稱。
/// 由 <c>scripts/export-game-names.py</c> 在遊戲切成該語言時從 Web API 匯出（<c>Resources/names.&lt;語言&gt;.json</c>），
/// 讓介面語言（英文／中文）可以決定名稱的語言，不必跟著遊戲目前的語言。查不到的 id 回傳 null，呼叫端退回遊戲給的名稱。
/// </summary>
public sealed class GameNames
{
    public static readonly GameNames Empty = new("", new Dictionary<string, string>(), new Dictionary<string, string>(), new Dictionary<string, string>());

    public string Language { get; }

    private readonly IReadOnlyDictionary<string, string> _products;
    private readonly IReadOnlyDictionary<string, string> _machines;
    private readonly IReadOnlyDictionary<string, string> _recipes;

    /// <summary>名稱改成統一寫法（<see cref="EnglishNames"/>）的副本；配方名稱裡嵌的物品名稱一起換。</summary>
    public GameNames NormalizedEnglish()
    {
        var products = _products.ToDictionary(p => p.Key, p => EnglishNames.Normalize(p.Value));
        var machines = _machines.ToDictionary(m => m.Key, m => EnglishNames.Normalize(m.Value));
        var replacements = _products.Values.Distinct().Select(v => (v, EnglishNames.Normalize(v))).Where(x => x.v != x.Item2)
            .OrderByDescending(x => x.v.Length).ToList();
        var recipes = _recipes.ToDictionary(r => r.Key, r =>
        {
            var name = r.Value;
            foreach (var (from, to) in replacements)
                name = name.Replace(from, to);
            return name;
        });
        return new GameNames(Language, products, machines, recipes);
    }

    private GameNames(string language, IReadOnlyDictionary<string, string> products,
        IReadOnlyDictionary<string, string> machines, IReadOnlyDictionary<string, string> recipes)
    {
        Language = language;
        _products = products;
        _machines = machines;
        _recipes = recipes;
    }

    public int ProductCount => _products.Count;

    public IReadOnlyDictionary<string, string> Machines => _machines;

    public IReadOnlyDictionary<string, string> Recipes => _recipes;

    public string? Product(string productId) => _products.GetValueOrDefault(productId);

    public string? Machine(string machineId) => _machines.GetValueOrDefault(machineId);

    public string? Recipe(string recipeId) => _recipes.GetValueOrDefault(recipeId);

    /// <summary>解析匯出的 JSON；內容壞掉時丟 <see cref="JsonException"/>（建置時就該被測試擋下來，不是執行時才發現）。</summary>
    public static GameNames FromJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return new GameNames(
            root.TryGetProperty("language", out var language) ? language.GetString() ?? "" : "",
            Section(root, "products"), Section(root, "machines"), Section(root, "recipes"));
    }

    private static Dictionary<string, string> Section(JsonElement root, string name) =>
        root.TryGetProperty(name, out var section) && section.ValueKind == JsonValueKind.Object
            ? section.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String).ToDictionary(p => p.Name, p => p.Value.GetString()!)
            : [];
}
