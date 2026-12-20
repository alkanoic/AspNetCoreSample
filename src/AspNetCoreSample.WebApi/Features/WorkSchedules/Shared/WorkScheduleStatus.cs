namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// 勤務予定の状態(AGG-WRK-001 の状態遷移)。WORK_SCHEDULE.STATUS に保存する値。
/// 保存値は仮(OPEN-WRK-001)。各定数の summary は設計書の状態遷移図の状態名と同じにする(DocSync が照合する)。
/// </summary>
public static class WorkScheduleStatus
{
    /// <summary>下書き</summary>
    public const string Draft = "Draft";

    /// <summary>確定</summary>
    public const string Confirmed = "Confirmed";
}
