using System.Security.Claims;

using AspNetCoreSample.WebApi.Features.EmployeeScopes;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// AGG-WRK-002 勤務実績の API。操作 1 つにつき Handler / Query 1 つへ委譲する。
/// 操作を呼べるロールと、本人以外の従業員を対象にできるロールは、<see cref="WorkActualPolicies"/> のポリシーで決まる
/// (ポリシーとロールの対応は role_policies テーブルで管理する)。
/// 例外は <see cref="WorkActualExceptionEndpointFilter"/> が HTTP 応答へ変換する。
/// </summary>
public static class WorkActualsEndpoints
{
    public static IEndpointRouteBuilder MapWorkActualsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/work-actuals")
            .WithTags("WorkActuals")
            .RequireAuthorization()
            .AddEndpointFilter<WorkActualExceptionEndpointFilter>()
            .WithMetadata(
                new ProducesResponseTypeMetadata(StatusCodes.Status401Unauthorized, typeof(void)),
                new ProducesResponseTypeMetadata(StatusCodes.Status403Forbidden, typeof(void)),
                new ProducesResponseTypeMetadata(StatusCodes.Status404NotFound, typeof(WorkActualErrorResponse), ["application/json"]),
                new ProducesResponseTypeMetadata(StatusCodes.Status409Conflict, typeof(WorkActualErrorResponse), ["application/json"]),
                new ProducesResponseTypeMetadata(StatusCodes.Status422UnprocessableEntity, typeof(WorkActualErrorResponse), ["application/json"]));

        group.MapPost("/", Register).WithName("WorkActuals_Register");
        group.MapPut("/{id:int}", Change).WithName("WorkActuals_Change");
        group.MapPost("/{id:int}/confirm", Confirm)
            .WithName("WorkActuals_Confirm")
            .RequireAuthorization(WorkActualPolicies.Confirm);
        group.MapPost("/{id:int}/unconfirm", Unconfirm)
            .WithName("WorkActuals_Unconfirm")
            .RequireAuthorization(WorkActualPolicies.Unconfirm);
        group.MapGet("/{id:int}", Get).WithName("WorkActuals_Get");
        group.MapGet("/", List).WithName("WorkActuals_List");

        return app;
    }

    private static string UserName(ClaimsPrincipal user) => user.Identity?.Name ?? "unknown";

    /// <summary>OP-WRK-101 登録</summary>
    /// <param name="request">登録内容</param>
    /// <returns>登録した勤務実績の ID（201）。権限がない場合は 403、検証・業務エラーは 422</returns>
    internal static async Task<Created<WorkActualCreated>> Register(
        RegisterWorkActualRequest request,
        ClaimsPrincipal user,
        EmployeeScopeResolver scopes,
        RegisterWorkActualHandler handler,
        CancellationToken cancellationToken)
    {
        var scope = await scopes.ResolveAsync(user, WorkActualPolicies.AllEmployees, cancellationToken);
        var id = await handler.HandleAsync(
            new RegisterWorkActualCommand(request.EmployeeId, request.WorkDate, request.Details, UserName(user), scope),
            cancellationToken);
        return TypedResults.Created($"/api/work-actuals/{id}", new WorkActualCreated(id));
    }

    /// <summary>OP-WRK-102 変更</summary>
    /// <param name="id">勤務実績 ID</param>
    /// <param name="request">変更内容（排他制御用の行バージョンを含む）。理由を省略すると、保存済みの理由は消える</param>
    /// <returns>成功時は 204。権限がない場合は 403、排他競合は 409、対象なしは 404、検証・業務エラーは 422</returns>
    internal static async Task<NoContent> Change(
        int id,
        ChangeWorkActualRequest request,
        ClaimsPrincipal user,
        EmployeeScopeResolver scopes,
        ChangeWorkActualHandler handler,
        CancellationToken cancellationToken)
    {
        var scope = await scopes.ResolveAsync(user, WorkActualPolicies.AllEmployees, cancellationToken);
        await handler.HandleAsync(
            new ChangeWorkActualCommand(id, request.RowVersion, request.Details, request.Reason, UserName(user), scope), cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>OP-WRK-103 確定</summary>
    /// <param name="id">勤務実績 ID</param>
    /// <param name="request">排他制御用の行バージョンと、理由（差異区分が「なし」でない場合は必須）</param>
    /// <returns>成功時は 204。権限がない場合は 403、排他競合は 409、対象なしは 404、検証・業務エラーは 422</returns>
    internal static async Task<NoContent> Confirm(
        int id,
        ConfirmWorkActualRequest request,
        ClaimsPrincipal user,
        ConfirmWorkActualHandler handler,
        CancellationToken cancellationToken)
    {
        await handler.HandleAsync(
            new ConfirmWorkActualCommand(id, request.RowVersion, request.Reason, UserName(user)), cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>OP-WRK-104 確定解除</summary>
    /// <param name="id">勤務実績 ID</param>
    /// <param name="request">排他制御用の行バージョン</param>
    /// <returns>成功時は 204。権限がない場合は 403、排他競合は 409、対象なしは 404、検証・業務エラーは 422</returns>
    internal static async Task<NoContent> Unconfirm(
        int id,
        UnconfirmWorkActualRequest request,
        ClaimsPrincipal user,
        UnconfirmWorkActualHandler handler,
        CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new UnconfirmWorkActualCommand(id, request.RowVersion, UserName(user)), cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>OP-WRK-110 詳細取得（予定との対比）</summary>
    /// <param name="id">勤務実績 ID</param>
    /// <returns>勤務実績の詳細と、確定済みの予定の時間帯。権限がない場合は 403、対象なしは 404</returns>
    internal static async Task<Ok<WorkActualDetailView>> Get(
        int id,
        ClaimsPrincipal user,
        EmployeeScopeResolver scopes,
        GetWorkActualQuery query,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await query.ExecuteAsync(id, await scopes.ResolveAsync(user, WorkActualPolicies.AllEmployees, cancellationToken), cancellationToken));

    /// <summary>OP-WRK-111 一覧取得</summary>
    /// <param name="criteria">検索条件（期間・従業員・状態・差異区分・ページ）</param>
    /// <returns>勤務実績の一覧。全従業員を対象にできない場合は、本人の分だけ。入力中の実績の差異区分は null</returns>
    internal static async Task<Ok<WorkActualListResult>> List(
        [AsParameters] WorkActualSearchCriteria criteria,
        ClaimsPrincipal user,
        EmployeeScopeResolver scopes,
        ListWorkActualsQuery query,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await query.ExecuteAsync(
            criteria, await scopes.ResolveAsync(user, WorkActualPolicies.AllEmployees, cancellationToken), cancellationToken));
}

public sealed record RegisterWorkActualRequest(
    int EmployeeId, DateOnly WorkDate, IReadOnlyList<WorkActualDetailInput> Details);

public sealed record ChangeWorkActualRequest(int RowVersion, IReadOnlyList<WorkActualDetailInput> Details, string? Reason);

public sealed record ConfirmWorkActualRequest(int RowVersion, string? Reason);

public sealed record UnconfirmWorkActualRequest(int RowVersion);

public sealed record WorkActualCreated(int Id);
