using CoiPlanner.Domain.Models;
using CoiPlanner.Domain.Services;

namespace CoiPlanner.Domain.Tests;

/// <summary>測試用：把規劃問題（鍵＋參數）組成中文或英文句子，斷言就能和以前一樣檢查句子內容。</summary>
internal static class IssueText
{
    public static string Zh(this PlanIssue issue) => UiStrings.Format(issue.Key, chinese: true, [.. issue.Args]);

    public static string En(this PlanIssue issue) => UiStrings.Format(issue.Key, chinese: false, [.. issue.Args]);
}
