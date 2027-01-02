namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// OP-EMP-010 詳細取得の読み取りモデル(Entity は返さない)。
/// </summary>
public sealed record EmployeeDetailView(
    int Id,
    string EmployeeNumber,
    string EmployeeName,
    DateOnly? RetirementDate,
    string? LoginUserName,
    int RowVersion,
    DateTime CreateAt,
    string CreateUser,
    DateTime UpdateAt,
    string UpdateUser);
