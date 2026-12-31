using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-111 一覧取得。勤務日降順・ページング。読み取り専用(AsNoTracking + 射影)。
/// 範囲外の従業員はエラーにせず、結果に含めない。
/// 入力中の差異区分は確定時に再判定するまで決まらないため、返さず、差異区分の条件の対象にもしない。
/// </summary>
public sealed class ListWorkActualsQuery
{
    private const int MaxPageSize = 100;

    private readonly SampleContext _db;

    public ListWorkActualsQuery(SampleContext db)
    {
        _db = db;
    }

    public async Task<WorkActualListResult> ExecuteAsync(
        WorkActualSearchCriteria criteria, EmployeeScope scope, CancellationToken cancellationToken)
    {
        var page = Math.Max(criteria.Page, 1);
        var pageSize = Math.Clamp(criteria.PageSize, 1, MaxPageSize);

        var query = _db.WorkActuals.AsNoTracking().AsQueryable();
        if (!scope.IsAll)
        {
            // ユーザー名が分からないときに、結び付けていない従業員(null)と一致させない
            var loginUserName = scope.LoginUserName;
            query = query.Where(a => loginUserName != null && a.Employee.LoginUserName == loginUserName);
        }

        if (criteria.From is { } from)
        {
            query = query.Where(a => a.WorkDate >= from);
        }

        if (criteria.To is { } to)
        {
            query = query.Where(a => a.WorkDate <= to);
        }

        if (criteria.EmployeeId is { } employeeId)
        {
            query = query.Where(a => a.EmployeeId == employeeId);
        }

        if (!string.IsNullOrEmpty(criteria.Status))
        {
            query = query.Where(a => a.Status == criteria.Status);
        }

        if (!string.IsNullOrEmpty(criteria.DifferenceType))
        {
            query = query.Where(a => a.Status == WorkActualStatus.Confirmed && a.DifferenceType == criteria.DifferenceType);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(a => a.WorkDate)
            .ThenBy(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new WorkActualListItem(
                a.Id,
                a.WorkDate,
                a.Status,
                a.Status == WorkActualStatus.Confirmed ? a.DifferenceType : null,
                a.EmployeeId,
                a.Employee.EmployeeName,
                a.WorkActualDetails.Count))
            .ToListAsync(cancellationToken);

        return new WorkActualListResult(totalCount, items);
    }
}
