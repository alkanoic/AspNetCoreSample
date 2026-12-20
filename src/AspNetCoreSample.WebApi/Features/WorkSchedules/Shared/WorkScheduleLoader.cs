using AspNetCoreSample.DataModel.Models;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// 更新対象の勤務予定(WORK_SCHEDULE)を読み込む。更新系の Handler が使う。
/// 明細は全置換または件数確認のみで、更新前の内容を使わないため読み込まない
/// (設計書の「データ更新仕様」にない読み取りを増やさない)。
/// 読み取り専用の参照は Entity を返さず、OP-WRK-010/011 の射影クエリを使う。
/// </summary>
public sealed class WorkScheduleLoader
{
    private readonly SampleContext _db;

    public WorkScheduleLoader(SampleContext db)
    {
        _db = db;
    }

    public async Task<WorkSchedule> LoadAsync(int id, CancellationToken cancellationToken)
    {
        return await _db.WorkSchedules
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new WorkScheduleNotFoundException(id);
    }
}
