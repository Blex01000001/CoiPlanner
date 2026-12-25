namespace CoiPlanner.Domain.Services;

/// <summary>
/// 英文與中文兩份名稱對照表。物品用 id 查；機器與配方只有名稱（來源／去向的標籤是遊戲當時語言組好的字串，也存在快照裡），
/// 所以用「名稱 → id」反查（兩種語言的名稱都認），再換成目標語言的名稱。
/// 反查不到、或同名對應到好幾個 id 而目標名稱不一致時，原樣回傳。
/// </summary>
public sealed class NameBook
{
    public static readonly NameBook Empty = new(GameNames.Empty, GameNames.Empty);

    private readonly GameNames _en;
    private readonly GameNames _zh;
    private readonly Dictionary<string, List<string>> _machineIds;
    private readonly Dictionary<string, List<string>> _recipeIds;

    public NameBook(GameNames english, GameNames chinese)
    {
        _en = english.NormalizedEnglish();   // 顯示用統一寫法；下面的反查仍用遊戲原本的寫法
        _zh = chinese;
        _machineIds = Reverse(english.Machines, chinese.Machines);
        _recipeIds = Reverse(english.Recipes, chinese.Recipes);
    }

    public GameNames For(bool chinese) => chinese ? _zh : _en;

    public string? Product(string productId, bool chinese) => For(chinese).Product(productId);

    public string Machine(string name, bool chinese) => Translate(name, _machineIds, For(chinese).Machine);

    public string Recipe(string name, bool chinese) => Translate(name, _recipeIds, For(chinese).Recipe);

    private static string Translate(string name, Dictionary<string, List<string>> ids, Func<string, string?> target)
    {
        if (!ids.TryGetValue(name, out var candidates))
            return name;
        var translated = candidates.Select(target).Where(n => n is not null).Distinct().ToList();
        return translated.Count == 1 ? translated[0]! : name;
    }

    private static Dictionary<string, List<string>> Reverse(params IReadOnlyDictionary<string, string>[] maps)
    {
        var result = new Dictionary<string, List<string>>();
        foreach (var map in maps)
            foreach (var (id, name) in map)
            {
                if (!result.TryGetValue(name, out var list))
                    result[name] = list = [];
                if (!list.Contains(id))
                    list.Add(id);
            }
        return result;
    }
}
