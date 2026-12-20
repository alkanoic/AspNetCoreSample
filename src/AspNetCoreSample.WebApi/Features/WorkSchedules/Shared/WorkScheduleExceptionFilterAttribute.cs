using FluentValidation;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// 業務エラーを HTTP 応答へ変換する。検証・業務エラーは 422、排他競合(WRK-E011)は 409、対象なしは 404。
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class WorkScheduleExceptionFilterAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        switch (context.Exception)
        {
            case ValidationException ex:
                context.Result = new ObjectResult(new WorkScheduleErrorResponse(
                    ex.Errors.Select(e => new WorkScheduleErrorItem(e.ErrorCode, e.ErrorMessage, e.PropertyName)).ToList()))
                { StatusCode = StatusCodes.Status422UnprocessableEntity };
                break;
            case WorkScheduleRuleException ex:
                context.Result = new ObjectResult(new WorkScheduleErrorResponse(
                    [new WorkScheduleErrorItem(ex.ErrorCode, ex.Message, null)]))
                {
                    StatusCode = ex.ErrorCode == WorkScheduleErrors.ConcurrencyConflict
                        ? StatusCodes.Status409Conflict
                        : StatusCodes.Status422UnprocessableEntity,
                };
                break;
            case WorkScheduleNotFoundException ex:
                context.Result = new NotFoundObjectResult(new WorkScheduleErrorResponse(
                    [new WorkScheduleErrorItem("NOT_FOUND", ex.Message, null)]));
                break;
            default:
                return;
        }

        context.ExceptionHandled = true;
    }
}

public sealed record WorkScheduleErrorResponse(IReadOnlyList<WorkScheduleErrorItem> Errors);

public sealed record WorkScheduleErrorItem(string Code, string Message, string? Field);
