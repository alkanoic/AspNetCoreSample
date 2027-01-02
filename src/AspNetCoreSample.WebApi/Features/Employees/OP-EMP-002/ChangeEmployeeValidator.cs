using AspNetCoreSample.DataModel.Models;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// OP-EMP-002 の検証。DT-EMP-001 と同じ順に評価する。同じ従業員番号の確認では、変更する従業員自身を除く。
/// </summary>
public sealed class ChangeEmployeeValidator : AbstractValidator<ChangeEmployeeCommand>
{
    public ChangeEmployeeValidator(SampleContext db)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;

        RuleFor(x => x.EmployeeNumber).MustBeEmployeeNumber();
        RuleFor(x => x.EmployeeName).MustBeEmployeeName();

        // 同じ従業員番号の従業員がいる (EMP-E003)
        RuleFor(x => x.EmployeeNumber)
            .MustAsync(async (command, number, ct) =>
                !await db.Employees.AnyAsync(e => e.Id != command.Id && e.EmployeeNumber == number, ct))
            .WithErrorCode(EmployeeErrors.DuplicatedNumber)
            .WithMessage(EmployeeErrors.DuplicatedNumberMessage);
    }
}
