using AspNetCoreSample.WebApi.Features.WorkTimes;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// OP-WRK-010 詳細取得の読み取りモデル(Entity は返さない)。
/// </summary>
public sealed record WorkScheduleDetailView(
    int Id,
    int EmployeeId,
    string EmployeeName,
    DateOnly WorkDate,
    string Status,
    DateTime? ConfirmedAt,
    string? ConfirmedBy,
    int RowVersion,
    DateTime CreateAt,
    string CreateUser,
    DateTime UpdateAt,
    string UpdateUser,
    IReadOnlyList<WorkScheduleDetailLine> Details);

public sealed record WorkScheduleDetailLine(int Id, WorkTime StartTime, WorkTime EndTime);
