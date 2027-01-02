using System.Security.Claims;

using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.EmployeeScopes;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Endpoints;

/// <summary>
/// ログインユーザー自身の情報（/api/me）
/// </summary>
public static class MeEndpoints
{
    public static IEndpointRouteBuilder MapMeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/me")
            .WithTags("Me")
            .RequireAuthorization()
            .WithMetadata(new ProducesResponseTypeMetadata(StatusCodes.Status401Unauthorized, typeof(void)));

        group.MapGet("/permissions", Permissions).WithName("Me_Permissions");

        return app;
    }

    /// <summary>ログインユーザーの権限を取得する（画面のボタンの活性を決めるため）</summary>
    /// <returns>満たしている権限ポリシーの名前と、本人の従業員の ID・従業員番号・氏名（結び付いた従業員がいないか、退職日を過ぎていれば null）</returns>
    internal static async Task<Ok<MyPermissions>> Permissions(
        ClaimsPrincipal user,
        IAuthorizationService authorization,
        SampleContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var policies = new List<string>();
        foreach (var policy in await db.Policies.AsNoTracking().Select(p => p.PolicyName).Order().ToListAsync(cancellationToken))
        {
            if ((await authorization.AuthorizeAsync(user, policy)).Succeeded)
            {
                policies.Add(policy);
            }
        }

        // ユーザー名が分からないときに、結び付けていない従業員(null)と一致させない
        var userName = user.Identity?.Name;
        var employee = string.IsNullOrEmpty(userName)
            ? null
            : await db.Employees.AsNoTracking()
                .Where(e => e.LoginUserName == userName)
                .Where(EmployeeRetirement.NotRetired(timeProvider))
                .Select(e => new { e.Id, e.EmployeeNumber, e.EmployeeName })
                .SingleOrDefaultAsync(cancellationToken);
        return TypedResults.Ok(new MyPermissions(policies, employee?.Id, employee?.EmployeeNumber, employee?.EmployeeName));
    }
}

public sealed record MyPermissions(
    IReadOnlyList<string> Policies, int? EmployeeId, string? EmployeeNumber, string? EmployeeName);
