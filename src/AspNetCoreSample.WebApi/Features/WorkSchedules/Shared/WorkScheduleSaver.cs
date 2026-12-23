using AspNetCoreSample.DataModel.Models;

using Microsoft.EntityFrameworkCore;

using Npgsql;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// 勤務予定の塊を 1 トランザクションで保存する。楽観排他は WORK_SCHEDULE.ROW_VERSION の一致で行う。
/// </summary>
public sealed class WorkScheduleSaver
{
    private readonly SampleContext _db;

    public WorkScheduleSaver(SampleContext db)
    {
        _db = db;
    }

    /// <summary>新規登録。一意制約(従業員×勤務日)違反は WRK-E002 に変換する。</summary>
    public async Task<int> InsertAsync(WorkSchedule schedule, CancellationToken cancellationToken)
    {
        _db.WorkSchedules.Add(schedule);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new WorkScheduleRuleException(
                WorkScheduleErrors.DuplicatedSchedule, WorkScheduleErrors.DuplicatedScheduleMessage);
        }

        return schedule.Id;
    }

    /// <summary>
    /// ヘッダの更新(状態・確定情報・更新者)。<paramref name="expectedRowVersion"/> と一致しなければ WRK-E011。
    /// <paramref name="newDetails"/> が非 null のとき、明細を全置換(DELETE→INSERT)する。
    /// </summary>
    public async Task UpdateAsync(
        WorkSchedule schedule,
        int expectedRowVersion,
        IReadOnlyList<WorkScheduleDetail>? newDetails,
        CancellationToken cancellationToken)
    {
        // Handler が行ロックのためにトランザクションを開始していれば、それに参加する(コミットは Handler が行う)
        await using var transaction = _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var affected = await _db.WorkSchedules
            .Where(x => x.Id == schedule.Id && x.RowVersion == expectedRowVersion)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(x => x.Status, schedule.Status)
                    .SetProperty(x => x.ConfirmedAt, schedule.ConfirmedAt)
                    .SetProperty(x => x.ConfirmedBy, schedule.ConfirmedBy)
                    .SetProperty(x => x.RowVersion, expectedRowVersion + 1)
                    .SetProperty(x => x.UpdateAt, schedule.UpdateAt)
                    .SetProperty(x => x.UpdateUser, schedule.UpdateUser),
                cancellationToken);
        if (affected == 0)
        {
            throw new WorkScheduleRuleException(
                WorkScheduleErrors.ConcurrencyConflict, WorkScheduleErrors.ConcurrencyConflictMessage);
        }

        if (newDetails is not null)
        {
            await _db.WorkScheduleDetails
                .Where(x => x.WorkScheduleId == schedule.Id)
                .ExecuteDeleteAsync(cancellationToken);
            _db.WorkScheduleDetails.AddRange(newDetails);
            await _db.SaveChangesAsync(cancellationToken);
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
    }
}
