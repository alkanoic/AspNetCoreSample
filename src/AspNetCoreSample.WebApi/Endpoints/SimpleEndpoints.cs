using AspNetCoreSample.WebApi.Logging;
using AspNetCoreSample.WebApi.Resources;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Localization;

namespace AspNetCoreSample.WebApi.Endpoints;

/// <summary>
/// Simple 系エンドポイント（/api/Simple）
/// </summary>
public static class SimpleEndpoints
{
    public static IEndpointRouteBuilder MapSimpleEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/Simple").WithTags("Simple");

        group.MapGet("/", Get).WithName("Simple_Get");
        group.MapPost("/", SavePost).WithName("Simple_SavePost");
        group.MapPost("/Exception", Exception).WithName("Simple_Exception");
        group.MapGet("/Resource", Resource).WithName("Simple_Resource");

        return app;
    }

    /// <summary>入力値をそのまま返す</summary>
    /// <param name="input">入力値</param>
    /// <returns>入力値を含む出力</returns>
    internal static SimpleOutput Get(string? input)
    {
        return new SimpleOutput { Output = input };
    }

    /// <summary>入力値をそのまま返す（POST）</summary>
    /// <param name="input">入力</param>
    /// <returns>入力値を含む出力</returns>
    [Logging]
    internal static SimpleOutput SavePost(SimpleInput input)
    {
        return new SimpleOutput { Output = input.Input };
    }

    /// <summary>例外発生時の挙動確認用（常に 500 になる）</summary>
    /// <param name="input">入力</param>
    [Logging]
    internal static SimpleOutput Exception(SimpleInput input)
    {
        throw new ArgumentException("Exception test");
    }

    /// <summary>リソースファイルのローカライズ文字列を返す</summary>
    /// <returns>各リソースの文字列</returns>
    internal static Ok<SimpleResourceOutput> Resource(
        ISharedResource commonResource,
        IStringLocalizer<SharedResource> sharedLocalizer,
        IStringLocalizer<SimpleResource> localizer)
    {
        return TypedResults.Ok(new SimpleResourceOutput(
            ControllerResource: localizer["UserIdLength"].Value,
            SharedResource2: sharedLocalizer["UserIdLength"].Value,
            SharedResource: commonResource.RoleIdLength));
    }
}

/// <summary>Simple エンドポイント用リソース（Resources/Endpoints.SimpleResource*.resx）のマーカー</summary>
public sealed class SimpleResource;

/// <summary>Resource エンドポイントの出力</summary>
public sealed record SimpleResourceOutput(string ControllerResource, string SharedResource2, string SharedResource);
