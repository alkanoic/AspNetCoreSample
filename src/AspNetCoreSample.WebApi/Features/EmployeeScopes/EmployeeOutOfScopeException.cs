namespace AspNetCoreSample.WebApi.Features.EmployeeScopes;

/// <summary>
/// 対象にできない従業員のデータを操作しようとした。HTTP 403 へ変換する。
/// </summary>
public sealed class EmployeeOutOfScopeException : Exception
{
    public EmployeeOutOfScopeException()
        : base("本人以外の従業員のデータは操作できません")
    {
    }

    public EmployeeOutOfScopeException(string message)
        : base(message)
    {
    }

    public EmployeeOutOfScopeException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
