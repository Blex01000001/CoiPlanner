namespace CoiPlanner.Domain.Services;

/// <summary>history 圖表橫軸的標籤。月序列依 history 的 start 往後數；日序列只標相對今天的天數（不假設遊戲的月長）。</summary>
public static class HistoryLabels
{
    /// <summary>從 <paramref name="start"/>（"年-月-日"）起連續 <paramref name="count"/> 個月，一年 12 個月，例如 "1851-7"。start 格式不對時用 1、2、3…。</summary>
    public static List<string> Months(string start, int count)
    {
        if (GameApiJson.ParseDate(start) is not { } d)
            return Enumerable.Range(1, count).Select(i => i.ToString()).ToList();

        var labels = new List<string>(count);
        var index = d.Year * 12 + (d.Month - 1);
        for (var i = 0; i < count; i++)
        {
            var at = index + i;
            labels.Add($"{at / 12}-{at % 12 + 1}");
        }
        return labels;
    }

    /// <summary>最後一格是今天，往前依序是「-1 天」「-2 天」…。</summary>
    public static List<string> Days(int count) =>
        Enumerable.Range(0, count).Select(i => count - 1 - i == 0 ? "今天" : $"-{count - 1 - i} 天").ToList();
}
