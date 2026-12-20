using AspNetCoreSample.WebApi.Logging;
using AspNetCoreSample.WebApi.Resources;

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

    private static SimpleOutput Get(string? input)
    {
        return new SimpleOutput { Output = input };
    }

    [Logging]
    private static SimpleOutput SavePost(SimpleInput input)
    {
        return new SimpleOutput { Output = input.Input };
    }

    [Logging]
    private static SimpleOutput Exception(SimpleInput input)
    {
        throw new ArgumentException("Exception test");
    }

    private static IResult Resource(
        ISharedResource commonResource,
        IStringLocalizer<SharedResource> sharedLocalizer,
        IStringLocalizer<SimpleResource> localizer)
    {
        return Results.Ok(new
        {
            ControllerResource = localizer["UserIdLength"].Value,
            SharedResource2 = sharedLocalizer["UserIdLength"].Value,
            SharedResource = commonResource.RoleIdLength
        });
    }
}

/// <summary>Simple エンドポイント用リソース（Resources/Endpoints.SimpleResource*.resx）のマーカー</summary>
public sealed class SimpleResource;
