using System.Security.Claims;

using AspNetCoreSample.DataModel.Models;

using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Features.EmployeeScopes;

/// <summary>
/// ログインユーザーの権限から、操作の対象にできる従業員の範囲を決める。
/// 「全従業員を対象にできる操作」のポリシーを満たせば全従業員、満たさなければ本人だけにする。
/// 退職日を過ぎた人は、本人として扱わない(対象にできる従業員がいない)。
/// </summary>
public sealed class EmployeeScopeResolver
{
    private readonly IAuthorizationService _authorization;
    private readonly SampleContext _db;
    private readonly TimeProvider _timeProvider;

    public EmployeeScopeResolver(IAuthorizationService authorization, SampleContext db, TimeProvider timeProvider)
    {
        _authorization = authorization;
        _db = db;
        _timeProvider = timeProvider;
    }

    public async Task<EmployeeScope> ResolveAsync(ClaimsPrincipal user, string allEmployeesPolicy, CancellationToken cancellationToken)
    {
        var result = await _authorization.AuthorizeAsync(user, allEmployeesPolicy);
        if (result.Succeeded)
        {
            return EmployeeScope.All;
        }

        var userName = user.Identity?.Name;
        var isActive = await _db.Employees
            .AsNoTracking()
            .Where(e => e.LoginUserName == userName)
            .AnyAsync(EmployeeRetirement.NotRetired(_timeProvider), cancellationToken);
        return EmployeeScope.Own(isActive ? userName : null);
    }
}
