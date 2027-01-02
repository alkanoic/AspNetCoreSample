using AspNetCoreSample.DataModel.Models;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// DT-EMP-002 結び付け可否。ルールの記述順が検証の優先順(E011 → E012)。
/// Handler が、ユーザー名を保存されている表記に置き換えてから呼ぶ。ユーザーがいないときは空文字にする。
/// 一意制約違反による E012 は Saver 側でも変換する(同時の結び付けの競合対策)。
/// </summary>
public sealed class LinkEmployeeUserValidator : AbstractValidator<LinkEmployeeUserCommand>
{
    public LinkEmployeeUserValidator(SampleContext db)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;

        // ユーザーが存在する (EMP-E011)
        RuleFor(x => x.LoginUserName)
            .NotEmpty()
            .WithErrorCode(EmployeeErrors.UserNotFound)
            .WithMessage(EmployeeErrors.UserNotFoundMessage);

        // 別の従業員と結び付いている (EMP-E012)
        RuleFor(x => x.LoginUserName)
            .MustAsync(async (command, name, ct) =>
                !await db.Employees.AnyAsync(e => e.Id != command.Id && e.LoginUserName == name, ct))
            .WithErrorCode(EmployeeErrors.UserLinkedToAnother)
            .WithMessage(EmployeeErrors.UserLinkedToAnotherMessage);
    }
}
