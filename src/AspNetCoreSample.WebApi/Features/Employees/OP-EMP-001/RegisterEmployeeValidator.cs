using AspNetCoreSample.DataModel.Models;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// DT-EMP-001 登録可否。ルールの記述順が検証の優先順(E001 → E002 → E003)。
/// 一意制約違反による E003 は Saver 側でも変換する(同時登録の競合対策)。
/// </summary>
public sealed class RegisterEmployeeValidator : AbstractValidator<RegisterEmployeeCommand>
{
    public RegisterEmployeeValidator(SampleContext db)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.EmployeeNumber).MustBeEmployeeNumber();
        RuleFor(x => x.EmployeeName).MustBeEmployeeName();

        // 同じ従業員番号の従業員がいる (EMP-E003)
        RuleFor(x => x.EmployeeNumber)
            .MustAsync(async (number, ct) => !await db.Employees.AnyAsync(e => e.EmployeeNumber == number, ct))
            .WithErrorCode(EmployeeErrors.DuplicatedNumber)
            .WithMessage(EmployeeErrors.DuplicatedNumberMessage);
    }
}
