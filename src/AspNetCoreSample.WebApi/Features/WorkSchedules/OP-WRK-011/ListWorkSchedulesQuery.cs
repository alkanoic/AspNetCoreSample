using AspNetCoreSample.DataModel.Models;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// OP-WRK-011 一覧取得。勤務日降順・ページング。読み取り専用(AsNoTracking + 射影)。
/// </summary>
public sealed class ListWorkSchedulesQuery
{
    private const int MaxPageSize = 100;

    private readonly SampleContext _db;

    public ListWorkSchedulesQuery(SampleContext db)
    {
        _db = db;
    }

    public async Task<WorkScheduleListResult> ExecuteAsync(
        WorkScheduleSearchCriteria criteria, CancellationToken cancellationToken)
    {
        var page = Math.Max(criteria.Page, 1);
        var pageSize = Math.Clamp(criteria.PageSize, 1, MaxPageSize);

        var query = _db.WorkSchedules.AsNoTracking().AsQueryable();
        if (criteria.From is { } from)
        {
            query = query.Where(s => s.WorkDate >= from);
        }

        if (criteria.To is { } to)
        {
            query = query.Where(s => s.WorkDate <= to);
        }

        if (criteria.EmployeeId is { } employeeId)
        {
            query = query.Where(s => s.EmployeeId == employeeId);
        }

        if (!string.IsNullOrEmpty(criteria.Status))
        {
            query = query.Where(s => s.Status == criteria.Status);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(s => s.WorkDate)
            .ThenBy(s => s.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(s => new WorkScheduleListItem(
                s.Id, s.WorkDate, s.Status, s.EmployeeId, s.Employee.EmployeeName, s.WorkScheduleDetails.Count))
            .ToListAsync(cancellationToken);

        return new WorkScheduleListResult(totalCount, items);
    }
}
