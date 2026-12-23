using System.Text.RegularExpressions;

namespace AspNetCoreSample.WebApi.Test.WorkScheduleTest;

/// <summary>
/// 設計書(AGG-xxx)の状態遷移図と状態の表を読み取り、操作ごとの遷移を返す。
/// </summary>
public sealed partial class AggregateStateSpec
{
    private const string Initial = "[*]";

    private readonly Dictionary<string, string> _dbValues = [];
    private readonly List<(string From, string To, string OperationId)> _transitions = [];

    private AggregateStateSpec()
    {
    }

    /// <summary>塊を作る操作と、作った直後の状態(DB 保存値)。</summary>
    public IEnumerable<(string OperationId, string To)> Creations =>
        _transitions.Where(t => t.From == Initial).Select(t => (t.OperationId, _dbValues[t.To]));

    /// <summary>
    /// 作成以外の操作と全状態の組。To は遷移後の状態(DB 保存値)で、図に遷移がない組は null(操作が拒否される)。
    /// </summary>
    public IEnumerable<(string OperationId, string From, string? To)> Matrix =>
        from operationId in _transitions.Where(t => t.From != Initial).Select(t => t.OperationId).Distinct()
        from state in _dbValues
        let to = _transitions.Where(t => t.OperationId == operationId && t.From == state.Key).Select(t => t.To).SingleOrDefault()
        select (operationId, state.Value, to is null ? null : _dbValues[to]);

    public static AggregateStateSpec Load(string aggregateId)
    {
        var spec = new AggregateStateSpec();
        var lines = File.ReadAllLines(Assert.Single(Directory.GetFiles(AggregateDesignSpec.FindAggregatesDirectory(), $"{aggregateId}_*.md")));
        foreach (var match in lines.Select(l => TransitionRegex().Match(l)).Where(m => m.Success))
        {
            spec._transitions.Add((match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value));
        }

        foreach (var line in lines.SkipWhile(l => l != "| 状態 | 識別子 | DB 保存値 |").Skip(2).TakeWhile(l => l.StartsWith('|')))
        {
            var cells = line.Trim('|').Split('|', StringSplitOptions.TrimEntries);
            spec._dbValues.Add(cells[0], cells[2]);
        }

        Assert.True(spec._transitions.Count > 0 && spec._dbValues.Count > 0, $"{aggregateId} の状態遷移図か状態の表を読み取れません");
        return spec;
    }

    [GeneratedRegex(@"^\s*(\S+)\s*-->\s*(\S+?)\s*:\s*(OP-\S+)")]
    private static partial Regex TransitionRegex();
}
