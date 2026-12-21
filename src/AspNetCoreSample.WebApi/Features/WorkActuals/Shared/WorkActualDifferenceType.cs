namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// 勤務実績の差異区分(DT-WRK-101)。WORK_ACTUAL.DIFFERENCE_TYPE に保存する値。
/// </summary>
public static class WorkActualDifferenceType
{
    /// <summary>予定と一致(なし)</summary>
    public const string None = "None";

    /// <summary>予定がない勤務(予定外)</summary>
    public const string Unscheduled = "Unscheduled";

    /// <summary>予定より長い(超過)</summary>
    public const string Over = "Over";

    /// <summary>予定より短い(不足)</summary>
    public const string Insufficient = "Insufficient";

    /// <summary>総時間は同じで時間帯だけが異なる(時間帯差異)</summary>
    public const string TimeSlotShift = "TimeSlotShift";

    /// <summary>確定に理由が必要な差異区分(予定外・超過)か。</summary>
    public static bool RequiresReason(string differenceType) => differenceType is Unscheduled or Over;
}
