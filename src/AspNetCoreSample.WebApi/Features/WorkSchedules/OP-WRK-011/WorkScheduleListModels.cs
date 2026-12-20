namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// OP-WRK-011 一覧取得の検索条件。期間・従業員・状態は任意。
/// </summary>
public sealed record WorkScheduleSearchCriteria(
    DateOnly? From = null,
    DateOnly? To = null,
    int? EmployeeId = null,
    string? Status = null,
    int Page = 1,
    int PageSize = 20);

/// <summary>
/// 一覧の 1 行。明細は件数のみ。
/// </summary>
public sealed record WorkScheduleListItem(
    int Id,
    DateOnly WorkDate,
    string Status,
    int EmployeeId,
    string EmployeeName,
    int DetailCount);

public sealed record WorkScheduleListResult(int TotalCount, IReadOnlyList<WorkScheduleListItem> Items);
