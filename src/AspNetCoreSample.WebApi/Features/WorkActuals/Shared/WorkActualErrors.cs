namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// AGG-WRK-002 のエラーコードとメッセージ。設計書「エラーコードとメッセージ」表と同じ内容を保つ
/// (コードの相互存在・メッセージの一致は DocSync の check --code-root が検査する)。
/// </summary>
public static class WorkActualErrors
{
    public const string StartMustBeBeforeEnd = "WRK-E101";
    public const string StartMustBeBeforeEndMessage = "開始時刻は終了時刻より前にしてください";

    public const string DuplicatedActual = "WRK-E102";
    public const string DuplicatedActualMessage = "同一従業員・勤務日の実績が既に存在します";

    public const string OverlappedDetails = "WRK-E103";
    public const string OverlappedDetailsMessage = "明細の時間帯が重複しています";

    public const string EmployeeNotFound = "WRK-E104";
    public const string EmployeeNotFoundMessage = "従業員が存在しません";

    public const string AlreadyConfirmedCannotChange = "WRK-E110";
    public const string AlreadyConfirmedCannotChangeMessage = "確定済みの実績は変更できません";

    public const string ConcurrencyConflict = "WRK-E111";
    public const string ConcurrencyConflictMessage = "他のユーザーにより更新されています";

    public const string ConfirmRequiresDetail = "WRK-E112";
    public const string ConfirmRequiresDetailMessage = "確定には明細が1件以上必要です";

    public const string ConfirmRequiresReason = "WRK-E113";
    public const string ConfirmRequiresReasonMessage = "予定外・超過の確定には理由が必要です";

    public const string AlreadyConfirmed = "WRK-E114";
    public const string AlreadyConfirmedMessage = "既に確定済みです";
}
