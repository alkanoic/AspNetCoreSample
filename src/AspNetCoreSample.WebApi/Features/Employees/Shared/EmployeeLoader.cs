using AspNetCoreSample.DataModel.Models;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// 更新対象の従業員(EMPLOYEE)を読み込む。更新系の Handler が使う。
/// </summary>
public sealed class EmployeeLoader
{
    private readonly SampleContext _db;

    public EmployeeLoader(SampleContext db)
    {
        _db = db;
    }

    public async Task<Employee> LoadAsync(int id, CancellationToken cancellationToken)
    {
        return await _db.Employees
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new EmployeeNotFoundException(id);
    }
}
