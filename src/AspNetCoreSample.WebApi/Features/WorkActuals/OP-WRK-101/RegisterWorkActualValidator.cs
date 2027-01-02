using AspNetCoreSample.DataModel.Models;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-101 の検証。ルールの記述順が検証の優先順(E101 → E105 → E104 → E107 → E102 → E103 → E106)。
/// 一意制約違反による E102 は Saver 側でも変換する(同時登録の競合対策)。
/// </summary>
public sealed class RegisterWorkActualValidator : AbstractValidator<RegisterWorkActualCommand>
{
    public RegisterWorkActualValidator(SampleContext db)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;
        RuleLevelCascadeMode = CascadeMode.Stop;

        // 開始<終了 (WRK-E101)
        RuleForEach(x => x.Details).MustStartBeforeEnd();

        // 終了が 29:00 以前 (WRK-E105)
        RuleForEach(x => x.Details).MustEndByLatest();

        // 従業員存在 (WRK-E104)
        RuleFor(x => x.EmployeeId)
            .MustAsync((id, ct) => db.Employees.AnyAsync(e => e.Id == id, ct))
            .WithErrorCode(WorkActualErrors.EmployeeNotFound)
            .WithMessage(WorkActualErrors.EmployeeNotFoundMessage);

        // 退職日より後の勤務日 (WRK-E107)
        RuleFor(x => x)
            .MustAsync((c, ct) => db.Employees.AnyAsync(
                e => e.Id == c.EmployeeId && (e.RetirementDate == null || e.RetirementDate >= c.WorkDate), ct))
            .WithName(nameof(RegisterWorkActualCommand.WorkDate))
            .WithErrorCode(WorkActualErrors.AfterRetirement)
            .WithMessage(WorkActualErrors.AfterRetirementMessage);

        // 同一日の実績あり (WRK-E102)
        RuleFor(x => x)
            .MustAsync((c, ct) => db.WorkActuals.AllAsync(
                a => a.EmployeeId != c.EmployeeId || a.WorkDate != c.WorkDate, ct))
            .WithName(nameof(RegisterWorkActualCommand.WorkDate))
            .WithErrorCode(WorkActualErrors.DuplicatedActual)
            .WithMessage(WorkActualErrors.DuplicatedActualMessage);

        // 明細重複 (WRK-E103)
        RuleFor(x => x.Details).MustNotOverlap();

        // 前後の日の実績と重なる (WRK-E106)
        RuleFor(x => x)
            .MustAsync(async (c, ct) => !await WorkActualRules.OverlapsAdjacentDaysAsync(db, c.EmployeeId, c.WorkDate, c.Details, ct))
            .WithName(nameof(RegisterWorkActualCommand.Details))
            .WithErrorCode(WorkActualErrors.OverlappedAdjacentDay)
            .WithMessage(WorkActualErrors.OverlappedAdjacentDayMessage);
    }
}
