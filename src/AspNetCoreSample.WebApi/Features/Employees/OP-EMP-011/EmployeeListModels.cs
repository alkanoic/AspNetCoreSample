namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// OP-EMP-011 一覧取得の検索条件。
/// </summary>
/// <param name="Keyword">従業員番号か氏名の一部。省略すると絞り込まない</param>
/// <param name="IncludeRetired">退職した従業員も含めるか</param>
/// <param name="Page">ページ（1 から）</param>
/// <param name="PageSize">1 ページの件数（100 まで）</param>
public sealed record EmployeeSearchCriteria(
    string? Keyword = null,
    bool IncludeRetired = false,
    int Page = 1,
    int PageSize = 20);

/// <summary>
/// 一覧の 1 行。
/// </summary>
public sealed record EmployeeListItem(
    int Id,
    string EmployeeNumber,
    string EmployeeName,
    DateOnly? RetirementDate,
    string? LoginUserName);

public sealed record EmployeeListResult(int TotalCount, IReadOnlyList<EmployeeListItem> Items);
