using AspNetCoreSample.WebApi.Features.WorkTimes;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-110 詳細取得(予定との対比)の読み取りモデル(Entity は返さない)。
/// 確定済みの予定がない場合、<see cref="ScheduledDetails"/> は空。
/// </summary>
public sealed record WorkActualDetailView(
    int Id,
    int EmployeeId,
    string EmployeeName,
    DateOnly WorkDate,
    string Status,
    string DifferenceType,
    string? Reason,
    DateTime? ConfirmedAt,
    string? ConfirmedBy,
    int RowVersion,
    DateTime CreateAt,
    string CreateUser,
    DateTime UpdateAt,
    string UpdateUser,
    IReadOnlyList<WorkActualDetailLine> Details,
    IReadOnlyList<WorkActualDetailLine> ScheduledDetails);

public sealed record WorkActualDetailLine(WorkTime StartTime, WorkTime EndTime);
