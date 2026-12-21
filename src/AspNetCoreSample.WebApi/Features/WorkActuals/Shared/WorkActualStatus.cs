namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// 勤務実績の状態(AGG-WRK-002 の状態遷移)。WORK_ACTUAL.STATUS に保存する値。
/// 各定数の summary は設計書の状態遷移図の状態名と同じにする(DocSync が照合する)。
/// </summary>
public static class WorkActualStatus
{
    /// <summary>入力中</summary>
    public const string InProgress = "InProgress";

    /// <summary>確定</summary>
    public const string Confirmed = "Confirmed";
}
