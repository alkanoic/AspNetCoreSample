using System.Text.RegularExpressions;

namespace DbContainer.Test;

/// <summary>
/// 設計書(docs/design/ssot/aggregates)の「ポリシー | 識別子 | 対象操作 | ロール」の表を読む。
/// 生成した初期データが、設計書のとおりに DB へ入ることを確かめるために使う。
/// </summary>
internal static partial class DesignPolicies
{
    public static IReadOnlyList<(string Name, string[] Roles)> Load()
    {
        var policies = Directory.EnumerateFiles(FindAggregates(), "AGG-*.md")
            .SelectMany(path => PolicyRow().Matches(File.ReadAllText(path)))
            .Select(m => (
                m.Groups["name"].Value,
                m.Groups["roles"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)))
            .ToList();

        // 表の形が変わって読めなくなったとき、空のまま合格にしない
        Assert.NotEmpty(policies);
        return policies;
    }

    private static string FindAggregates()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "docs", "design", "ssot", "aggregates");
            if (Directory.Exists(path))
            {
                return path;
            }
        }

        throw new DirectoryNotFoundException("docs/design/ssot/aggregates が見つかりません");
    }

    [GeneratedRegex(@"^\| `(?<name>[A-Za-z0-9_.-]+)` \| \w+ \| OP-[^|]+ \| (?<roles>[^|]+) \|\s*$", RegexOptions.Multiline)]
    private static partial Regex PolicyRow();
}
