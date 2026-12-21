namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// 検証(FluentValidation)の外で発生する業務エラー(排他競合・一意制約違反)。エラーコードは WRK-Exxx。
/// </summary>
public sealed class WorkActualRuleException : Exception
{
    public WorkActualRuleException()
    {
        ErrorCode = string.Empty;
    }

    public WorkActualRuleException(string message)
        : base(message)
    {
        ErrorCode = string.Empty;
    }

    public WorkActualRuleException(string message, Exception innerException)
        : base(message, innerException)
    {
        ErrorCode = string.Empty;
    }

    public WorkActualRuleException(string errorCode, string message)
        : base(message)
    {
        ErrorCode = errorCode;
    }

    public string ErrorCode { get; }
}

/// <summary>
/// 対象の勤務実績が存在しない。
/// </summary>
public sealed class WorkActualNotFoundException : Exception
{
    public WorkActualNotFoundException()
    {
    }

    public WorkActualNotFoundException(string message)
        : base(message)
    {
    }

    public WorkActualNotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public WorkActualNotFoundException(int id)
        : base($"勤務実績が存在しません: {id}")
    {
    }
}
