using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.WorkTimes;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// DT-WRK-001(登録可否)のうち明細に関するルール。OP-WRK-001 / OP-WRK-002 で共有する。
/// </summary>
public static class WorkScheduleRules
{
    /// <summary>「開始&lt;終了」(WRK-E001)。明細ごとに判定する。</summary>
    public static IRuleBuilderOptions<T, WorkScheduleDetailInput> MustStartBeforeEnd<T>(
        this IRuleBuilder<T, WorkScheduleDetailInput> rule) =>
        rule.Must(d => d.StartTime < d.EndTime)
            .WithErrorCode(WorkScheduleErrors.StartMustBeBeforeEnd)
            .WithMessage(WorkScheduleErrors.StartMustBeBeforeEndMessage);

    /// <summary>「終了が 29:00 以前」(WRK-E005)。明細ごとに判定する。</summary>
    public static IRuleBuilderOptions<T, WorkScheduleDetailInput> MustEndByLatest<T>(
        this IRuleBuilder<T, WorkScheduleDetailInput> rule) =>
        rule.Must(d => d.EndTime <= WorkTime.Latest)
            .WithErrorCode(WorkScheduleErrors.EndTooLate)
            .WithMessage(WorkScheduleErrors.EndTooLateMessage);

    /// <summary>「明細重複」(WRK-E003)。終了=開始の隣接は重複とみなさない。</summary>
    public static IRuleBuilderOptions<T, IReadOnlyList<WorkScheduleDetailInput>> MustNotOverlap<T>(
        this IRuleBuilder<T, IReadOnlyList<WorkScheduleDetailInput>> rule) =>
        rule.Must(details => !HasOverlap(details))
            .WithErrorCode(WorkScheduleErrors.OverlappedDetails)
            .WithMessage(WorkScheduleErrors.OverlappedDetailsMessage);

    /// <summary>
    /// 「前後の日の予定と重なる」(WRK-E006)。状態にかかわらず、前の日と次の日の予定の明細と比べる。
    /// 同時に登録・変更された予定とも重ならないよう、<see cref="EmployeeWorkLock"/> でロックしてから呼ぶ(INV-WRK-003)。
    /// </summary>
    public static async Task<bool> OverlapsAdjacentDaysAsync(
        SampleContext db,
        int employeeId,
        DateOnly workDate,
        IReadOnlyList<WorkScheduleDetailInput> details,
        CancellationToken cancellationToken)
    {
        var (firstDay, lastDay) = WorkTimeRange.AdjacentDays(workDate);
        var adjacent = await db.WorkScheduleDetails
            .AsNoTracking()
            .Where(d => d.WorkSchedule.EmployeeId == employeeId
                && d.WorkSchedule.WorkDate >= firstDay
                && d.WorkSchedule.WorkDate <= lastDay
                && d.WorkSchedule.WorkDate != workDate)
            .Select(d => new WorkTimeRange(d.WorkSchedule.WorkDate, d.StartMinutes, d.EndMinutes))
            .ToListAsync(cancellationToken);
        return adjacent.Any(a => details.Any(d => a.Overlaps(workDate, d.StartTime, d.EndTime)));
    }

    public static bool HasOverlap(IReadOnlyList<WorkScheduleDetailInput> details)
    {
        var sorted = details.OrderBy(d => d.StartTime).ToList();
        for (var i = 1; i < sorted.Count; i++)
        {
            if (sorted[i].StartTime < sorted[i - 1].EndTime)
            {
                return true;
            }
        }

        return false;
    }
}
