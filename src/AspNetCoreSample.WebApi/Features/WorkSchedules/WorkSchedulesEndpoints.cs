using System.Security.Claims;

using AspNetCoreSample.WebApi.Features.EmployeeScopes;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// AGG-WRK-001 勤務予定の API。操作 1 つにつき Handler / Query 1 つへ委譲する。
/// 操作を呼べるロールと、本人以外の従業員を対象にできるロールは、<see cref="WorkSchedulePolicies"/> のポリシーで決まる
/// (ポリシーとロールの対応は role_policies テーブルで管理する)。
/// 例外は <see cref="WorkScheduleExceptionEndpointFilter"/> が HTTP 応答へ変換する。
/// </summary>
public static class WorkSchedulesEndpoints
{
    public static IEndpointRouteBuilder MapWorkSchedulesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/work-schedules")
            .WithTags("WorkSchedules")
            .RequireAuthorization()
            .AddEndpointFilter<WorkScheduleExceptionEndpointFilter>()
            .WithMetadata(
                new ProducesResponseTypeMetadata(StatusCodes.Status401Unauthorized, typeof(void)),
                new ProducesResponseTypeMetadata(StatusCodes.Status403Forbidden, typeof(void)),
                new ProducesResponseTypeMetadata(StatusCodes.Status404NotFound, typeof(WorkScheduleErrorResponse), ["application/json"]),
                new ProducesResponseTypeMetadata(StatusCodes.Status409Conflict, typeof(WorkScheduleErrorResponse), ["application/json"]),
                new ProducesResponseTypeMetadata(StatusCodes.Status422UnprocessableEntity, typeof(WorkScheduleErrorResponse), ["application/json"]));

        group.MapPost("/", Register)
            .WithName("WorkSchedules_Register")
            .RequireAuthorization(WorkSchedulePolicies.Register);
        group.MapPut("/{id:int}", Change).WithName("WorkSchedules_Change");
        group.MapPost("/{id:int}/confirm", Confirm)
            .WithName("WorkSchedules_Confirm")
            .RequireAuthorization(WorkSchedulePolicies.Confirm);
        group.MapPost("/{id:int}/unconfirm", Unconfirm)
            .WithName("WorkSchedules_Unconfirm")
            .RequireAuthorization(WorkSchedulePolicies.Unconfirm);
        group.MapGet("/{id:int}", Get).WithName("WorkSchedules_Get");
        group.MapGet("/", List).WithName("WorkSchedules_List");

        return app;
    }

    private static string UserName(ClaimsPrincipal user) => user.Identity?.Name ?? "unknown";

    /// <summary>OP-WRK-001 登録</summary>
    /// <param name="request">登録内容</param>
    /// <returns>登録した勤務予定の ID（201）。権限がない場合は 403、検証・業務エラーは 422</returns>
    internal static async Task<Created<WorkScheduleCreated>> Register(
        RegisterWorkScheduleRequest request,
        ClaimsPrincipal user,
        EmployeeScopeResolver scopes,
        RegisterWorkScheduleHandler handler,
        CancellationToken cancellationToken)
    {
        var scope = await scopes.ResolveAsync(user, WorkSchedulePolicies.AllEmployees, cancellationToken);
        var id = await handler.HandleAsync(
            new RegisterWorkScheduleCommand(request.EmployeeId, request.WorkDate, request.Details, UserName(user), scope),
            cancellationToken);
        return TypedResults.Created($"/api/work-schedules/{id}", new WorkScheduleCreated(id));
    }

    /// <summary>OP-WRK-002 変更</summary>
    /// <param name="id">勤務予定 ID</param>
    /// <param name="request">変更内容（排他制御用の行バージョンを含む）</param>
    /// <returns>成功時は 204。権限がない場合は 403、排他競合は 409、対象なしは 404、検証・業務エラーは 422</returns>
    internal static async Task<NoContent> Change(
        int id,
        ChangeWorkScheduleRequest request,
        ClaimsPrincipal user,
        EmployeeScopeResolver scopes,
        ChangeWorkScheduleHandler handler,
        CancellationToken cancellationToken)
    {
        var scope = await scopes.ResolveAsync(user, WorkSchedulePolicies.AllEmployees, cancellationToken);
        await handler.HandleAsync(
            new ChangeWorkScheduleCommand(id, request.RowVersion, request.Details, UserName(user), scope), cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>OP-WRK-003 確定</summary>
    /// <param name="id">勤務予定 ID</param>
    /// <param name="request">排他制御用の行バージョン</param>
    /// <returns>成功時は 204。権限がない場合は 403、排他競合は 409、対象なしは 404、検証・業務エラーは 422</returns>
    internal static async Task<NoContent> Confirm(
        int id,
        WorkScheduleVersionRequest request,
        ClaimsPrincipal user,
        ConfirmWorkScheduleHandler handler,
        CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ConfirmWorkScheduleCommand(id, request.RowVersion, UserName(user)), cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>OP-WRK-004 確定解除</summary>
    /// <param name="id">勤務予定 ID</param>
    /// <param name="request">排他制御用の行バージョン</param>
    /// <returns>成功時は 204。権限がない場合は 403、排他競合は 409、対象なしは 404、検証・業務エラーは 422</returns>
    internal static async Task<NoContent> Unconfirm(
        int id,
        WorkScheduleVersionRequest request,
        ClaimsPrincipal user,
        UnconfirmWorkScheduleHandler handler,
        CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new UnconfirmWorkScheduleCommand(id, request.RowVersion, UserName(user)), cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>OP-WRK-010 詳細取得</summary>
    /// <param name="id">勤務予定 ID</param>
    /// <returns>勤務予定の詳細。権限がない場合は 403、対象なしは 404</returns>
    internal static async Task<Ok<WorkScheduleDetailView>> Get(
        int id,
        ClaimsPrincipal user,
        EmployeeScopeResolver scopes,
        GetWorkScheduleQuery query,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await query.ExecuteAsync(id, await scopes.ResolveAsync(user, WorkSchedulePolicies.AllEmployees, cancellationToken), cancellationToken));

    /// <summary>OP-WRK-011 一覧取得</summary>
    /// <param name="criteria">検索条件（期間・従業員・状態・ページ）</param>
    /// <returns>勤務予定の一覧。全従業員を対象にできない場合は、本人の分だけ</returns>
    internal static async Task<Ok<WorkScheduleListResult>> List(
        [AsParameters] WorkScheduleSearchCriteria criteria,
        ClaimsPrincipal user,
        EmployeeScopeResolver scopes,
        ListWorkSchedulesQuery query,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await query.ExecuteAsync(
            criteria, await scopes.ResolveAsync(user, WorkSchedulePolicies.AllEmployees, cancellationToken), cancellationToken));
}

public sealed record RegisterWorkScheduleRequest(
    int EmployeeId, DateOnly WorkDate, IReadOnlyList<WorkScheduleDetailInput> Details);

public sealed record ChangeWorkScheduleRequest(int RowVersion, IReadOnlyList<WorkScheduleDetailInput> Details);

public sealed record WorkScheduleVersionRequest(int RowVersion);

public sealed record WorkScheduleCreated(int Id);
