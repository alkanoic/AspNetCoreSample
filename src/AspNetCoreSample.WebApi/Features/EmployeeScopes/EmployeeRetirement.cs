using System.Linq.Expressions;

using AspNetCoreSample.DataModel.Models;

namespace AspNetCoreSample.WebApi.Features.EmployeeScopes;

/// <summary>
/// 退職した従業員(退職日を過ぎた従業員)の判定。退職日の当日は、まだ退職していない。
/// </summary>
public static class EmployeeRetirement
{
    /// <summary>今日の時点で退職していない従業員の条件。今日の日付は、サーバーのタイムゾーンで決める。</summary>
    public static Expression<Func<Employee, bool>> NotRetired(TimeProvider timeProvider)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
        return e => e.RetirementDate == null || e.RetirementDate >= today;
    }
}
