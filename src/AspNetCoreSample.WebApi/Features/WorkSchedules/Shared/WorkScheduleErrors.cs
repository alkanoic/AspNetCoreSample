namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// AGG-WRK-001 のエラーコードとメッセージ。設計書「エラーコードとメッセージ」表と同じ内容を保つ
/// (コードの相互存在は DocSync の check --code-root が検査する)。
/// </summary>
public static class WorkScheduleErrors
{
    public const string StartMustBeBeforeEnd = "WRK-E001";
    public const string StartMustBeBeforeEndMessage = "開始時刻は終了時刻より前にしてください";

    public const string DuplicatedSchedule = "WRK-E002";
    public const string DuplicatedScheduleMessage = "同一従業員・勤務日の予定が既に存在します";

    public const string OverlappedDetails = "WRK-E003";
    public const string OverlappedDetailsMessage = "明細の時間帯が重複しています";

    public const string EmployeeNotFound = "WRK-E004";
    public const string EmployeeNotFoundMessage = "従業員が存在しません";

    public const string AlreadyConfirmedCannotChange = "WRK-E010";
    public const string AlreadyConfirmedCannotChangeMessage = "確定済みの予定は変更できません";

    public const string ConcurrencyConflict = "WRK-E011";
    public const string ConcurrencyConflictMessage = "他のユーザーにより更新されています";

    public const string ConfirmRequiresDetail = "WRK-E012";
    public const string ConfirmRequiresDetailMessage = "確定には明細が1件以上必要です";

    public const string AlreadyConfirmed = "WRK-E013";
    public const string AlreadyConfirmedMessage = "既に確定済みです";

    public const string UnconfirmBlockedByActual = "WRK-E014";
    public const string UnconfirmBlockedByActualMessage = "実績登録済みのため解除できません";

    public const string NotConfirmed = "WRK-E015";
    public const string NotConfirmedMessage = "確定状態ではありません";
}
