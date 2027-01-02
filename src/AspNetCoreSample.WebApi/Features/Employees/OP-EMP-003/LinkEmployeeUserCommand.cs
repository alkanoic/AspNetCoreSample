namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// OP-EMP-003 ユーザーの結び付け。<paramref name="LoginUserName"/> は画面で入力したユーザー名。
/// </summary>
public sealed record LinkEmployeeUserCommand(int Id, int RowVersion, string LoginUserName, string UserName);
