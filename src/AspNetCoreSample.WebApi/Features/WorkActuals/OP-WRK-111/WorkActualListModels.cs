namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-111 一覧取得の検索条件。期間・従業員・状態・差異区分は任意。差異区分の対象は確定済みの実績だけ。
/// </summary>
public sealed record WorkActualSearchCriteria(
    DateOnly? From = null,
    DateOnly? To = null,
    int? EmployeeId = null,
    string? Status = null,
    string? DifferenceType = null,
    int Page = 1,
    int PageSize = 20);

/// <summary>
/// 一覧の 1 行。明細は件数のみ。差異区分は、入力中なら null。
/// </summary>
public sealed record WorkActualListItem(
    int Id,
    DateOnly WorkDate,
    string Status,
    string? DifferenceType,
    int EmployeeId,
    string EmployeeName,
    int DetailCount);

public sealed record WorkActualListResult(int TotalCount, IReadOnlyList<WorkActualListItem> Items);
