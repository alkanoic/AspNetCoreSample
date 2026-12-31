using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;
using AspNetCoreSample.WebApi.Features.WorkSchedules;

using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-102 変更。明細を全置換して理由を保存し、差異区分を再判定(DT-WRK-101)して、ROW_VERSION を進める。不一致は WRK-E111。
/// </summary>
public sealed class ChangeWorkActualHandler
{
    private readonly EmployeeScopeGuard _scopeGuard;
    private readonly IValidator<ChangeWorkActualCommand> _validator;
    private readonly WorkActualLoader _loader;
    private readonly WorkActualDifferenceResolver _resolver;
    private readonly WorkActualSaver _saver;
    private readonly WorkScheduleLock _lock;
    private readonly TimeProvider _timeProvider;

    public ChangeWorkActualHandler(
        EmployeeScopeGuard scopeGuard,
        IValidator<ChangeWorkActualCommand> validator,
        WorkActualLoader loader,
        WorkActualDifferenceResolver resolver,
        WorkActualSaver saver,
        WorkScheduleLock scheduleLock,
        TimeProvider timeProvider)
    {
        _scopeGuard = scopeGuard;
        _validator = validator;
        _loader = loader;
        _resolver = resolver;
        _saver = saver;
        _lock = scheduleLock;
        _timeProvider = timeProvider;
    }

    public async Task HandleAsync(ChangeWorkActualCommand command, CancellationToken cancellationToken)
    {
        var actual = await _loader.LoadAsync(command.Id, cancellationToken);
        await _scopeGuard.EnsureAsync(command.Scope, actual.EmployeeId, cancellationToken);
        await _validator.ValidateAndThrowAsync(command, cancellationToken);

        await using var transaction = await _lock.BeginSharedAsync(actual.EmployeeId, actual.WorkDate, cancellationToken);
        var difference = await _resolver.ResolveAsync(actual.EmployeeId, actual.WorkDate, command.Details, cancellationToken);
        var now = _timeProvider.GetLocalNow().DateTime;
        actual.DifferenceType = difference.DifferenceType;
        actual.WorkScheduleId = difference.WorkScheduleId;
        actual.Reason = WorkActualRules.NormalizeReason(command.Reason);
        actual.UpdateAt = now;
        actual.UpdateUser = command.UserName;
        var newDetails = command.Details.Select(d => new WorkActualDetail
        {
            WorkActualId = actual.Id,
            StartTime = d.StartTime,
            EndTime = d.EndTime,
            CreateAt = now,
            CreateUser = command.UserName,
            UpdateAt = now,
            UpdateUser = command.UserName,
        }).ToList();

        await _saver.UpdateAsync(actual, command.RowVersion, newDetails, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
