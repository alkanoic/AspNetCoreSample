using FluentValidation;

using Microsoft.AspNetCore.Http.HttpResults;

namespace AspNetCoreSample.WebApi.Endpoints;

/// <summary>
/// FluentValidation 動作確認用エンドポイント（/api/Validation）
/// </summary>
public static class ValidationEndpoints
{
    public static IEndpointRouteBuilder MapValidationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/Validation", Post).WithName("Validation_Post").WithTags("Validation");
        return app;
    }

    /// <summary>FluentValidation による入力検証の動作確認</summary>
    /// <param name="data">検証対象の入力</param>
    /// <returns>検証成功なら 200、失敗なら項目ごとのエラー一覧を含む 400</returns>
    internal static Results<Ok, BadRequest<List<ValidationError>>> Post(InputData data)
    {
        var validationResult = new InputDataValidator().Validate(data);

        if (!validationResult.IsValid)
        {
            return TypedResults.BadRequest(CommonValidation.GetValidationErrors(validationResult));
        }

        return TypedResults.Ok();
    }
}

public class InputData
{
    public string? StringValue { get; set; }
    public int NumberValue { get; set; }
    public DateTime DateValue { get; set; }
}

public class InputDataValidator : AbstractValidator<InputData>
{
    public InputDataValidator()
    {
        RuleFor(x => x.StringValue)
            .NotEmpty().WithMessage("文字列は必須です")
            .MaximumLength(100).WithMessage("文字列は100文字以内で入力してください");

        RuleFor(x => x.NumberValue)
            .InclusiveBetween(1, 100).WithMessage("数値は1から100の範囲で入力してください");

        RuleFor(x => x.DateValue)
            .InclusiveBetween(DateTime.Now.AddYears(-1), DateTime.Now.AddYears(1))
            .WithMessage("日付は現在から1年前から1年後の範囲で入力してください");
    }
}
