using AspNetCoreSample.DataModel.Models;

using Microsoft.EntityFrameworkCore;

using Npgsql;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// 勤務実績の塊を 1 トランザクションで保存する。楽観排他は WORK_ACTUAL.ROW_VERSION の一致で行う。
/// </summary>
public sealed class WorkActualSaver
{
    private readonly SampleContext _db;

    public WorkActualSaver(SampleContext db)
    {
        _db = db;
    }

    /// <summary>新規登録。一意制約(従業員×勤務日)違反は WRK-E102 に変換する。</summary>
    public async Task<int> InsertAsync(WorkActual actual, CancellationToken cancellationToken)
    {
        _db.WorkActuals.Add(actual);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new WorkActualRuleException(
                WorkActualErrors.DuplicatedActual, WorkActualErrors.DuplicatedActualMessage);
        }

        return actual.Id;
    }

    /// <summary>
    /// ヘッダの更新(状態・差異区分・勤務予定 ID・理由・確定情報・更新者)。
    /// <paramref name="expectedRowVersion"/> と一致しなければ WRK-E111。
    /// <paramref name="newDetails"/> が非 null のとき、明細を全置換(DELETE→INSERT)する。
    /// </summary>
    public async Task UpdateAsync(
        WorkActual actual,
        int expectedRowVersion,
        IReadOnlyList<WorkActualDetail>? newDetails,
        CancellationToken cancellationToken)
    {
        // Handler が行ロックのためにトランザクションを開始していれば、それに参加する(コミットは Handler が行う)
        await using var transaction = _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var affected = await _db.WorkActuals
            .Where(x => x.Id == actual.Id && x.RowVersion == expectedRowVersion)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(x => x.Status, actual.Status)
                    .SetProperty(x => x.DifferenceType, actual.DifferenceType)
                    .SetProperty(x => x.WorkScheduleId, actual.WorkScheduleId)
                    .SetProperty(x => x.Reason, actual.Reason)
                    .SetProperty(x => x.ConfirmedAt, actual.ConfirmedAt)
                    .SetProperty(x => x.ConfirmedBy, actual.ConfirmedBy)
                    .SetProperty(x => x.RowVersion, expectedRowVersion + 1)
                    .SetProperty(x => x.UpdateAt, actual.UpdateAt)
                    .SetProperty(x => x.UpdateUser, actual.UpdateUser),
                cancellationToken);
        if (affected == 0)
        {
            throw new WorkActualRuleException(
                WorkActualErrors.ConcurrencyConflict, WorkActualErrors.ConcurrencyConflictMessage);
        }

        if (newDetails is not null)
        {
            await _db.WorkActualDetails
                .Where(x => x.WorkActualId == actual.Id)
                .ExecuteDeleteAsync(cancellationToken);
            _db.WorkActualDetails.AddRange(newDetails);
            await _db.SaveChangesAsync(cancellationToken);
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
    }
}
