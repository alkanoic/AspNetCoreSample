using AspNetCoreSample.DataModel.Models;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-102 の事前条件(入力中のみ変更可)と明細(WRK-E101 / WRK-E105 / WRK-E103 / WRK-E106)・理由(WRK-E115)に関するルール。
/// 従業員・勤務日は変更不可のため、WRK-E104 / WRK-E107 / WRK-E102 は評価しない。
/// </summary>
public sealed class ChangeWorkActualValidator : AbstractValidator<ChangeWorkActualCommand>
{
    public ChangeWorkActualValidator(SampleContext db)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;
        RuleLevelCascadeMode = CascadeMode.Stop;

        // 事前条件: 状態=入力中 (WRK-E110)
        RuleFor(x => x.Id)
            .MustAsync((id, ct) => db.WorkActuals.AnyAsync(
                a => a.Id == id && a.Status == WorkActualStatus.InProgress, ct))
            .WithErrorCode(WorkActualErrors.AlreadyConfirmedCannotChange)
            .WithMessage(WorkActualErrors.AlreadyConfirmedCannotChangeMessage);

        RuleForEach(x => x.Details).MustStartBeforeEnd();
        RuleForEach(x => x.Details).MustEndByLatest();
        RuleFor(x => x.Details).MustNotOverlap();

        // 前後の日の実績と重なる (WRK-E106)。従業員と勤務日は変更できないため、保存済みの値を使う
        RuleFor(x => x)
            .MustAsync(async (c, ct) =>
            {
                var saved = await db.WorkActuals
                    .Where(x => x.Id == c.Id)
                    .Select(x => new { x.EmployeeId, x.WorkDate })
                    .SingleAsync(ct);
                return !await WorkActualRules.OverlapsAdjacentDaysAsync(db, saved.EmployeeId, saved.WorkDate, c.Details, ct);
            })
            .WithName(nameof(ChangeWorkActualCommand.Details))
            .WithErrorCode(WorkActualErrors.OverlappedAdjacentDay)
            .WithMessage(WorkActualErrors.OverlappedAdjacentDayMessage);
        RuleFor(x => x.Reason)
            .Must(reason => !WorkActualRules.IsReasonTooLong(reason))
            .WithErrorCode(WorkActualErrors.ReasonTooLong)
            .WithMessage(WorkActualErrors.ReasonTooLongMessage);
    }
}
