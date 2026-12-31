using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;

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
    private readonly TimeProvider _timeProvider;

    public ChangeWorkScheduleHandler(
        EmployeeScopeGuard scopeGuard,
        IValidator<ChangeWorkScheduleCommand> validator,
        WorkScheduleLoader loader,
        WorkScheduleSaver saver,
        TimeProvider timeProvider)
    {
        _scopeGuard = scopeGuard;
        _validator = validator;
        _loader = loader;
        _saver = saver;
        _timeProvider = timeProvider;
    }

    public async Task HandleAsync(ChangeWorkScheduleCommand command, CancellationToken cancellationToken)
    {
        var schedule = await _loader.LoadAsync(command.Id, cancellationToken);
        await _scopeGuard.EnsureAsync(command.Scope, schedule.EmployeeId, cancellationToken);
        await _validator.ValidateAndThrowAsync(command, cancellationToken);

        var now = _timeProvider.GetLocalNow().DateTime;
        schedule.UpdateAt = now;
        schedule.UpdateUser = command.UserName;
        var newDetails = command.Details.Select(d => new WorkScheduleDetail
        {
            WorkScheduleId = schedule.Id,
            StartTime = d.StartTime,
            EndTime = d.EndTime,
            CreateAt = now,
            CreateUser = command.UserName,
            UpdateAt = now,
            UpdateUser = command.UserName,
        }).ToList();

        await _saver.UpdateAsync(schedule, command.RowVersion, newDetails, cancellationToken);
    }
}
