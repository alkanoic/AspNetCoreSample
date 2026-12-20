using System;
using System.Collections.Generic;

namespace AspNetCoreSample.DataModel.Models;

/// <summary>
/// 勤務実績
/// </summary>
public partial class WorkActual
{
    /// <summary>
    /// 勤務実績Id
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// 従業員Id
    /// </summary>
    public int EmployeeId { get; set; }

    /// <summary>
    /// 勤務日
    /// </summary>
    public DateOnly WorkDate { get; set; }

    /// <summary>
    /// 勤務予定Id
    /// </summary>
    public int? WorkScheduleId { get; set; }

    /// <summary>
    /// 状態
    /// </summary>
    public string Status { get; set; } = null!;

    /// <summary>
    /// 差異区分
    /// </summary>
    public string DifferenceType { get; set; } = null!;

    /// <summary>
    /// 理由
    /// </summary>
    public string? Reason { get; set; }

    /// <summary>
    /// 確定日時
    /// </summary>
    public DateTime? ConfirmedAt { get; set; }

    /// <summary>
    /// 確定者
    /// </summary>
    public string? ConfirmedBy { get; set; }

    /// <summary>
    /// バージョン
    /// </summary>
    public int RowVersion { get; set; }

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

    public virtual Employee Employee { get; set; } = null!;

    public virtual ICollection<WorkActualDetail> WorkActualDetails { get; set; } = new List<WorkActualDetail>();

    public virtual WorkSchedule? WorkSchedule { get; set; }
}
