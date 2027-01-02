namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// OP-EMP-002 変更。<paramref name="RowVersion"/> は楽観排他用に画面が保持していた値。
/// </summary>
public sealed record ChangeEmployeeCommand(
    int Id,
    int RowVersion,
    string EmployeeNumber,
    string EmployeeName,
    DateOnly? RetirementDate,
    string UserName)
{
    /// <summary>氏名。前後の空白を除く。JSON で省略されて null のときは、空文字にする。</summary>
    public string EmployeeName { get; } = EmployeeName?.Trim() ?? string.Empty;
}
