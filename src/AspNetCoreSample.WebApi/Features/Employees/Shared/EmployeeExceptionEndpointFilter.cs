using FluentValidation;

namespace AspNetCoreSample.WebApi.Features.Employees;

/// <summary>
/// 業務エラーを HTTP 応答へ変換する。検証・業務エラーは 422、排他競合(EMP-E010)は 409、対象なしは 404。
/// 上記以外の例外は変換せず、そのまま上位へ伝える。
/// </summary>
public sealed class EmployeeExceptionEndpointFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (ValidationException ex)
        {
            return TypedResults.UnprocessableEntity(new EmployeeErrorResponse(
                ex.Errors.Select(e => new EmployeeErrorItem(e.ErrorCode, e.ErrorMessage, e.PropertyName)).ToList()));
        }
        catch (EmployeeRuleException ex)
        {
            var response = new EmployeeErrorResponse([new EmployeeErrorItem(ex.ErrorCode, ex.Message, null)]);
            return ex.ErrorCode == EmployeeErrors.ConcurrencyConflict
                ? TypedResults.Conflict(response)
                : TypedResults.UnprocessableEntity(response);
        }
        catch (EmployeeNotFoundException ex)
        {
            return TypedResults.NotFound(new EmployeeErrorResponse(
                [new EmployeeErrorItem("NOT_FOUND", ex.Message, null)]));
        }
    }
}

public sealed record EmployeeErrorResponse(IReadOnlyList<EmployeeErrorItem> Errors);

public sealed record EmployeeErrorItem(string Code, string Message, string? Field);
