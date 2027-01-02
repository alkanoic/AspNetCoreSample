using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// OP-EMP-003 ユーザーの結び付け。ユーザーの存在を確かめ、保存されている表記のユーザー名を設定する。
/// </summary>
public sealed class LinkEmployeeUserHandler
{
    private readonly IUserDirectory _users;
    private readonly IValidator<LinkEmployeeUserCommand> _validator;
    private readonly EmployeeLoader _loader;
    private readonly EmployeeSaver _saver;
    private readonly TimeProvider _timeProvider;

    public LinkEmployeeUserHandler(
        IUserDirectory users,
        IValidator<LinkEmployeeUserCommand> validator,
        EmployeeLoader loader,
        EmployeeSaver saver,
        TimeProvider timeProvider)
    {
        _users = users;
        _validator = validator;
        _loader = loader;
        _saver = saver;
        _timeProvider = timeProvider;
    }

    public async Task HandleAsync(LinkEmployeeUserCommand command, CancellationToken cancellationToken)
    {
        var employee = await _loader.LoadAsync(command.Id, cancellationToken);
        var found = string.IsNullOrWhiteSpace(command.LoginUserName)
            ? null
            : await _users.FindUserNameAsync(command.LoginUserName.Trim(), cancellationToken);
        var resolved = command with { LoginUserName = found ?? string.Empty };
        await _validator.ValidateAndThrowAsync(resolved, cancellationToken);

        employee.LoginUserName = resolved.LoginUserName;
        employee.UpdateAt = _timeProvider.GetLocalNow().DateTime;
        employee.UpdateUser = command.UserName;

        await _saver.UpdateAsync(employee, command.RowVersion, cancellationToken);
    }
}
