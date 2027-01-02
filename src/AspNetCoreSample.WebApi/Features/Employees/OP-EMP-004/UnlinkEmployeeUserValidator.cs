using AspNetCoreSample.DataModel.Models;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// OP-EMP-004 の事前条件(ユーザーと結び付いている従業員だけを解除できる)。
/// </summary>
public sealed class UnlinkEmployeeUserValidator : AbstractValidator<UnlinkEmployeeUserCommand>
{
    public UnlinkEmployeeUserValidator(SampleContext db)
    {
        RuleFor(x => x.Id)
            .MustAsync((id, ct) => db.Employees.AnyAsync(e => e.Id == id && e.LoginUserName != null, ct))
            .WithErrorCode(EmployeeErrors.NotLinked)
            .WithMessage(EmployeeErrors.NotLinkedMessage);
    }
}
