using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// OP-EMP-002 変更。従業員番号・氏名・退職日を更新し、ROW_VERSION を進める。不一致は EMP-E010。
/// </summary>
public sealed class ChangeEmployeeHandler
{
    private readonly IValidator<ChangeEmployeeCommand> _validator;
    private readonly EmployeeLoader _loader;
    private readonly EmployeeSaver _saver;
    private readonly TimeProvider _timeProvider;

    public ChangeEmployeeHandler(
        IValidator<ChangeEmployeeCommand> validator, EmployeeLoader loader, EmployeeSaver saver, TimeProvider timeProvider)
    {
        _validator = validator;
        _loader = loader;
        _saver = saver;
        _timeProvider = timeProvider;
    }

    public async Task HandleAsync(ChangeEmployeeCommand command, CancellationToken cancellationToken)
    {
        var employee = await _loader.LoadAsync(command.Id, cancellationToken);
        await _validator.ValidateAndThrowAsync(command, cancellationToken);

        employee.EmployeeNumber = command.EmployeeNumber;
        employee.EmployeeName = command.EmployeeName;
        employee.RetirementDate = command.RetirementDate;
        employee.UpdateAt = _timeProvider.GetLocalNow().DateTime;
        employee.UpdateUser = command.UserName;

        await _saver.UpdateAsync(employee, command.RowVersion, cancellationToken);
    }
}
