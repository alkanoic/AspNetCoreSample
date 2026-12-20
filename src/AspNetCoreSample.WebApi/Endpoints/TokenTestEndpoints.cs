using AspNetCoreSample.WebApi.Logging;

namespace AspNetCoreSample.WebApi.Endpoints;

/// <summary>
/// 認可動作確認用エンドポイント（/api/TokenTest）
/// </summary>
public static class TokenTestEndpoints
{
    public static IEndpointRouteBuilder MapTokenTestEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/TokenTest").WithTags("TokenTest");

        group.MapGet("/Sample", Sample).WithName("TokenTest_Sample").RequireAuthorization();
        group.MapGet("/SampleUser", SampleUser).WithName("TokenTest_SampleUser").RequireAuthorization("User");
        group.MapGet("/SampleAdmin", SampleAdmin).WithName("TokenTest_SampleAdmin").RequireAuthorization("Admin");

        return app;
    }

    [Logging]
    public static ValueTask<string> Sample(string sample) => ValueTask.FromResult(sample);

    [Logging]
    public static ValueTask<string> SampleUser(string sample) => ValueTask.FromResult(sample);

    [Logging]
    public static ValueTask<string> SampleAdmin(string sample) => ValueTask.FromResult(sample);
}
