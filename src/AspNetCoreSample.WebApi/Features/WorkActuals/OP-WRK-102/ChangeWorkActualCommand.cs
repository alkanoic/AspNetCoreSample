using AspNetCoreSample.WebApi.Features.EmployeeScopes;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-102 変更。従業員・勤務日は変更できない。<paramref name="RowVersion"/> は楽観排他用に画面が保持していた値。
/// </summary>
public sealed record ChangeWorkActualCommand(
    int Id,
    int RowVersion,
    IReadOnlyList<WorkActualDetailInput> Details,
    string? Reason,
    string UserName,
    EmployeeScope Scope);
