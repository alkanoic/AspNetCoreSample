using AspNetCoreSample.WebApi.Features.EmployeeScopes;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// OP-WRK-101 登録。
/// </summary>
public sealed record RegisterWorkActualCommand(
    int EmployeeId,
    DateOnly WorkDate,
    IReadOnlyList<WorkActualDetailInput> Details,
    string UserName,
    EmployeeScope Scope);
