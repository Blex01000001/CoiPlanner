using System.Text.Json;

namespace CoiPlanner.Domain.Services;

/// <summary>解析 Web API 的 JSON（camelCase）。壞掉的內容會丟 <see cref="JsonException"/>，由呼叫端當成這次請求失敗。</summary>
public static class GameApiJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static T Parse<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, Options) ?? throw new JsonException("回應是空的");

    /// <summary>遊戲日期（"年-月-日"）轉成可比較的數字；格式不對回傳 null。</summary>
    public static (int Year, int Month, int Day)? ParseDate(string? text)
    {
        var parts = text?.Split('-');
        if (parts is { Length: 3 }
            && int.TryParse(parts[0], out var y) && int.TryParse(parts[1], out var m) && int.TryParse(parts[2], out var d))
            return (y, m, d);
        return null;
    }
}
