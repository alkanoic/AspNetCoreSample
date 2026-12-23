using AspNetCoreSample.WebApi.Features.WorkSchedules;

using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-103 確定。差異区分を再判定(DT-WRK-101)して、状態=確定、理由、確定日時・確定者を設定する。
/// 登録・変更の後に予定が確定されていることがあるため、保存済みの差異区分は使わない(INV-WRK-002)。
/// </summary>
public sealed class ConfirmWorkActualHandler
{
    private readonly IValidator<ConfirmWorkActualCommand> _validator;
    private readonly WorkActualLoader _loader;
    private readonly WorkActualDifferenceResolver _resolver;
    private readonly WorkActualSaver _saver;
    private readonly WorkScheduleLock _lock;
    private readonly TimeProvider _timeProvider;

    public ConfirmWorkActualHandler(
        IValidator<ConfirmWorkActualCommand> validator,
        WorkActualLoader loader,
        WorkActualDifferenceResolver resolver,
        WorkActualSaver saver,
        WorkScheduleLock scheduleLock,
        TimeProvider timeProvider)
    {
        _validator = validator;
        _loader = loader;
        _resolver = resolver;
        _saver = saver;
        _lock = scheduleLock;
        _timeProvider = timeProvider;
    }

    public async Task HandleAsync(ConfirmWorkActualCommand command, CancellationToken cancellationToken)
    {
        var actual = await _loader.LoadAsync(command.Id, cancellationToken);
        await using var transaction = await _lock.BeginSharedAsync(actual.EmployeeId, actual.WorkDate, cancellationToken);
        await _validator.ValidateAndThrowAsync(command, cancellationToken);

        var difference = await _resolver.ResolveSavedAsync(command.Id, cancellationToken);
        var now = _timeProvider.GetLocalNow().DateTime;
        actual.Status = WorkActualStatus.Confirmed;
        actual.DifferenceType = difference.DifferenceType;
        actual.WorkScheduleId = difference.WorkScheduleId;
        actual.Reason = string.IsNullOrWhiteSpace(command.Reason) ? null : command.Reason.Trim();
        actual.ConfirmedAt = now;
        actual.ConfirmedBy = command.UserName;
        actual.UpdateAt = now;
        actual.UpdateUser = command.UserName;

        await _saver.UpdateAsync(actual, command.RowVersion, newDetails: null, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
