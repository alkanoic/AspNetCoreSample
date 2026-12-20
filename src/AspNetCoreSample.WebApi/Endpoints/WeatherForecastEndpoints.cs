namespace AspNetCoreSample.WebApi.Endpoints;

/// <summary>
/// 天気予報エンドポイント（/api/WeatherForecast）
/// </summary>
public static class WeatherForecastEndpoints
{
    private static readonly string[] Summaries =
    [
        "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
    ];

    public static IEndpointRouteBuilder MapWeatherForecastEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/WeatherForecast").WithTags("WeatherForecast");

        group.MapGet("/", Get).WithName("WeatherForecast_Get");
        group.MapPost("/", SavePost).WithName("WeatherForecast_SavePost");

        return app;
    }

    private static WeatherForecast[] Get()
    {
        return Enumerable.Range(1, 5).Select(index => new WeatherForecast
        {
            Date = DateTime.Now.AddDays(index),
            TemperatureC = Random.Shared.Next(-20, 55),
            Summary = Summaries[Random.Shared.Next(Summaries.Length)]
        })
        .ToArray();
    }

    private static WeatherForecast SavePost(WeatherForecast input)
    {
        return input;
    }
}
