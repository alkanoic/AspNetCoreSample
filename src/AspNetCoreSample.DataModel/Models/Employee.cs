using System;
using System.Collections.Generic;

namespace AspNetCoreSample.DataModel.Models;

/// <summary>
/// 従業員
/// </summary>
public partial class Employee
{
    /// <summary>
    /// 従業員Id
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// 従業員番号
    /// </summary>
    public string EmployeeNumber { get; set; } = null!;

    /// <summary>
    /// 従業員名
    /// </summary>
    public string EmployeeName { get; set; } = null!;

    /// <summary>
    /// ログインユーザー名
    /// </summary>
    public string? LoginUserName { get; set; }

    /// <summary>
    /// 退職日
    /// </summary>
    public DateOnly? RetirementDate { get; set; }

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

    public virtual ICollection<WorkActual> WorkActuals { get; set; } = new List<WorkActual>();

    public virtual ICollection<WorkSchedule> WorkSchedules { get; set; } = new List<WorkSchedule>();
}
