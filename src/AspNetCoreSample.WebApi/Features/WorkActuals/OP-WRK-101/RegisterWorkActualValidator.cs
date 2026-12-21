using AspNetCoreSample.DataModel.Models;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-101 の検証。ルールの記述順が検証の優先順(E101 → E104 → E102 → E103)。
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

        // 従業員存在 (WRK-E104)
        RuleFor(x => x.EmployeeId)
            .MustAsync((id, ct) => db.Employees.AnyAsync(e => e.Id == id, ct))
            .WithErrorCode(WorkActualErrors.EmployeeNotFound)
            .WithMessage(WorkActualErrors.EmployeeNotFoundMessage);

        // 同一日の実績あり (WRK-E102)
        RuleFor(x => x)
            .MustAsync((c, ct) => db.WorkActuals.AllAsync(
                a => a.EmployeeId != c.EmployeeId || a.WorkDate != c.WorkDate, ct))
            .WithName(nameof(RegisterWorkActualCommand.WorkDate))
            .WithErrorCode(WorkActualErrors.DuplicatedActual)
            .WithMessage(WorkActualErrors.DuplicatedActualMessage);

        // 明細重複 (WRK-E103)
        RuleFor(x => x.Details).MustNotOverlap();
    }
}
