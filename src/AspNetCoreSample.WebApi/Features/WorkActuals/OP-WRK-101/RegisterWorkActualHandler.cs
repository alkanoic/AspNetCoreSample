using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;
using AspNetCoreSample.WebApi.Features.WorkSchedules;
using AspNetCoreSample.WebApi.Features.WorkTimes;

using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-101 登録。WORK_ACTUAL / WORK_ACTUAL_DETAIL を INSERT し、採番した Id を返す。
/// 差異区分は DT-WRK-101 で判定する。
/// </summary>
public sealed class RegisterWorkActualHandler
{
    private readonly EmployeeScopeGuard _scopeGuard;
    private readonly IValidator<RegisterWorkActualCommand> _validator;
    private readonly WorkActualDifferenceResolver _resolver;
    private readonly WorkActualSaver _saver;
    private readonly WorkScheduleLock _lock;
    private readonly EmployeeWorkLock _employeeLock;
    private readonly TimeProvider _timeProvider;

    public RegisterWorkActualHandler(
        EmployeeScopeGuard scopeGuard,
        IValidator<RegisterWorkActualCommand> validator,
        WorkActualDifferenceResolver resolver,
        WorkActualSaver saver,
        WorkScheduleLock scheduleLock,
        EmployeeWorkLock employeeLock,
        TimeProvider timeProvider)
    {
        _scopeGuard = scopeGuard;
        _validator = validator;
        _resolver = resolver;
        _saver = saver;
        _lock = scheduleLock;
        _employeeLock = employeeLock;
        _timeProvider = timeProvider;
    }

    public async Task<int> HandleAsync(RegisterWorkActualCommand command, CancellationToken cancellationToken)
    {
        await _scopeGuard.EnsureAsync(command.Scope, command.EmployeeId, cancellationToken);

        // 前後の日との重なりを確認してから保存するまでの間に、ほかの日が登録・変更されないようにする(INV-WRK-004)
        await using var transaction = await _employeeLock.BeginAsync(command.EmployeeId, cancellationToken);
        await _validator.ValidateAndThrowAsync(command, cancellationToken);

        await _lock.AcquireSharedAsync(command.EmployeeId, command.WorkDate, cancellationToken);
        var difference = await _resolver.ResolveAsync(command.EmployeeId, command.WorkDate, command.Details, cancellationToken);
        var now = _timeProvider.GetLocalNow().DateTime;
        var actual = new WorkActual
        {
            EmployeeId = command.EmployeeId,
            WorkDate = command.WorkDate,
            WorkScheduleId = difference.WorkScheduleId,
            Status = WorkActualStatus.InProgress,
            DifferenceType = difference.DifferenceType,
            RowVersion = 1,
            CreateAt = now,
            CreateUser = command.UserName,
            UpdateAt = now,
            UpdateUser = command.UserName,
            WorkActualDetails = command.Details.Select(d => new WorkActualDetail
            {
                StartMinutes = d.StartTime.Minutes,
                EndMinutes = d.EndTime.Minutes,
                CreateAt = now,
                CreateUser = command.UserName,
                UpdateAt = now,
                UpdateUser = command.UserName,
            }).ToList(),
        };

        var id = await _saver.InsertAsync(actual, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return id;
    }
}
