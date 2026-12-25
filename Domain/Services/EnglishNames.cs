using System.Text.RegularExpressions;

namespace CoiPlanner.Domain.Services;

/// <summary>
/// 英文名稱的統一寫法（遊戲自己的英文大小寫與階段寫法不一致）：句首大寫、其餘單字小寫（縮寫與羅馬數字不動）、
/// 羅馬數字放在名稱最後（Maintenance II depot → Maintenance depot II）、微晶片階段不加空格（stage 1 a → stage 1a）。
/// 只用在顯示；遊戲組好的標籤（也存在快照裡）仍用原始名稱反查。
/// </summary>
public static partial class EnglishNames
{
    public static string Normalize(string name)
    {
        name = RomanInMiddle().Replace(name, "$1 $3 $2");
        name = StageLetter().Replace(name, "stage $1$2");
        var words = name.Split(' ');
        for (var i = 1; i < words.Length; i++)
            if (CapitalizedWord().IsMatch(words[i]))
                words[i] = char.ToLowerInvariant(words[i][0]) + words[i][1..];
        return string.Join(' ', words);
    }

    [GeneratedRegex(@"^(\S+) (II|III|IV) ([a-z]\w*)$")]
    private static partial Regex RomanInMiddle();

    [GeneratedRegex(@"stage (\d) ([a-d])\b")]
    private static partial Regex StageLetter();

    [GeneratedRegex(@"^[A-Z][a-z]+$")]
    private static partial Regex CapitalizedWord();
}
