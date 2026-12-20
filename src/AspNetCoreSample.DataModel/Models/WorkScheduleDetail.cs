using System;
using System.Collections.Generic;

namespace AspNetCoreSample.DataModel.Models;

/// <summary>
/// 勤務予定明細
/// </summary>
public partial class WorkScheduleDetail
{
    /// <summary>
    /// 勤務予定明細Id
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// 勤務予定Id
    /// </summary>
    public int WorkScheduleId { get; set; }

    /// <summary>
    /// 開始時刻
    /// </summary>
    public TimeOnly StartTime { get; set; }

    /// <summary>
    /// 終了時刻
    /// </summary>
    public TimeOnly EndTime { get; set; }

    /// <summary>
    /// 作成日時
    /// </summary>
    public DateTime CreateAt { get; set; }

    /// <summary>
    /// 作成ユーザー
    /// </summary>
    public string CreateUser { get; set; } = null!;

    /// <summary>
    /// 更新日時
    /// </summary>
    public DateTime UpdateAt { get; set; }

    /// <summary>
    /// 更新ユーザー
    /// </summary>
    public string UpdateUser { get; set; } = null!;

    public virtual WorkSchedule WorkSchedule { get; set; } = null!;
}
