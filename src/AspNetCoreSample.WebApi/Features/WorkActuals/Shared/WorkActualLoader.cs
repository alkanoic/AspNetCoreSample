using AspNetCoreSample.DataModel.Models;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// 更新対象の勤務実績(WORK_ACTUAL)を読み込む。更新系の Handler が使う。
/// 明細は全置換または件数確認のみで、更新前の内容を使わないため読み込まない。
/// 読み取り専用の参照は Entity を返さず、OP-WRK-110 の射影クエリを使う。
/// </summary>
public sealed class WorkActualLoader
{
    private readonly SampleContext _db;

    public WorkActualLoader(SampleContext db)
    {
        _db = db;
    }

    public async Task<WorkActual> LoadAsync(int id, CancellationToken cancellationToken)
    {
        return await _db.WorkActuals
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new WorkActualNotFoundException(id);
    }
}
