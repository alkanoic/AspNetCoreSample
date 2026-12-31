using AspNetCoreSample.DataModel.Models;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.EmployeeScopes;

/// <summary>
/// 更新の対象の従業員が、操作できる範囲に入っていることを確かめる。更新系の Handler が使う。
/// </summary>
public sealed class EmployeeScopeGuard
{
    private readonly SampleContext _db;

    public EmployeeScopeGuard(SampleContext db)
    {
        _db = db;
    }

    /// <summary>範囲に入っていなければ <see cref="EmployeeOutOfScopeException"/> にする。全従業員が対象なら DB を読まない。</summary>
    public async Task EnsureAsync(EmployeeScope scope, int employeeId, CancellationToken cancellationToken)
    {
        if (scope.IsAll)
        {
            return;
        }

        var loginUserName = await _db.Employees
            .AsNoTracking()
            .Where(e => e.Id == employeeId)
            .Select(e => e.LoginUserName)
            .SingleOrDefaultAsync(cancellationToken);
        if (!scope.Includes(loginUserName))
        {
            throw new EmployeeOutOfScopeException();
        }
    }
}
