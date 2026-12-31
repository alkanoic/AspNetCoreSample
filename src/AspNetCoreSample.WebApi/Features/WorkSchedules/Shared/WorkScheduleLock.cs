using AspNetCoreSample.DataModel.Models;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// 勤務予定の行ロック。「予定を参照する実績の保存」と「予定の確定解除」が同時に走っても、
/// 確定していない予定を実績が参照しないようにする(INV-WRK-001)。
/// トランザクションを開始し、読み取りから書き込みまでロックを保持する。呼び出し側がコミットする。
/// EF Core の LINQ には行ロックの構文がないため、この型に限り FromSql を使う。
/// </summary>
public sealed class WorkScheduleLock
{
    private readonly SampleContext _db;

    public WorkScheduleLock(SampleContext db)
    {
        _db = db;
    }

    /// <summary>
    /// 予定を参照する側(勤務実績)のロック。参照どうしは待たせず、予定の更新だけを待たせる。
    /// 状態にかかわらずロックし、判定の途中で予定が確定されることも防ぐ。予定がなければ何もロックしない。
    /// </summary>
    public async Task<IDbContextTransaction> BeginSharedAsync(int employeeId, DateOnly workDate, CancellationToken cancellationToken)
    {
        return await BeginAsync(SharedRows(employeeId, workDate), cancellationToken);
    }

    /// <summary>すでに開始したトランザクションの中で、<see cref="BeginSharedAsync"/> と同じロックを取る。</summary>
    public async Task AcquireSharedAsync(int employeeId, DateOnly workDate, CancellationToken cancellationToken)
    {
        if (_db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("トランザクションを開始してから呼び出してください。");
        }

        await SharedRows(employeeId, workDate).AsNoTracking().ToListAsync(cancellationToken);
    }

    /// <summary>参照されていないことを確かめてから予定を更新する側(確定解除)のロック。</summary>
    public async Task<IDbContextTransaction> BeginExclusiveAsync(int id, CancellationToken cancellationToken)
    {
        return await BeginAsync(
            _db.WorkSchedules.FromSql($"SELECT * FROM work_schedule WHERE id = {id} FOR UPDATE"),
            cancellationToken);
    }

    private IQueryable<WorkSchedule> SharedRows(int employeeId, DateOnly workDate) =>
        _db.WorkSchedules.FromSql($"SELECT * FROM work_schedule WHERE employee_id = {employeeId} AND work_date = {workDate} FOR SHARE");

    private async Task<IDbContextTransaction> BeginAsync(IQueryable<WorkSchedule> lockedRows, CancellationToken cancellationToken)
    {
        var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await lockedRows.AsNoTracking().ToListAsync(cancellationToken);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}
