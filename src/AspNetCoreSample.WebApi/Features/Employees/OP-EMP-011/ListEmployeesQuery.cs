using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// OP-EMP-011 一覧取得。従業員番号順・ページング。読み取り専用(AsNoTracking + 射影)。
/// </summary>
public sealed class ListEmployeesQuery
{
    private const int MaxPageSize = 100;

    private readonly SampleContext _db;
    private readonly TimeProvider _timeProvider;

    public ListEmployeesQuery(SampleContext db, TimeProvider timeProvider)
    {
        _db = db;
        _timeProvider = timeProvider;
    }

    public async Task<EmployeeListResult> ExecuteAsync(EmployeeSearchCriteria criteria, CancellationToken cancellationToken)
    {
        var page = Math.Max(criteria.Page, 1);
        var pageSize = Math.Clamp(criteria.PageSize, 1, MaxPageSize);

        var query = _db.Employees.AsNoTracking().AsQueryable();
        if (!criteria.IncludeRetired)
        {
            query = query.Where(EmployeeRetirement.NotRetired(_timeProvider));
        }

        if (!string.IsNullOrWhiteSpace(criteria.Keyword))
        {
            var keyword = criteria.Keyword.Trim();
            query = query.Where(e => e.EmployeeNumber.Contains(keyword) || e.EmployeeName.Contains(keyword));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(e => e.EmployeeNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(e => new EmployeeListItem(e.Id, e.EmployeeNumber, e.EmployeeName, e.RetirementDate, e.LoginUserName))
            .ToListAsync(cancellationToken);

        return new EmployeeListResult(totalCount, items);
    }
}
