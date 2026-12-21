using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-103 確定。状態=確定、理由、確定日時・確定者を設定する。
/// </summary>
public sealed class ConfirmWorkActualHandler
{
    private readonly IValidator<ConfirmWorkActualCommand> _validator;
    private readonly WorkActualLoader _loader;
    private readonly WorkActualSaver _saver;
    private readonly TimeProvider _timeProvider;

    public ConfirmWorkActualHandler(
        IValidator<ConfirmWorkActualCommand> validator,
        WorkActualLoader loader,
        WorkActualSaver saver,
        TimeProvider timeProvider)
    {
        _validator = validator;
        _loader = loader;
        _saver = saver;
        _timeProvider = timeProvider;
    }

    public async Task HandleAsync(ConfirmWorkActualCommand command, CancellationToken cancellationToken)
    {
        var actual = await _loader.LoadAsync(command.Id, cancellationToken);
        await _validator.ValidateAndThrowAsync(command, cancellationToken);

        var now = _timeProvider.GetLocalNow().DateTime;
        actual.Status = WorkActualStatus.Confirmed;
        actual.Reason = string.IsNullOrWhiteSpace(command.Reason) ? null : command.Reason.Trim();
        actual.ConfirmedAt = now;
        actual.ConfirmedBy = command.UserName;
        actual.UpdateAt = now;
        actual.UpdateUser = command.UserName;

        await _saver.UpdateAsync(actual, command.RowVersion, newDetails: null, cancellationToken);
    }
}
