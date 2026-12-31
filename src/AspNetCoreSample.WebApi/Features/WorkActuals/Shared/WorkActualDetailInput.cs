using AspNetCoreSample.WebApi.Features.WorkTimes;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// 勤務実績明細の入力(時間帯)。登録・変更の Command で共有する。
/// </summary>
public sealed record WorkActualDetailInput(WorkTime StartTime, WorkTime EndTime);
