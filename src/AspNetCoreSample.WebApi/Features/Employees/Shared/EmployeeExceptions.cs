namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// 検証(FluentValidation)の外で発生する業務エラー(排他競合・一意制約違反)。エラーコードは EMP-Exxx。
/// </summary>
public sealed class EmployeeRuleException : Exception
{
    public EmployeeRuleException()
    {
        ErrorCode = string.Empty;
    }

    public EmployeeRuleException(string message)
        : base(message)
    {
        ErrorCode = string.Empty;
    }

    public EmployeeRuleException(string message, Exception innerException)
        : base(message, innerException)
    {
        ErrorCode = string.Empty;
    }

    public EmployeeRuleException(string errorCode, string message)
        : base(message)
    {
        ErrorCode = errorCode;
    }

    public string ErrorCode { get; }
}

/// <summary>
/// 対象の従業員が存在しない。
/// </summary>
public sealed class EmployeeNotFoundException : Exception
{
    public EmployeeNotFoundException()
    {
    }

    public EmployeeNotFoundException(string message)
        : base(message)
    {
    }

    public EmployeeNotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public EmployeeNotFoundException(int id)
        : base($"従業員が存在しません: {id}")
    {
    }
}
