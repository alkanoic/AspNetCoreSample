using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.WorkTimes;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// 明細(OP-WRK-101 / OP-WRK-102)と理由(OP-WRK-102 / OP-WRK-103)に関する、操作で共有するルール。
/// </summary>
public static class WorkActualRules
{
    private const int MaxReasonLength = 200;

    /// <summary>保存する理由。前後の空白を除き、空なら null にする。</summary>
    public static string? NormalizeReason(string? reason) => string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

    /// <summary>「理由の文字数」(WRK-E115)。保存する内容の文字数を、DB の varchar と同じく、絵文字も 1 文字と数える。</summary>
    public static bool IsReasonTooLong(string? reason) => NormalizeReason(reason)?.EnumerateRunes().Count() > MaxReasonLength;

    /// <summary>「開始&lt;終了」(WRK-E101)。明細ごとに判定する。</summary>
    public static IRuleBuilderOptions<T, WorkActualDetailInput> MustStartBeforeEnd<T>(
        this IRuleBuilder<T, WorkActualDetailInput> rule) =>
        rule.Must(d => d.StartTime < d.EndTime)
            .WithErrorCode(WorkActualErrors.StartMustBeBeforeEnd)
            .WithMessage(WorkActualErrors.StartMustBeBeforeEndMessage);

    /// <summary>「終了が 29:00 以前」(WRK-E105)。明細ごとに判定する。</summary>
    public static IRuleBuilderOptions<T, WorkActualDetailInput> MustEndByLatest<T>(
        this IRuleBuilder<T, WorkActualDetailInput> rule) =>
        rule.Must(d => d.EndTime <= WorkTime.Latest)
            .WithErrorCode(WorkActualErrors.EndTooLate)
            .WithMessage(WorkActualErrors.EndTooLateMessage);

    /// <summary>「明細重複」(WRK-E103)。終了=開始の隣接は重複とみなさない。</summary>
    public static IRuleBuilderOptions<T, IReadOnlyList<WorkActualDetailInput>> MustNotOverlap<T>(
        this IRuleBuilder<T, IReadOnlyList<WorkActualDetailInput>> rule) =>
        rule.Must(details => !HasOverlap(details))
            .WithErrorCode(WorkActualErrors.OverlappedDetails)
            .WithMessage(WorkActualErrors.OverlappedDetailsMessage);

    /// <summary>
    /// 「前後の日の実績と重なる」(WRK-E106)。状態にかかわらず、前の日と次の日の実績の明細と比べる。
    /// 同時に登録・変更された実績とも重ならないよう、<see cref="EmployeeWorkLock"/> でロックしてから呼ぶ(INV-WRK-004)。
    /// </summary>
    public static async Task<bool> OverlapsAdjacentDaysAsync(
        SampleContext db,
        int employeeId,
        DateOnly workDate,
        IReadOnlyList<WorkActualDetailInput> details,
        CancellationToken cancellationToken)
    {
        var (firstDay, lastDay) = WorkTimeRange.AdjacentDays(workDate);
        var adjacent = await db.WorkActualDetails
            .AsNoTracking()
            .Where(d => d.WorkActual.EmployeeId == employeeId
                && d.WorkActual.WorkDate >= firstDay
                && d.WorkActual.WorkDate <= lastDay
                && d.WorkActual.WorkDate != workDate)
            .Select(d => new WorkTimeRange(d.WorkActual.WorkDate, d.StartMinutes, d.EndMinutes))
            .ToListAsync(cancellationToken);
        return adjacent.Any(a => details.Any(d => a.Overlaps(workDate, d.StartTime, d.EndTime)));
    }

    public static bool HasOverlap(IReadOnlyList<WorkActualDetailInput> details)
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
