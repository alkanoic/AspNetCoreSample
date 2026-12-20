using System.Data.Common;
using System.Text.RegularExpressions;

using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AspNetCoreSample.WebApi.Test.WorkScheduleTest;

/// <summary>
/// 実行された SQL から、触れたテーブルと操作(INSERT / UPDATE / DELETE / SELECT)を記録する。
/// 設計書「データ更新仕様」の表と、Handler が実際に触るテーブルの一致検査に使う。
/// </summary>
public sealed partial class TableAccessRecorder : DbCommandInterceptor
{
    private readonly List<(string Table, string Action)> _accesses = [];
    private readonly List<string> _unparsed = [];

    /// <summary>
    /// テーブルを特定できなかった SQL。EF Core の LINQ / ExecuteUpdate / ExecuteDelete が作る SQL 以外
    /// (生 SQL など)が実行されたことを示すため、空であることをテストで確認する。
    /// </summary>
    public IReadOnlyList<string> Unparsed => _unparsed;

    /// <summary>テーブル名(大文字)→ 操作の集合</summary>
    public IReadOnlyDictionary<string, SortedSet<string>> Accesses =>
        _accesses
            .GroupBy(a => a.Table)
            .ToDictionary(g => g.Key, g => new SortedSet<string>(g.Select(a => a.Action), StringComparer.Ordinal));

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Record(command.CommandText);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        Record(command.CommandText);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        Record(command.CommandText);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Record(command.CommandText);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    {
        Record(command.CommandText);
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result,
        CancellationToken cancellationToken = default)
    {
        Record(command.CommandText);
        return ValueTask.FromResult(result);
    }

    private void Record(string sql)
    {
        var text = sql.TrimStart();
        foreach (var action in new[] { "INSERT", "UPDATE", "DELETE" })
        {
            if (text.StartsWith(action, StringComparison.OrdinalIgnoreCase))
            {
                var match = action switch
                {
                    "INSERT" => InsertTable().Match(text),
                    "UPDATE" => UpdateTable().Match(text),
                    _ => DeleteTable().Match(text),
                };
                if (match.Success)
                {
                    _accesses.Add((match.Groups[1].Value.ToUpperInvariant(), action));
                }
                else
                {
                    _unparsed.Add(sql);
                }

                return;
            }
        }

        var reads = ReadTable().Matches(text);
        if (!text.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) || reads.Count == 0)
        {
            _unparsed.Add(sql);
            return;
        }

        foreach (Match match in reads)
        {
            _accesses.Add((match.Groups[1].Value.ToUpperInvariant(), "SELECT"));
        }
    }

    [GeneratedRegex("""^INSERT\s+INTO\s+"?(?:public"?\."?)?(\w+)""", RegexOptions.IgnoreCase)]
    private static partial Regex InsertTable();

    [GeneratedRegex("""^UPDATE\s+"?(?:public"?\."?)?(\w+)""", RegexOptions.IgnoreCase)]
    private static partial Regex UpdateTable();

    [GeneratedRegex("""^DELETE\s+FROM\s+"?(?:public"?\."?)?(\w+)""", RegexOptions.IgnoreCase)]
    private static partial Regex DeleteTable();

    [GeneratedRegex("""\b(?:FROM|JOIN)\s+"?(?:public"?\."?)?(\w+)""", RegexOptions.IgnoreCase)]
    private static partial Regex ReadTable();
}
