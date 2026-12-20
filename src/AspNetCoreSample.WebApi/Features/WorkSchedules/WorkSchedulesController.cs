using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// AGG-WRK-001 勤務予定の API。操作 1 つにつき Handler / Query 1 つへ委譲する。
/// 予定登録権限の判定は未実装で、認証済みであることだけを要求する(OPEN-WRK-002)。
/// 例外は <see cref="WorkScheduleExceptionFilterAttribute"/> が HTTP 応答へ変換する。
/// </summary>
[ApiController]
[Authorize]
[WorkScheduleExceptionFilter]
[Route("api/work-schedules")]
public sealed class WorkSchedulesController : ControllerBase
{
    private string UserName => User.Identity?.Name ?? "unknown";

    /// <summary>OP-WRK-001 登録</summary>
    [HttpPost]
    public async Task<ActionResult<WorkScheduleCreated>> Register(
        [FromBody] RegisterWorkScheduleRequest request,
        [FromServices] RegisterWorkScheduleHandler handler,
        CancellationToken cancellationToken)
    {
        var id = await handler.HandleAsync(
            new RegisterWorkScheduleCommand(request.EmployeeId, request.WorkDate, request.Details, UserName),
            cancellationToken);
        return CreatedAtAction(nameof(Get), new { id }, new WorkScheduleCreated(id));
    }

    /// <summary>OP-WRK-002 変更</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Change(
        int id,
        [FromBody] ChangeWorkScheduleRequest request,
        [FromServices] ChangeWorkScheduleHandler handler,
        CancellationToken cancellationToken)
    {
        await handler.HandleAsync(
            new ChangeWorkScheduleCommand(id, request.RowVersion, request.Details, UserName), cancellationToken);
        return NoContent();
    }

    /// <summary>OP-WRK-003 確定</summary>
    [HttpPost("{id:int}/confirm")]
    public async Task<IActionResult> Confirm(
        int id,
        [FromBody] WorkScheduleVersionRequest request,
        [FromServices] ConfirmWorkScheduleHandler handler,
        CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new ConfirmWorkScheduleCommand(id, request.RowVersion, UserName), cancellationToken);
        return NoContent();
    }

    /// <summary>OP-WRK-004 確定解除</summary>
    [HttpPost("{id:int}/unconfirm")]
    public async Task<IActionResult> Unconfirm(
        int id,
        [FromBody] WorkScheduleVersionRequest request,
        [FromServices] UnconfirmWorkScheduleHandler handler,
        CancellationToken cancellationToken)
    {
        await handler.HandleAsync(new UnconfirmWorkScheduleCommand(id, request.RowVersion, UserName), cancellationToken);
        return NoContent();
    }

    /// <summary>OP-WRK-010 詳細取得</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<WorkScheduleDetailView>> Get(
        int id,
        [FromServices] GetWorkScheduleQuery query,
        CancellationToken cancellationToken) =>
        await query.ExecuteAsync(id, cancellationToken);

    /// <summary>OP-WRK-011 一覧取得</summary>
    [HttpGet]
    public async Task<ActionResult<WorkScheduleListResult>> List(
        [FromQuery] WorkScheduleSearchCriteria criteria,
        [FromServices] ListWorkSchedulesQuery query,
        CancellationToken cancellationToken) =>
        await query.ExecuteAsync(criteria, cancellationToken);
}

public sealed record RegisterWorkScheduleRequest(
    int EmployeeId, DateOnly WorkDate, IReadOnlyList<WorkScheduleDetailInput> Details);

public sealed record ChangeWorkScheduleRequest(int RowVersion, IReadOnlyList<WorkScheduleDetailInput> Details);

public sealed record WorkScheduleVersionRequest(int RowVersion);

public sealed record WorkScheduleCreated(int Id);
