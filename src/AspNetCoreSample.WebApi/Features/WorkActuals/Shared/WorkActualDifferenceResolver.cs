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

    /// <summary>予定がある場合の差異区分(DT-WRK-101 の「予定あり=Y」の行)。</summary>
    public static string Classify(
        IReadOnlyList<WorkActualDetailInput> actual, IReadOnlyList<WorkActualDetailInput> scheduled)
    {
        var actualTotal = Total(actual);
        var scheduledTotal = Total(scheduled);
        if (actualTotal > scheduledTotal)
        {
            return WorkActualDifferenceType.Over;
        }

        if (actualTotal < scheduledTotal)
        {
            return WorkActualDifferenceType.Insufficient;
        }

        return Normalize(actual).SequenceEqual(Normalize(scheduled))
            ? WorkActualDifferenceType.None
            : WorkActualDifferenceType.TimeSlotShift;
    }

    private static TimeSpan Total(IReadOnlyList<WorkActualDetailInput> details) =>
        details.Aggregate(TimeSpan.Zero, (sum, d) => sum + (d.EndTime - d.StartTime));

    private static IEnumerable<WorkActualDetailInput> Normalize(IReadOnlyList<WorkActualDetailInput> details) =>
        details.OrderBy(d => d.StartTime).ThenBy(d => d.EndTime);
}

/// <summary>差異区分と、判定に使った確定済みの予定の ID(予定がなければ null)。</summary>
public sealed record WorkActualDifference(string DifferenceType, int? WorkScheduleId);
