using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-104 確定解除。状態=入力中、確定日時・確定者をクリアする。明細と理由は残す。
/// 勤務予定 ID を変えないため、予定のロックは要らない(INV-WRK-001)。
/// </summary>
public sealed class UnconfirmWorkActualHandler
{
    private readonly IValidator<UnconfirmWorkActualCommand> _validator;
    private readonly WorkActualLoader _loader;
    private readonly WorkActualSaver _saver;
    private readonly TimeProvider _timeProvider;

    public UnconfirmWorkActualHandler(
        IValidator<UnconfirmWorkActualCommand> validator,
        WorkActualLoader loader,
        WorkActualSaver saver,
        TimeProvider timeProvider)
    {
        _validator = validator;
        _loader = loader;
        _saver = saver;
        _timeProvider = timeProvider;
    }

    public async Task HandleAsync(UnconfirmWorkActualCommand command, CancellationToken cancellationToken)
    {
        var actual = await _loader.LoadAsync(command.Id, cancellationToken);
        await _validator.ValidateAndThrowAsync(command, cancellationToken);

        actual.Status = WorkActualStatus.InProgress;
        actual.ConfirmedAt = null;
        actual.ConfirmedBy = null;
        actual.UpdateAt = _timeProvider.GetLocalNow().DateTime;
        actual.UpdateUser = command.UserName;

        await _saver.UpdateAsync(actual, command.RowVersion, newDetails: null, cancellationToken);
    }
}
