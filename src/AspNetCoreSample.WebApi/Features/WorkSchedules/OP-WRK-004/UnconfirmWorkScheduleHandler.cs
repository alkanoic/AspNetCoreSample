using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// OP-WRK-004 確定解除。状態=下書き、確定日時・確定者をクリアする。
/// 実績がないことの確認から保存までの間に実績が登録されないよう、予定をロックする(INV-WRK-001)。
/// </summary>
public sealed class UnconfirmWorkScheduleHandler
{
    private readonly IValidator<UnconfirmWorkScheduleCommand> _validator;
    private readonly WorkScheduleLoader _loader;
    private readonly WorkScheduleSaver _saver;
    private readonly WorkScheduleLock _lock;
    private readonly TimeProvider _timeProvider;

    public UnconfirmWorkScheduleHandler(
        IValidator<UnconfirmWorkScheduleCommand> validator,
        WorkScheduleLoader loader,
        WorkScheduleSaver saver,
        WorkScheduleLock scheduleLock,
        TimeProvider timeProvider)
    {
        _validator = validator;
        _loader = loader;
        _saver = saver;
        _lock = scheduleLock;
        _timeProvider = timeProvider;
    }

    public async Task HandleAsync(UnconfirmWorkScheduleCommand command, CancellationToken cancellationToken)
    {
        var schedule = await _loader.LoadAsync(command.Id, cancellationToken);
        await using var transaction = await _lock.BeginExclusiveAsync(command.Id, cancellationToken);
        await _validator.ValidateAndThrowAsync(command, cancellationToken);

        schedule.Status = WorkScheduleStatus.Draft;
        schedule.ConfirmedAt = null;
        schedule.ConfirmedBy = null;
        schedule.UpdateAt = _timeProvider.GetLocalNow().DateTime;
        schedule.UpdateUser = command.UserName;

        await _saver.UpdateAsync(schedule, command.RowVersion, newDetails: null, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
