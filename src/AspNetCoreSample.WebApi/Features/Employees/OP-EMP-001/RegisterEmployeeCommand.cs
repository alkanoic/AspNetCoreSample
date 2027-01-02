namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// OP-EMP-001 登録。
/// </summary>
public sealed record RegisterEmployeeCommand(string EmployeeNumber, string EmployeeName, string UserName)
{
    /// <summary>氏名。前後の空白を除く。JSON で省略されて null のときは、空文字にする。</summary>
    public string EmployeeName { get; } = EmployeeName?.Trim() ?? string.Empty;
}
