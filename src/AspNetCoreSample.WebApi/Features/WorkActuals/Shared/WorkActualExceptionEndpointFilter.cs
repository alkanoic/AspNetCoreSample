using AspNetCoreSample.WebApi.Features.EmployeeScopes;

using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.WorkActuals;

/// <summary>
/// 業務エラーを HTTP 応答へ変換する。検証・業務エラーは 422、排他競合(WRK-E111)は 409、対象なしは 404、本人以外の従業員は 403。
/// 上記以外の例外は変換せず、そのまま上位へ伝える。
/// </summary>
public sealed class WorkActualExceptionEndpointFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (ValidationException ex)
        {
            return TypedResults.UnprocessableEntity(new WorkActualErrorResponse(
                ex.Errors.Select(e => new WorkActualErrorItem(e.ErrorCode, e.ErrorMessage, e.PropertyName)).ToList()));
        }
        catch (WorkActualRuleException ex)
        {
            var response = new WorkActualErrorResponse([new WorkActualErrorItem(ex.ErrorCode, ex.Message, null)]);
            return ex.ErrorCode == WorkActualErrors.ConcurrencyConflict
                ? TypedResults.Conflict(response)
                : TypedResults.UnprocessableEntity(response);
        }
        catch (EmployeeOutOfScopeException)
        {
            return TypedResults.Forbid();
        }
        catch (WorkActualNotFoundException ex)
        {
            return TypedResults.NotFound(new WorkActualErrorResponse(
                [new WorkActualErrorItem("NOT_FOUND", ex.Message, null)]));
        }
    }
}

public sealed record WorkActualErrorResponse(IReadOnlyList<WorkActualErrorItem> Errors);

public sealed record WorkActualErrorItem(string Code, string Message, string? Field);
