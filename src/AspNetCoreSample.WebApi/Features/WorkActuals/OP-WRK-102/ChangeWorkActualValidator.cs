using AspNetCoreSample.DataModel.Models;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-102 の事前条件(入力中のみ変更可)と明細(WRK-E101 / WRK-E103)・理由(WRK-E115)に関するルール。
/// 従業員・勤務日は変更不可のため、WRK-E104 / WRK-E102 は評価しない。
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
        RuleFor(x => x.Details).MustNotOverlap();
        RuleFor(x => x.Reason)
            .Must(reason => !WorkActualRules.IsReasonTooLong(reason))
            .WithErrorCode(WorkActualErrors.ReasonTooLong)
            .WithMessage(WorkActualErrors.ReasonTooLongMessage);
    }
}
