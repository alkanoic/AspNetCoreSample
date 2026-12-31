using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;

namespace AspNetCoreSample.WebApi.Features.EmployeeScopes;

/// <summary>
/// ログインユーザーの権限から、操作の対象にできる従業員の範囲を決める。
/// 「全従業員を対象にできる操作」のポリシーを満たせば全従業員、満たさなければ本人だけにする。
/// </summary>
public sealed class EmployeeScopeResolver
{
    private readonly IAuthorizationService _authorization;

    public EmployeeScopeResolver(IAuthorizationService authorization)
    {
        _authorization = authorization;
    }

    public async Task<EmployeeScope> ResolveAsync(ClaimsPrincipal user, string allEmployeesPolicy)
    {
        var result = await _authorization.AuthorizeAsync(user, allEmployeesPolicy);
        return result.Succeeded ? EmployeeScope.All : EmployeeScope.Own(user.Identity?.Name);
    }
}
