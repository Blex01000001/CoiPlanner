using System.Text.RegularExpressions;

namespace CoiPlanner.Domain.Tests;

/// <summary>
/// Pages, components and JS must not carry hard-coded Chinese UI text: it belongs in <c>UiStrings</c>.
/// Comments, developer-only log/error messages and the fixed Chinese category keys of the dashboard charts are allowed.
/// </summary>
public class NoHardcodedChineseTests
{
    private static readonly Regex Han = new(@"[\u4e00-\u9fff]");
    private static readonly Regex Comments = new(@"/\*.*?\*/|@\*.*?\*@|<!--.*?-->|(?<![:""'])//[^\n]*", RegexOptions.Singleline);

    // Developer-facing messages (not shown in the UI).
    private static readonly Regex DevOnly = new(@"Logger\.Log|console\.(error|warn|log)|throw new Error|\.catch\(");

    // resourceCharts.js: Domain's fixed Chinese source/sink category names are series keys, translated by C#.
    private static readonly string[] FixedKeyFiles = { "resourceCharts.js" };

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "CoiPlanner.csproj"))) return dir.FullName;
        throw new InvalidOperationException("repo root not found");
    }

    [Fact]
    public void PagesComponentsAndScripts_HaveNoHardCodedChinese()
    {
        var root = RepoRoot();
        var files = new[] { "Components" }.SelectMany(d => Directory.EnumerateFiles(Path.Combine(root, d), "*.razor*", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(Path.Combine(root, "wwwroot", "js"), "*.js", SearchOption.AllDirectories));
        var found = new List<string>();
        foreach (var file in files)
        {
            if (FixedKeyFiles.Contains(Path.GetFileName(file))) continue;
            var text = Comments.Replace(File.ReadAllText(file), "");
            foreach (var line in text.Split('\n'))
                if (Han.IsMatch(line) && !DevOnly.IsMatch(line))
                    found.Add($"{Path.GetRelativePath(root, file)}: {line.Trim()}");
        }
        Assert.True(found.Count == 0, "Hard-coded Chinese (move it to UiStrings):\n" + string.Join("\n", found));
    }
}
