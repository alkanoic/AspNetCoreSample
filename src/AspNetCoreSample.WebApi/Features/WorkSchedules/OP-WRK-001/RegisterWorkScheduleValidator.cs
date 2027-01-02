using AspNetCoreSample.DataModel.Models;

using FluentValidation;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// DT-WRK-001 登録可否。ルールの記述順が DT の行の優先順(E001 → E005 → E004 → E007 → E002 → E003 → E006)。
/// 一意制約違反による E002 は Saver 側でも変換する(同時登録の競合対策)。
/// </summary>
public sealed class RegisterWorkScheduleValidator : AbstractValidator<RegisterWorkScheduleCommand>
{
    public RegisterWorkScheduleValidator(SampleContext db)
    {
        ClassLevelCascadeMode = CascadeMode.Stop;
        RuleLevelCascadeMode = CascadeMode.Stop;

        // 開始<終了 (WRK-E001)
        RuleForEach(x => x.Details).MustStartBeforeEnd();

        // 終了が 29:00 以前 (WRK-E005)
        RuleForEach(x => x.Details).MustEndByLatest();

        // 従業員存在 (WRK-E004)
        RuleFor(x => x.EmployeeId)
            .MustAsync((id, ct) => db.Employees.AnyAsync(e => e.Id == id, ct))
            .WithErrorCode(WorkScheduleErrors.EmployeeNotFound)
            .WithMessage(WorkScheduleErrors.EmployeeNotFoundMessage);

        // 退職日より後の勤務日 (WRK-E007)
        RuleFor(x => x)
            .MustAsync((c, ct) => db.Employees.AnyAsync(
                e => e.Id == c.EmployeeId && (e.RetirementDate == null || e.RetirementDate >= c.WorkDate), ct))
            .WithName(nameof(RegisterWorkScheduleCommand.WorkDate))
            .WithErrorCode(WorkScheduleErrors.AfterRetirement)
            .WithMessage(WorkScheduleErrors.AfterRetirementMessage);

        // 同一日の予定あり (WRK-E002)
        RuleFor(x => x)
            .MustAsync((c, ct) => db.WorkSchedules.AllAsync(
                s => s.EmployeeId != c.EmployeeId || s.WorkDate != c.WorkDate, ct))
            .WithName(nameof(RegisterWorkScheduleCommand.WorkDate))
            .WithErrorCode(WorkScheduleErrors.DuplicatedSchedule)
            .WithMessage(WorkScheduleErrors.DuplicatedScheduleMessage);

        // 明細重複 (WRK-E003)
        RuleFor(x => x.Details).MustNotOverlap();

        // 前後の日の予定と重なる (WRK-E006)
        RuleFor(x => x)
            .MustAsync(async (c, ct) => !await WorkScheduleRules.OverlapsAdjacentDaysAsync(db, c.EmployeeId, c.WorkDate, c.Details, ct))
            .WithName(nameof(RegisterWorkScheduleCommand.Details))
            .WithErrorCode(WorkScheduleErrors.OverlappedAdjacentDay)
            .WithMessage(WorkScheduleErrors.OverlappedAdjacentDayMessage);
    }
}
