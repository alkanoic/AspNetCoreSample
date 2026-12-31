namespace AspNetCoreSample.WebApi.Features.EmployeeScopes;

/// <summary>
/// 操作の対象にできる従業員の範囲。全従業員か、本人(ログインユーザーと結び付けた従業員)だけのどちらか。
/// </summary>
public sealed record EmployeeScope
{
    private EmployeeScope(bool isAll, string? loginUserName)
    {
        IsAll = isAll;
        LoginUserName = loginUserName;
    }

    /// <summary>全従業員を対象にできる。</summary>
    public static EmployeeScope All { get; } = new(true, null);

    public bool IsAll { get; }

    /// <summary>本人のログインユーザー名。null のときは、対象にできる従業員がいない。</summary>
    public string? LoginUserName { get; }

    /// <summary>本人だけを対象にできる。ユーザー名が分からないときは、だれも対象にできない。</summary>
    public static EmployeeScope Own(string? loginUserName) =>
        new(false, string.IsNullOrEmpty(loginUserName) ? null : loginUserName);

    /// <summary>従業員のログインユーザー名から、対象にできるかを判断する。結び付けていない従業員(null)は本人にならない。</summary>
    public bool Includes(string? employeeLoginUserName) =>
        IsAll || (LoginUserName is not null && employeeLoginUserName == LoginUserName);
}
