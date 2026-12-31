using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;

using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// OP-WRK-001 登録。WORK_SCHEDULE / WORK_SCHEDULE_DETAIL を INSERT し、採番した Id を返す。
/// </summary>
public sealed class RegisterWorkScheduleHandler
{
    private readonly EmployeeScopeGuard _scopeGuard;
    private readonly IValidator<RegisterWorkScheduleCommand> _validator;
    private readonly WorkScheduleSaver _saver;
    private readonly TimeProvider _timeProvider;

    public RegisterWorkScheduleHandler(
        EmployeeScopeGuard scopeGuard,
        IValidator<RegisterWorkScheduleCommand> validator,
        WorkScheduleSaver saver,
        TimeProvider timeProvider)
    {
        _scopeGuard = scopeGuard;
        _validator = validator;
        _saver = saver;
        _timeProvider = timeProvider;
    }

    public async Task<int> HandleAsync(RegisterWorkScheduleCommand command, CancellationToken cancellationToken)
    {
        await _scopeGuard.EnsureAsync(command.Scope, command.EmployeeId, cancellationToken);
        await _validator.ValidateAndThrowAsync(command, cancellationToken);

        var now = _timeProvider.GetLocalNow().DateTime;
        var schedule = new WorkSchedule
        {
            EmployeeId = command.EmployeeId,
            WorkDate = command.WorkDate,
            Status = WorkScheduleStatus.Draft,
            RowVersion = 1,
            CreateAt = now,
            CreateUser = command.UserName,
            UpdateAt = now,
            UpdateUser = command.UserName,
            WorkScheduleDetails = command.Details.Select(d => new WorkScheduleDetail
            {
                StartTime = d.StartTime,
                EndTime = d.EndTime,
                CreateAt = now,
                CreateUser = command.UserName,
                UpdateAt = now,
                UpdateUser = command.UserName,
            }).ToList(),
        };

        return await _saver.InsertAsync(schedule, cancellationToken);
    }
}
