using AspNetCoreSample.DataModel.Models;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// OP-EMP-010 詳細取得。読み取り専用(AsNoTracking + 射影)。対象なしは NotFound。
/// </summary>
public sealed class GetEmployeeQuery
{
    private readonly SampleContext _db;

    public GetEmployeeQuery(SampleContext db)
    {
        _db = db;
    }

    public async Task<EmployeeDetailView> ExecuteAsync(int id, CancellationToken cancellationToken) =>
        await _db.Employees
            .AsNoTracking()
            .Where(e => e.Id == id)
            .Select(e => new EmployeeDetailView(
                e.Id, e.EmployeeNumber, e.EmployeeName, e.RetirementDate, e.LoginUserName, e.RowVersion,
                e.CreateAt, e.CreateUser, e.UpdateAt, e.UpdateUser))
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw new EmployeeNotFoundException(id);
}
