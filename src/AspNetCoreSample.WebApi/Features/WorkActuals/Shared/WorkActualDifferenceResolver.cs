using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.WorkSchedules;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// DT-WRK-101 差異区分の判定。同一従業員・勤務日の確定済みの予定(WORK_SCHEDULE / WORK_SCHEDULE_DETAIL)を
/// 読み取るだけで、予定は更新しない。
/// </summary>
public sealed class WorkActualDifferenceResolver
{
    /// <summary>予定との差を差異とみなさない時間。値は仮のもの(OPEN-WRK-006)。</summary>
    private static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    private readonly SampleContext _db;

    public WorkActualDifferenceResolver(SampleContext db)
    {
        _db = db;
    }

    public async Task<WorkActualDifference> ResolveAsync(
        int employeeId,
        DateOnly workDate,
        IReadOnlyList<WorkActualDetailInput> actualDetails,
        CancellationToken cancellationToken)
    {
        var schedule = await _db.WorkSchedules
            .AsNoTracking()
            .Where(s => s.EmployeeId == employeeId && s.WorkDate == workDate && s.Status == WorkScheduleStatus.Confirmed)
            .Select(s => new
            {
                s.Id,
                Details = s.WorkScheduleDetails.Select(d => new WorkActualDetailInput(d.StartTime, d.EndTime)).ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return schedule is null
            ? new WorkActualDifference(WorkActualDifferenceType.Unscheduled, null)
            : new WorkActualDifference(Classify(actualDetails, schedule.Details), schedule.Id);
    }

    /// <summary>保存済みの実績を、保存済みの明細で判定する。実績は存在していること。</summary>
    public async Task<WorkActualDifference> ResolveSavedAsync(int workActualId, CancellationToken cancellationToken)
    {
        var actual = await _db.WorkActuals
            .AsNoTracking()
            .Where(a => a.Id == workActualId)
            .Select(a => new
            {
                a.EmployeeId,
                a.WorkDate,
                Details = a.WorkActualDetails.Select(d => new WorkActualDetailInput(d.StartTime, d.EndTime)).ToList(),
            })
            .SingleAsync(cancellationToken);

        return await ResolveAsync(actual.EmployeeId, actual.WorkDate, actual.Details, cancellationToken);
    }

    /// <summary>予定がある場合の差異区分(DT-WRK-101 の「確定した予定がある=Y」の行)。どちらの時間帯も、それぞれの中では重ならないこと。</summary>
    public static string Classify(
        IReadOnlyList<WorkActualDetailInput> actual, IReadOnlyList<WorkActualDetailInput> scheduled)
    {
        var workedAsScheduled = Overlap(actual, scheduled);
        if (Total(actual) - workedAsScheduled > Tolerance)
        {
            return WorkActualDifferenceType.Over; // 予定の時間外に働いた分
        }

        return Total(scheduled) - workedAsScheduled > Tolerance
            ? WorkActualDifferenceType.Insufficient
            : WorkActualDifferenceType.None;
    }

    private static TimeSpan Total(IReadOnlyList<WorkActualDetailInput> details) =>
        details.Aggregate(TimeSpan.Zero, (sum, d) => sum + (d.EndTime - d.StartTime));

    /// <summary>予定の時間の中で働いた時間の合計。</summary>
    private static TimeSpan Overlap(
        IReadOnlyList<WorkActualDetailInput> actual, IReadOnlyList<WorkActualDetailInput> scheduled) =>
        actual
            .SelectMany(_ => scheduled, (a, s) => (Start: Later(a.StartTime, s.StartTime), End: Earlier(a.EndTime, s.EndTime)))
            .Where(common => common.Start < common.End)
            .Aggregate(TimeSpan.Zero, (sum, common) => sum + (common.End - common.Start));

    private static TimeOnly Later(TimeOnly x, TimeOnly y) => x > y ? x : y;

    private static TimeOnly Earlier(TimeOnly x, TimeOnly y) => x < y ? x : y;
}

/// <summary>差異区分と、判定に使った確定済みの予定の ID(予定がなければ null)。</summary>
public sealed record WorkActualDifference(string DifferenceType, int? WorkScheduleId);
