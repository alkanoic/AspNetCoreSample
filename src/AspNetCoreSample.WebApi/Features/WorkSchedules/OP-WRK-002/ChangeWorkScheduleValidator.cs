using AspNetCoreSample.DataModel.Models;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// OP-WRK-002 の事前条件(下書きのみ変更可)と DT-WRK-001 のうち明細に関するルール。
/// 従業員・勤務日は変更不可のため、DT-WRK-001 の WRK-E004 / WRK-E002 は評価しない。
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
        RuleFor(x => x.Details).MustNotOverlap();
    }
}
