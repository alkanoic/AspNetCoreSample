using AspNetCoreSample.WebApi.Features.EmployeeScopes;

using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.WorkSchedules;

/// <summary>
/// 業務エラーを HTTP 応答へ変換する。検証・業務エラーは 422、排他競合(WRK-E011)は 409、対象なしは 404、本人以外の従業員は 403。
/// 上記以外の例外は変換せず、そのまま上位へ伝える。
/// </summary>
public sealed class WorkScheduleExceptionEndpointFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (ValidationException ex)
        {
            return TypedResults.UnprocessableEntity(new WorkScheduleErrorResponse(
                ex.Errors.Select(e => new WorkScheduleErrorItem(e.ErrorCode, e.ErrorMessage, e.PropertyName)).ToList()));
        }
        catch (WorkScheduleRuleException ex)
        {
            var response = new WorkScheduleErrorResponse([new WorkScheduleErrorItem(ex.ErrorCode, ex.Message, null)]);
            return ex.ErrorCode == WorkScheduleErrors.ConcurrencyConflict
                ? TypedResults.Conflict(response)
                : TypedResults.UnprocessableEntity(response);
        }
        catch (EmployeeOutOfScopeException)
        {
            return TypedResults.Forbid();
        }
        catch (WorkScheduleNotFoundException ex)
        {
            return TypedResults.NotFound(new WorkScheduleErrorResponse(
                [new WorkScheduleErrorItem("NOT_FOUND", ex.Message, null)]));
        }
    }
}

public sealed record WorkScheduleErrorResponse(IReadOnlyList<WorkScheduleErrorItem> Errors);

public sealed record WorkScheduleErrorItem(string Code, string Message, string? Field);
