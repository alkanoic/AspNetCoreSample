using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// OP-WRK-003 確定。状態=確定、確定日時・確定者を設定する。
/// </summary>
public sealed class ConfirmWorkScheduleHandler
{
    private readonly IValidator<ConfirmWorkScheduleCommand> _validator;
    private readonly WorkScheduleLoader _loader;
    private readonly WorkScheduleSaver _saver;
    private readonly TimeProvider _timeProvider;

    public ConfirmWorkScheduleHandler(
        IValidator<ConfirmWorkScheduleCommand> validator,
        WorkScheduleLoader loader,
        WorkScheduleSaver saver,
        TimeProvider timeProvider)
    {
        _validator = validator;
        _loader = loader;
        _saver = saver;
        _timeProvider = timeProvider;
    }

    public async Task HandleAsync(ConfirmWorkScheduleCommand command, CancellationToken cancellationToken)
    {
        var schedule = await _loader.LoadAsync(command.Id, cancellationToken);
        await _validator.ValidateAndThrowAsync(command, cancellationToken);

        var now = _timeProvider.GetLocalNow().DateTime;
        schedule.Status = WorkScheduleStatus.Confirmed;
        schedule.ConfirmedAt = now;
        schedule.ConfirmedBy = command.UserName;
        schedule.UpdateAt = now;
        schedule.UpdateUser = command.UserName;

        await _saver.UpdateAsync(schedule, command.RowVersion, newDetails: null, cancellationToken);
    }
}
