using System.Text.RegularExpressions;
using CoiPlanner.Domain.Services;

namespace CoiPlanner.Domain.Tests;

public class UiStringsTests
{
    [Fact]
    public void EveryEntry_HasBothLanguages()
    {
        foreach (var (key, (en, zh)) in UiStrings.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(en), $"{key}: English is empty");
            Assert.False(string.IsNullOrWhiteSpace(zh), $"{key}: Chinese is empty");
        }
    }

    [Fact]
    public void Placeholders_MatchBetweenLanguages()
    {
        static List<string> Slots(string s) => Regex.Matches(s, @"\{\d+\}").Select(m => m.Value).Distinct().Order().ToList();
        foreach (var (key, (en, zh)) in UiStrings.All)
            Assert.True(Slots(en).SequenceEqual(Slots(zh)), $"{key}: placeholders differ");
    }

    [Fact]
    public void FlowCategories_AllHaveEnglishNames()
    {
        // Domain 的分類名稱是固定的鍵，畫面靠 "cat.<名稱>" 翻譯
        var names = FlowCategories.Origins.Select(o => o.Label)
            .Concat(FlowCategories.SinkParts.Select(s => s.Label))
            .Append(FlowCategories.RecipesLabel).Append(FlowCategories.DumpedLabel)
            .Append(SourceSnapshotData.UnrecordedLabel);
        foreach (var name in names)
            Assert.True(UiStrings.All.ContainsKey("cat." + name), $"missing cat.{name}");
    }

    [Fact]
    public void RangeLabels_Exist()
    {
        foreach (var key in new[] { "days30", "days180", "year1", "year5", "year10" })
            Assert.True(UiStrings.All.ContainsKey("range." + key));
    }
}
