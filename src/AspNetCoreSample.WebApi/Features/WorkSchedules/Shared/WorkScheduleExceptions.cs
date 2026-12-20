namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// 検証(FluentValidation)の外で発生する業務エラー(排他競合・一意制約違反)。エラーコードは WRK-Exxx。
/// </summary>
public sealed class WorkScheduleRuleException : Exception
{
    public WorkScheduleRuleException()
    {
        ErrorCode = string.Empty;
    }

    public WorkScheduleRuleException(string message)
        : base(message)
    {
        ErrorCode = string.Empty;
    }

    public WorkScheduleRuleException(string message, Exception innerException)
        : base(message, innerException)
    {
        ErrorCode = string.Empty;
    }

    public WorkScheduleRuleException(string errorCode, string message)
        : base(message)
    {
        ErrorCode = errorCode;
    }

    public string ErrorCode { get; }
}

/// <summary>
/// 対象の勤務予定が存在しない。
/// </summary>
public sealed class WorkScheduleNotFoundException : Exception
{
    public WorkScheduleNotFoundException()
    {
    }

    public WorkScheduleNotFoundException(string message)
        : base(message)
    {
    }

    public WorkScheduleNotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public WorkScheduleNotFoundException(int id)
        : base($"勤務予定が存在しません: {id}")
    {
    }
}
