using System.Data.Common;

using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AspNetCoreSample.WebApi.Test.WorkScheduleTest;

/// <summary>
/// 指定した文字列で始まる最初の SQL を、実行の直前で止める。
/// 「読み取りと書き込みの間に、ほかの操作が割り込む」状況を、待ち時間に頼らずに再現するために使う。
/// </summary>
public sealed class CommandGate : DbCommandInterceptor
{
    private readonly string _sqlPrefix;
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public CommandGate(string sqlPrefix)
    {
        _sqlPrefix = sqlPrefix;
    }

    /// <summary>対象の SQL の直前に達すると完了する。</summary>
    public Task Reached => _reached.Task;

    /// <summary>止めていた SQL を実行させる。</summary>
    public void Open() => _opened.TrySetResult();

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        await WaitAsync(command, cancellationToken);
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        await WaitAsync(command, cancellationToken);
        return result;
    }

    private async Task WaitAsync(DbCommand command, CancellationToken cancellationToken)
    {
        if (command.CommandText.TrimStart().StartsWith(_sqlPrefix, StringComparison.OrdinalIgnoreCase) && _reached.TrySetResult())
        {
            await _opened.Task.WaitAsync(cancellationToken);
        }
    }
}
