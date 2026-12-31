using AspNetCoreSample.WebApi.Features.EmployeeScopes;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// OP-WRK-002 変更。従業員・勤務日は変更できない。<paramref name="RowVersion"/> は楽観排他用に画面が保持していた値。
/// </summary>
public sealed record ChangeWorkScheduleCommand(
    int Id,
    int RowVersion,
    IReadOnlyList<WorkScheduleDetailInput> Details,
    string UserName,
    EmployeeScope Scope);
