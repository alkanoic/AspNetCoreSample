using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;
using AspNetCoreSample.WebApi.Features.WorkTimes;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// OP-WRK-010 詳細取得。読み取り専用(AsNoTracking + 射影)。対象なしは NotFound、範囲外の従業員は EmployeeOutOfScope。
/// </summary>
public sealed class GetWorkScheduleQuery
{
    private readonly SampleContext _db;

    public GetWorkScheduleQuery(SampleContext db)
    {
        _db = db;
    }

    public async Task<WorkScheduleDetailView> ExecuteAsync(int id, EmployeeScope scope, CancellationToken cancellationToken)
    {
        var view = await _db.WorkSchedules
            .AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => new
            {
                s.Id,
                s.EmployeeId,
                s.Employee.EmployeeName,
                s.Employee.LoginUserName,
                s.WorkDate,
                s.Status,
                s.ConfirmedAt,
                s.ConfirmedBy,
                s.RowVersion,
                s.CreateAt,
                s.CreateUser,
                s.UpdateAt,
                s.UpdateUser,
                Details = s.WorkScheduleDetails
                    .OrderBy(d => d.StartMinutes)
                    .Select(d => new WorkScheduleDetailLine(d.Id, new WorkTime(d.StartMinutes), new WorkTime(d.EndMinutes)))
                    .ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new WorkScheduleNotFoundException(id);
        if (!scope.Includes(view.LoginUserName))
        {
            throw new EmployeeOutOfScopeException();
        }

        return new WorkScheduleDetailView(
            view.Id, view.EmployeeId, view.EmployeeName, view.WorkDate, view.Status,
            view.ConfirmedAt, view.ConfirmedBy, view.RowVersion,
            view.CreateAt, view.CreateUser, view.UpdateAt, view.UpdateUser, view.Details);
    }
}
