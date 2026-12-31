using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;
using AspNetCoreSample.WebApi.Features.WorkTimes;

using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// OP-WRK-002 変更。明細を全置換し、ROW_VERSION を進める。不一致は WRK-E011。
/// </summary>
public sealed class ChangeWorkScheduleHandler
{
    private readonly EmployeeScopeGuard _scopeGuard;
    private readonly IValidator<ChangeWorkScheduleCommand> _validator;
    private readonly WorkScheduleLoader _loader;
    private readonly WorkScheduleSaver _saver;
    private readonly EmployeeWorkLock _employeeLock;
    private readonly TimeProvider _timeProvider;

    public ChangeWorkScheduleHandler(
        EmployeeScopeGuard scopeGuard,
        IValidator<ChangeWorkScheduleCommand> validator,
        WorkScheduleLoader loader,
        WorkScheduleSaver saver,
        EmployeeWorkLock employeeLock,
        TimeProvider timeProvider)
    {
        _scopeGuard = scopeGuard;
        _validator = validator;
        _loader = loader;
        _saver = saver;
        _employeeLock = employeeLock;
        _timeProvider = timeProvider;
    }

    public async Task HandleAsync(ChangeWorkScheduleCommand command, CancellationToken cancellationToken)
    {
        var schedule = await _loader.LoadAsync(command.Id, cancellationToken);
        await _scopeGuard.EnsureAsync(command.Scope, schedule.EmployeeId, cancellationToken);

        // 前後の日との重なりを確認してから保存するまでの間に、ほかの日が登録・変更されないようにする(INV-WRK-003)
        await using var transaction = await _employeeLock.BeginAsync(schedule.EmployeeId, cancellationToken);
        await _validator.ValidateAndThrowAsync(command, cancellationToken);

        var now = _timeProvider.GetLocalNow().DateTime;
        schedule.UpdateAt = now;
        schedule.UpdateUser = command.UserName;
        var newDetails = command.Details.Select(d => new WorkScheduleDetail
        {
            WorkScheduleId = schedule.Id,
            StartMinutes = d.StartTime.Minutes,
            EndMinutes = d.EndTime.Minutes,
            CreateAt = now,
            CreateUser = command.UserName,
            UpdateAt = now,
            UpdateUser = command.UserName,
        }).ToList();

        await _saver.UpdateAsync(schedule, command.RowVersion, newDetails, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
