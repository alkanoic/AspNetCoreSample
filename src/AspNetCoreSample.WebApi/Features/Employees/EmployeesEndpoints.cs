using System.Security.Claims;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;

namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// AGG-EMP-001 従業員の API。操作 1 つにつき Handler / Query 1 つへ委譲する。
/// すべての操作に <see cref="EmployeePolicies.Manage"/> のポリシーが必要
/// (ポリシーとロールの対応は role_policies テーブルで管理する)。
/// 例外は <see cref="EmployeeExceptionEndpointFilter"/> が HTTP 応答へ変換する。
/// </summary>
public static class EmployeesEndpoints
{
    public static IEndpointRouteBuilder MapEmployeesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/employees")
            .WithTags("Employees")
            .RequireAuthorization(EmployeePolicies.Manage)
            .AddEndpointFilter<EmployeeExceptionEndpointFilter>()
            .WithMetadata(
                new ProducesResponseTypeMetadata(StatusCodes.Status401Unauthorized, typeof(void)),
                new ProducesResponseTypeMetadata(StatusCodes.Status403Forbidden, typeof(void)),
                new ProducesResponseTypeMetadata(StatusCodes.Status404NotFound, typeof(EmployeeErrorResponse), ["application/json"]),
                new ProducesResponseTypeMetadata(StatusCodes.Status409Conflict, typeof(EmployeeErrorResponse), ["application/json"]),
                new ProducesResponseTypeMetadata(StatusCodes.Status422UnprocessableEntity, typeof(EmployeeErrorResponse), ["application/json"]));

        group.MapPost("/", Register).WithName("Employees_Register");
        group.MapPut("/{id:int}", Change).WithName("Employees_Change");
        group.MapPost("/{id:int}/link-user", LinkUser).WithName("Employees_LinkUser");
        group.MapPost("/{id:int}/unlink-user", UnlinkUser).WithName("Employees_UnlinkUser");
        group.MapGet("/{id:int}", Get).WithName("Employees_Get");
        group.MapGet("/", List).WithName("Employees_List");

        return app;
    }

    private static string UserName(ClaimsPrincipal user) => user.Identity?.Name ?? "unknown";

    /// <summary>OP-EMP-001 登録</summary>
    /// <param name="request">登録内容</param>
    /// <returns>登録した従業員の ID（201）。権限がない場合は 403、検証・業務エラーは 422</returns>
    internal static async Task<Created<EmployeeCreated>> Register(
        RegisterEmployeeRequest request,
        ClaimsPrincipal user,
        RegisterEmployeeHandler handler,
        CancellationToken cancellationToken)
    {
        var id = await handler.HandleAsync(
            new RegisterEmployeeCommand(request.EmployeeNumber, request.EmployeeName, UserName(user)), cancellationToken);
        return TypedResults.Created($"/api/employees/{id}", new EmployeeCreated(id));
    }

    /// <summary>OP-EMP-002 変更</summary>
    /// <param name="id">従業員 ID</param>
    /// <param name="request">変更内容（排他制御用の行バージョンを含む）</param>
    /// <returns>成功時は 204。権限がない場合は 403、排他競合は 409、対象なしは 404、検証・業務エラーは 422</returns>
    internal static async Task<NoContent> Change(
        int id,
        ChangeEmployeeRequest request,
        ClaimsPrincipal user,
        ChangeEmployeeHandler handler,
        CancellationToken cancellationToken)
    {
        await handler.HandleAsync(
            new ChangeEmployeeCommand(
                id, request.RowVersion, request.EmployeeNumber, request.EmployeeName, request.RetirementDate, UserName(user)),
            cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>OP-EMP-003 ユーザーの結び付け</summary>
    /// <param name="id">従業員 ID</param>
    /// <param name="request">結び付けるユーザー名（排他制御用の行バージョンを含む）</param>
    /// <returns>成功時は 204。権限がない場合は 403、排他競合は 409、対象なしは 404、検証・業務エラーは 422</returns>
    internal static async Task<NoContent> LinkUser(
        int id,
        LinkEmployeeUserRequest request,
        ClaimsPrincipal user,
        LinkEmployeeUserHandler handler,
        CancellationToken cancellationToken)
    {
        await handler.HandleAsync(
            new LinkEmployeeUserCommand(id, request.RowVersion, request.LoginUserName, UserName(user)), cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>OP-EMP-004 結び付けの解除</summary>
    /// <param name="id">従業員 ID</param>
    /// <param name="request">排他制御用の行バージョン</param>
    /// <returns>成功時は 204。権限がない場合は 403、排他競合は 409、対象なしは 404、検証・業務エラーは 422</returns>
    internal static async Task<NoContent> UnlinkUser(
        int id,
        EmployeeVersionRequest request,
        ClaimsPrincipal user,
        UnlinkEmployeeUserHandler handler,
        CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new UnlinkEmployeeUserCommand(id, request.RowVersion, UserName(user)), cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>OP-EMP-010 詳細取得</summary>
    /// <param name="id">従業員 ID</param>
    /// <returns>従業員の詳細。権限がない場合は 403、対象なしは 404</returns>
    internal static async Task<Ok<EmployeeDetailView>> Get(
        int id, GetEmployeeQuery query, CancellationToken cancellationToken) =>
        TypedResults.Ok(await query.ExecuteAsync(id, cancellationToken));

    /// <summary>OP-EMP-011 一覧取得</summary>
    /// <param name="criteria">検索条件（従業員番号か氏名の一部・退職した従業員を含めるか・ページ）</param>
    /// <returns>従業員の一覧（従業員番号順）。権限がない場合は 403</returns>
    internal static async Task<Ok<EmployeeListResult>> List(
        [AsParameters] EmployeeSearchCriteria criteria, ListEmployeesQuery query, CancellationToken cancellationToken) =>
        TypedResults.Ok(await query.ExecuteAsync(criteria, cancellationToken));
}

public sealed record RegisterEmployeeRequest(string EmployeeNumber, string EmployeeName);

public sealed record ChangeEmployeeRequest(int RowVersion, string EmployeeNumber, string EmployeeName, DateOnly? RetirementDate);

public sealed record LinkEmployeeUserRequest(int RowVersion, string LoginUserName);

public sealed record EmployeeVersionRequest(int RowVersion);

public sealed record EmployeeCreated(int Id);
