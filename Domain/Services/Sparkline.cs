using System.Globalization;

namespace CoiPlanner.Domain.Services;

/// <summary>迷你趨勢線（沒有座標軸）的座標：把一串數字縮放到指定大小的方框裡，給 SVG polyline 用。</summary>
public static class Sparkline
{
    /// <summary>
    /// 回傳 "x,y x,y ..."（y 往下增加，所以數值大的在上面）。少於 2 個點回傳空字串；
    /// 全部相同時畫在正中間的一條水平線。每列自己縮放（最小值在底、最大值在頂），看的是走勢不是絕對值。
    /// </summary>
    public static string Points(IReadOnlyList<double> values, double width, double height, double padding = 1)
    {
        if (values.Count < 2)
            return "";

        var min = values.Min();
        var max = values.Max();
        var span = max - min;
        var inner = height - 2 * padding;
        var parts = new string[values.Count];
        for (var i = 0; i < values.Count; i++)
        {
            var x = width * i / (values.Count - 1);
            var y = span == 0 ? height / 2 : padding + inner * (1 - (values[i] - min) / span);
            parts[i] = string.Create(CultureInfo.InvariantCulture, $"{x:0.#},{y:0.#}");
        }
        return string.Join(' ', parts);
    }
}
