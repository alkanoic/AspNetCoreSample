using AspNetCoreSample.DataModel.Models;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// OP-WRK-002 の事前条件(下書きのみ変更可)と DT-WRK-001 のうち明細に関するルール。
/// 従業員・勤務日は変更不可のため、DT-WRK-001 の WRK-E004 / WRK-E007 / WRK-E002 は評価しない。
/// </summary>
public sealed class ChangeWorkScheduleValidator : AbstractValidator<ChangeWorkScheduleCommand>
{
    public ChangeWorkScheduleValidator(SampleContext db)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;
        RuleLevelCascadeMode = CascadeMode.Stop;

        // 事前条件: 状態=下書き (WRK-E010)
        RuleFor(x => x.Id)
            .MustAsync((id, ct) => db.WorkSchedules.AnyAsync(
                s => s.Id == id && s.Status == WorkScheduleStatus.Draft, ct))
            .WithErrorCode(WorkScheduleErrors.AlreadyConfirmedCannotChange)
            .WithMessage(WorkScheduleErrors.AlreadyConfirmedCannotChangeMessage);

        RuleForEach(x => x.Details).MustStartBeforeEnd();
        RuleForEach(x => x.Details).MustEndByLatest();
        RuleFor(x => x.Details).MustNotOverlap();

        // 前後の日の予定と重なる (WRK-E006)。従業員と勤務日は変更できないため、保存済みの値を使う
        RuleFor(x => x)
            .MustAsync(async (c, ct) =>
            {
                var saved = await db.WorkSchedules
                    .Where(x => x.Id == c.Id)
                    .Select(x => new { x.EmployeeId, x.WorkDate })
                    .SingleAsync(ct);
                return !await WorkScheduleRules.OverlapsAdjacentDaysAsync(db, saved.EmployeeId, saved.WorkDate, c.Details, ct);
            })
            .WithName(nameof(ChangeWorkScheduleCommand.Details))
            .WithErrorCode(WorkScheduleErrors.OverlappedAdjacentDay)
            .WithMessage(WorkScheduleErrors.OverlappedAdjacentDayMessage);
    }
}
