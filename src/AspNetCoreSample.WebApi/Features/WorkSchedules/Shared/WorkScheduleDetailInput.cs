namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// 勤務予定明細の入力(時間帯)。登録・変更の Command で共有する。
/// </summary>
public sealed record WorkScheduleDetailInput(TimeOnly StartTime, TimeOnly EndTime);
