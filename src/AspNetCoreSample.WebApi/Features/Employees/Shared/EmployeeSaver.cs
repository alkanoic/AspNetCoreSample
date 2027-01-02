using AspNetCoreSample.DataModel.Models;

using Microsoft.EntityFrameworkCore;

using Npgsql;

namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// 従業員を保存する。楽観排他は EMPLOYEE.ROW_VERSION の一致で行う。
/// 一意制約違反は、Validator の確認の後に同時に保存された場合だけ起きる(INV-EMP-001 / INV-EMP-002)。
/// </summary>
public sealed class EmployeeSaver
{
    private const string LoginUserNameIndex = "employee_uk1";
    private const string EmployeeNumberIndex = "employee_uk2";

    private readonly SampleContext _db;

    public EmployeeSaver(SampleContext db)
    {
        _db = db;
    }

    /// <summary>新規登録。採番した Id を返す。</summary>
    public async Task<int> InsertAsync(Employee employee, CancellationToken cancellationToken)
    {
        _db.Employees.Add(employee);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ToRuleException(ex.InnerException) is { } rule)
        {
            throw rule;
        }

        return employee.Id;
    }

    /// <summary>更新。<paramref name="expectedRowVersion"/> と一致しなければ EMP-E010。</summary>
    public async Task UpdateAsync(Employee employee, int expectedRowVersion, CancellationToken cancellationToken)
    {
        int affected;
        try
        {
            affected = await _db.Employees
                .Where(x => x.Id == employee.Id && x.RowVersion == expectedRowVersion)
                .ExecuteUpdateAsync(
                    s => s
                        .SetProperty(x => x.EmployeeNumber, employee.EmployeeNumber)
                        .SetProperty(x => x.EmployeeName, employee.EmployeeName)
                        .SetProperty(x => x.RetirementDate, employee.RetirementDate)
                        .SetProperty(x => x.LoginUserName, employee.LoginUserName)
                        .SetProperty(x => x.RowVersion, expectedRowVersion + 1)
                        .SetProperty(x => x.UpdateAt, employee.UpdateAt)
                        .SetProperty(x => x.UpdateUser, employee.UpdateUser),
                    cancellationToken);
        }
        catch (PostgresException ex) when (ToRuleException(ex) is { } rule)
        {
            throw rule;
        }

        if (affected == 0)
        {
            throw new EmployeeRuleException(EmployeeErrors.ConcurrencyConflict, EmployeeErrors.ConcurrencyConflictMessage);
        }
    }

    private static EmployeeRuleException? ToRuleException(Exception? exception) =>
        exception is not PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } violation
            ? null
            : violation.ConstraintName switch
            {
                EmployeeNumberIndex => new EmployeeRuleException(
                    EmployeeErrors.DuplicatedNumber, EmployeeErrors.DuplicatedNumberMessage),
                LoginUserNameIndex => new EmployeeRuleException(
                    EmployeeErrors.UserLinkedToAnother, EmployeeErrors.UserLinkedToAnotherMessage),
                _ => null,
            };
}
