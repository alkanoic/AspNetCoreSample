using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Logging;
using AspNetCoreSample.WebApi.Validators;

using Microsoft.AspNetCore.Http.HttpResults;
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

        group.MapGet("/", Get).WithName("DbAccess_Get");
        group.MapPost("/", Post).WithName("DbAccess_Post");

        return app;
    }

    /// <summary>Name の一覧を取得する</summary>
    /// <returns>Name の一覧</returns>
    internal static ValueTask<IEnumerable<Name>> Get(DbAccessHandler handler) => handler.Get();

    /// <summary>Name を登録する</summary>
    /// <param name="name">登録する Name</param>
    /// <returns>登録した Name（201）、検証エラー（400）、サーバーエラー（500）</returns>
    internal static ValueTask<Results<Created<Name>, BadRequest<List<ValidationError>>, InternalServerError<string>>> Post(Name name, DbAccessHandler handler)
        => handler.Post(name);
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
    public async ValueTask<Results<Created<Name>, BadRequest<List<ValidationError>>, InternalServerError<string>>> Post(Name name)
    {
        var validationResult = new NameValidator().Validate(name);

        if (!validationResult.IsValid)
        {
            return TypedResults.BadRequest(CommonValidation.GetValidationErrors(validationResult));
        }

        try
        {
            sampleContext.Names.Add(name);
            await sampleContext.SaveChangesAsync();
            return TypedResults.Created($"/api/DbAccess?id={name.Id}", name);
        }
        catch (Exception)
        {
            return TypedResults.InternalServerError("Internal server error");
        }
    }
}
