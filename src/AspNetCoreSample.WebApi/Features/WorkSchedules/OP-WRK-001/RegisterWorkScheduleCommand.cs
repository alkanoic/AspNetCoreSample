using AspNetCoreSample.WebApi.Features.EmployeeScopes;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// OP-WRK-001 登録。
/// </summary>
public sealed record RegisterWorkScheduleCommand(
    int EmployeeId,
    DateOnly WorkDate,
    IReadOnlyList<WorkScheduleDetailInput> Details,
    string UserName,
    EmployeeScope Scope);
