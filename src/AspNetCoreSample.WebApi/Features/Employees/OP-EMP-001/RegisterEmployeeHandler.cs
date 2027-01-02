using AspNetCoreSample.DataModel.Models;

using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// OP-EMP-001 登録。EMPLOYEE を INSERT し、採番した Id を返す。
/// </summary>
public sealed class RegisterEmployeeHandler
{
    private readonly IValidator<RegisterEmployeeCommand> _validator;
    private readonly EmployeeSaver _saver;
    private readonly TimeProvider _timeProvider;

    public RegisterEmployeeHandler(
        IValidator<RegisterEmployeeCommand> validator, EmployeeSaver saver, TimeProvider timeProvider)
    {
        _validator = validator;
        _saver = saver;
        _timeProvider = timeProvider;
    }

    public async Task<int> HandleAsync(RegisterEmployeeCommand command, CancellationToken cancellationToken)
    {
        await _validator.ValidateAndThrowAsync(command, cancellationToken);

        var now = _timeProvider.GetLocalNow().DateTime;
        return await _saver.InsertAsync(
            new Employee
            {
                EmployeeNumber = command.EmployeeNumber,
                EmployeeName = command.EmployeeName,
                RowVersion = 1,
                CreateAt = now,
                CreateUser = command.UserName,
                UpdateAt = now,
                UpdateUser = command.UserName,
            },
            cancellationToken);
    }
}
