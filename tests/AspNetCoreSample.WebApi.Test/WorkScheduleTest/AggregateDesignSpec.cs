namespace AspNetCoreSample.WebApi.Test.WorkScheduleTest;

/// <summary>
/// 設計書(AGG-xxx)の操作ごとの「データ更新仕様」/「取得内容」の表を読み取る。
/// 操作 ID(OP-WRK-001 など)が書かれた塊の設計書を docs/design/ssot/aggregates から探す。
/// テーブル名(大文字)→ 操作の集合(INSERT / UPDATE / DELETE / SELECT)。「DELETE→INSERT」は 2 操作として扱う。
/// </summary>
public static class AggregateDesignSpec
{
    private static readonly string[] SpecHeadings = ["#### データ更新仕様", "#### 取得内容"];

    public static IReadOnlyDictionary<string, SortedSet<string>> Load(string operationId)
    {
        var lines = File.ReadAllLines(FindAggregateFile(operationId));

        var start = Array.FindIndex(lines, l => l.StartsWith($"### {operationId} ", StringComparison.Ordinal));
        var end = Array.FindIndex(lines, start + 1, l => l.StartsWith("### ", StringComparison.Ordinal));
        var operationLines = lines[start..(end < 0 ? lines.Length : end)];

        var heading = Array.FindIndex(operationLines, l => SpecHeadings.Contains(l.Trim()));
        Assert.True(heading >= 0, $"{operationId} にデータ更新仕様/取得内容の表がありません");
        var isReference = operationLines[heading].Contains("取得内容", StringComparison.Ordinal);

        var spec = new Dictionary<string, SortedSet<string>>();
        foreach (var line in operationLines.Skip(heading + 1).SkipWhile(l => !l.StartsWith('|'))
                     .TakeWhile(l => l.StartsWith('|')).Skip(2))
        {
            var cells = line.Trim('|').Split('|', StringSplitOptions.TrimEntries);
            var table = cells[0].ToUpperInvariant();
            var actions = isReference ? ["SELECT"] : cells[1].Split('→', StringSplitOptions.TrimEntries);
            spec[table] = new SortedSet<string>(actions, StringComparer.Ordinal);
        }

        return spec;
    }

    private static string FindAggregateFile(string operationId) =>
        Directory.GetFiles(FindAggregatesDirectory(), "AGG-*.md")
            .SingleOrDefault(f => File.ReadLines(f).Any(l => l.StartsWith($"### {operationId} ", StringComparison.Ordinal)))
            ?? throw new FileNotFoundException($"設計書に {operationId} がありません");

    public static string FindAggregatesDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var aggregates = Path.Combine(dir.FullName, "docs", "design", "ssot", "aggregates");
            if (Directory.Exists(aggregates))
            {
                return aggregates;
            }
        }

        throw new FileNotFoundException("docs/design/ssot/aggregates が見つかりません");
    }
}
