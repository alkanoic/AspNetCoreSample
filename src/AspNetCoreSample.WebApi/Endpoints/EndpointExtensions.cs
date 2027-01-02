using AspNetCoreSample.WebApi.Features.Employees;
using AspNetCoreSample.WebApi.Features.WorkActuals;
using AspNetCoreSample.WebApi.Features.WorkSchedules;

namespace AspNetCoreSample.WebApi.Endpoints;

/// <summary>
/// 全 Minimal API エンドポイントの登録をまとめる。
/// エンドポイントを追加する場合は、Program.cs ではなくここに追記する。
/// </summary>
public static class EndpointExtensions
{
    public static IEndpointRouteBuilder MapAllEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapSimpleEndpoints();
        app.MapQrCodeEndpoints();
        app.MapWeatherForecastEndpoints();
        app.MapTokenEndpoints();
        app.MapTokenTestEndpoints();
        app.MapValidationEndpoints();
        app.MapDbAccessEndpoints();
        app.MapKeycloakEndpoints();
        app.MapMeEndpoints();
        app.MapEmployeesEndpoints();
        app.MapWorkSchedulesEndpoints();
        app.MapWorkActualsEndpoints();

        return app;
    }
}
