using FluentValidation;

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

    private static IResult Post(InputData data)
    {
        var validationResult = new InputDataValidator().Validate(data);

        if (!validationResult.IsValid)
        {
            return Results.BadRequest(CommonValidation.GetValidationErrors(validationResult));
        }

        return Results.Ok();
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
