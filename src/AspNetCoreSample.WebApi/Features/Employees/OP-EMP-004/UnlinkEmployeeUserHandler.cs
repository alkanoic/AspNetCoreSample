using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// OP-EMP-004 結び付けの解除。ログインユーザー名をクリアする。
/// </summary>
public sealed class UnlinkEmployeeUserHandler
{
    private readonly IValidator<UnlinkEmployeeUserCommand> _validator;
    private readonly EmployeeLoader _loader;
    private readonly EmployeeSaver _saver;
    private readonly TimeProvider _timeProvider;

    public UnlinkEmployeeUserHandler(
        IValidator<UnlinkEmployeeUserCommand> validator, EmployeeLoader loader, EmployeeSaver saver, TimeProvider timeProvider)
    {
        _validator = validator;
        _loader = loader;
        _saver = saver;
        _timeProvider = timeProvider;
    }

    public async Task HandleAsync(UnlinkEmployeeUserCommand command, CancellationToken cancellationToken)
    {
        var employee = await _loader.LoadAsync(command.Id, cancellationToken);
        await _validator.ValidateAndThrowAsync(command, cancellationToken);

        employee.LoginUserName = null;
        employee.UpdateAt = _timeProvider.GetLocalNow().DateTime;
        employee.UpdateUser = command.UserName;

        await _saver.UpdateAsync(employee, command.RowVersion, cancellationToken);
    }
}
