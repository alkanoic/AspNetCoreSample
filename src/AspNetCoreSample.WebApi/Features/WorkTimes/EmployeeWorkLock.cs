using AspNetCoreSample.DataModel.Models;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace AspNetCoreSample.WebApi.Features.WorkTimes;

/// <summary>
/// 従業員の行ロック。同じ従業員の別の日の登録・変更が同時に走っても、時間帯が重ならないようにする
/// (INV-WRK-003 / INV-WRK-004)。勤務日ごとに行が分かれ、まだない行はロックできないため、従業員の行で順番を待たせる。
/// EF Core の LINQ には行ロックの構文がないため、この型に限り FromSql を使う。
/// </summary>
public sealed class EmployeeWorkLock
{
    private readonly SampleContext _db;

    public EmployeeWorkLock(SampleContext db)
    {
        _db = db;
    }

    /// <summary>
    /// トランザクションを開始し、従業員をロックする。呼び出し側がコミットする。従業員がいなければ何もロックしない。
    /// 従業員を参照する行の追加(外部キーの検査)は待たせない。
    /// </summary>
    public async Task<IDbContextTransaction> BeginAsync(int employeeId, CancellationToken cancellationToken)
    {
        var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await _db.Employees
                .FromSql($"SELECT * FROM employee WHERE id = {employeeId} FOR NO KEY UPDATE")
                .AsNoTracking()
                .ToListAsync(cancellationToken);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}
