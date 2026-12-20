using System.Text.RegularExpressions;

namespace CoiPlanner.Domain.Services;

/// <summary>
/// 產品的英文縮寫（像遊戲官方儀表板那樣的四個字母，例如 Product_Steel → STEE、Product_FuelGas → FUEG、Product_ConstructionParts2 → CONP2）。
/// 規則：把產品 id（去掉 Product_ 前綴）依大小寫拆成單字；一個單字取前 4 個字母；兩個單字取第一個單字的前 3 個字母加第二個單字的第一個字母；三個以上再加第三個單字的第一個字母（官方是四個字母，會讓「壓縮鐵廢料」和「鐵廢料」撞名，多一個字母才分得開）；
/// 結尾的數字（等級）照原樣接在後面。
/// </summary>
public static partial class ProductCodes
{
    private const string Prefix = "Product_";

    // 單字：大寫開頭的字（Fuel）、連續大寫（PCB）、數字（2、1A）
    [GeneratedRegex(@"[A-Z][a-z]+|[A-Z]+(?![a-z])|\d+[A-Z]?|[a-z]+")]
    private static partial Regex WordPattern();

    public static string Abbreviate(string productId)
    {
        var name = productId.StartsWith(Prefix, StringComparison.Ordinal) ? productId[Prefix.Length..] : productId;
        var words = WordPattern().Matches(name).Select(m => m.Value).ToList();
        if (words.Count == 0)
            return name.ToUpperInvariant();

        // 結尾的數字（等級）另外處理，接在縮寫後面
        var suffix = char.IsDigit(words[^1][0]) && words.Count > 1 ? words[^1] : "";
        if (suffix.Length > 0)
            words.RemoveAt(words.Count - 1);

        var code = words.Count == 1
            ? Take(words[0], 4)
            : Take(words[0], 3) + Take(words[1], 1) + (words.Count >= 3 ? Take(words[2], 1) : "");
        return (code + suffix).ToUpperInvariant();
    }

    private static string Take(string word, int length) => word.Length <= length ? word : word[..length];
}
