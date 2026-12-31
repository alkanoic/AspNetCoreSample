using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;
using AspNetCoreSample.WebApi.Features.WorkSchedules;
using AspNetCoreSample.WebApi.Features.WorkTimes;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-110 詳細取得(予定との対比)。読み取り専用(AsNoTracking + 射影)。対象なしは NotFound、範囲外の従業員は EmployeeOutOfScope。
/// 入力中の差異区分は、登録・変更の後に予定が確定されていることがあるため、現在の予定から判定し直す(DT-WRK-101)。
/// </summary>
public sealed class GetWorkActualQuery
{
    private readonly SampleContext _db;
    private readonly WorkActualDifferenceResolver _resolver;

    public GetWorkActualQuery(SampleContext db, WorkActualDifferenceResolver resolver)
    {
        _db = db;
        _resolver = resolver;
    }

    public async Task<WorkActualDetailView> ExecuteAsync(int id, EmployeeScope scope, CancellationToken cancellationToken)
    {
        var view = await _db.WorkActuals
            .AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new
            {
                a.Id,
                a.EmployeeId,
                a.Employee.EmployeeName,
                a.Employee.LoginUserName,
                a.WorkDate,
                a.Status,
                a.DifferenceType,
                a.Reason,
                a.ConfirmedAt,
                a.ConfirmedBy,
                a.RowVersion,
                a.CreateAt,
                a.CreateUser,
                a.UpdateAt,
                a.UpdateUser,
                Details = a.WorkActualDetails
                    .OrderBy(d => d.StartMinutes)
                    .Select(d => new WorkActualDetailLine(new WorkTime(d.StartMinutes), new WorkTime(d.EndMinutes)))
                    .ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new WorkActualNotFoundException(id);
        if (!scope.Includes(view.LoginUserName))
        {
            throw new EmployeeOutOfScopeException();
        }

        // 同一従業員・勤務日の確定済みの予定の時間帯。予定がなければ空
        var scheduled = await _db.WorkScheduleDetails
            .AsNoTracking()
            .Where(d => d.WorkSchedule.EmployeeId == view.EmployeeId
                && d.WorkSchedule.WorkDate == view.WorkDate
                && d.WorkSchedule.Status == WorkScheduleStatus.Confirmed)
            .OrderBy(d => d.StartMinutes)
            .Select(d => new WorkActualDetailLine(new WorkTime(d.StartMinutes), new WorkTime(d.EndMinutes)))
            .ToListAsync(cancellationToken);

        var differenceType = view.Status == WorkActualStatus.InProgress
            ? (await _resolver.ResolveAsync(
                view.EmployeeId,
                view.WorkDate,
                view.Details.Select(d => new WorkActualDetailInput(d.StartTime, d.EndTime)).ToList(),
                cancellationToken)).DifferenceType
            : view.DifferenceType;

        return new WorkActualDetailView(
            view.Id, view.EmployeeId, view.EmployeeName, view.WorkDate, view.Status, differenceType, view.Reason,
            view.ConfirmedAt, view.ConfirmedBy, view.RowVersion,
            view.CreateAt, view.CreateUser, view.UpdateAt, view.UpdateUser, view.Details, scheduled);
    }
}
