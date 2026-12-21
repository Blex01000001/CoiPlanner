using System.Reflection;
using CoiPlanner.Domain.Services;

namespace CoiPlanner.Services;

/// <summary>讀出編進組件的名稱對照表（<c>Resources/names.en.json</c>、<c>names.zh.json</c>，用 <c>scripts/export-game-names.py</c> 更新）。</summary>
public static class GameNameMaps
{
    public static NameBook Load(Assembly assembly) => new(Read(assembly, "Names/en.json"), Read(assembly, "Names/zh.json"));

    private static GameNames Read(Assembly assembly, string resource)
    {
        using var stream = assembly.GetManifestResourceStream(resource);
        if (stream is null)
            return GameNames.Empty;   // 沒有對照表時所有名稱退回遊戲給的名稱
        using var reader = new StreamReader(stream);
        return GameNames.FromJson(reader.ReadToEnd());
    }
}
