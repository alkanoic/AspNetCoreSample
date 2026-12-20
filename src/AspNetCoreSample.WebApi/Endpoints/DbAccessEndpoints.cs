using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Logging;
using AspNetCoreSample.WebApi.Validators;

using Microsoft.EntityFrameworkCore;

namespace AspNetCoreSample.WebApi.Endpoints;

/// <summary>
/// DBアクセスエンドポイント（/api/DbAccess）
/// </summary>
public static class DbAccessEndpoints
{
    public static IEndpointRouteBuilder MapDbAccessEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/DbAccess").WithTags("DbAccess");

        group.MapGet("/", (DbAccessHandler handler) => handler.Get()).WithName("DbAccess_Get");
        group.MapPost("/", (Name name, DbAccessHandler handler) => handler.Post(name)).WithName("DbAccess_Post");

        return app;
    }
}

/// <summary>
/// DbAccess の処理本体。[Logging]（Fody）で DbContext が引数ログに出ないよう、
/// DbContext はコンストラクタ注入にしている。
/// </summary>
public class DbAccessHandler(SampleContext sampleContext)
{
    [Logging]
    public async ValueTask<IEnumerable<Name>> Get()
    {
        return await sampleContext.Names.ToListAsync();
    }

    [Logging]
    public async ValueTask<IResult> Post(Name name)
    {
        var validationResult = new NameValidator().Validate(name);

        if (!validationResult.IsValid)
        {
            return Results.BadRequest(CommonValidation.GetValidationErrors(validationResult));
        }

        try
        {
            sampleContext.Names.Add(name);
            await sampleContext.SaveChangesAsync();
            return Results.Created($"/api/DbAccess?id={name.Id}", name);
        }
        catch (Exception)
        {
            return Results.Json("Internal server error", statusCode: StatusCodes.Status500InternalServerError);
        }
    }
}
