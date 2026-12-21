namespace CoiPlanner.Services;

/// <summary>
/// 載入 JS 模組時網址後面的版本號（<c>?v=</c>）：組件的版本加上這次建置的識別碼（每次重新建置都會變）。
/// 只用組件版本（部署時是 commit SHA）的話，本機開發時（版本號不變）改了 JS 但沒換版本，瀏覽器會繼續用舊的快取模組。
/// </summary>
public static class AssetVersion
{
    public static readonly string Current = Build();

    private static string Build()
    {
        var assembly = typeof(AssetVersion).Assembly;
        var info = System.Reflection.CustomAttributeExtensions
            .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(assembly)?.InformationalVersion ?? "dev";
        return $"{info}-{assembly.ManifestModule.ModuleVersionId:N}";
    }
}
