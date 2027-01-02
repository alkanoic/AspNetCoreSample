namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// OP-EMP-004 結び付けの解除。
/// </summary>
public sealed record UnlinkEmployeeUserCommand(int Id, int RowVersion, string UserName);
