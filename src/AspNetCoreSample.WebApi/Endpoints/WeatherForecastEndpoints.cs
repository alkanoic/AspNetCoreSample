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

    /// <summary>今後 5 日分のランダムな天気予報を返す</summary>
    /// <returns>天気予報の一覧</returns>
    internal static WeatherForecast[] Get()
    {
        return Enumerable.Range(1, 5).Select(index => new WeatherForecast
        {
            Date = DateTime.Now.AddDays(index),
            TemperatureC = Random.Shared.Next(-20, 55),
            Summary = Summaries[Random.Shared.Next(Summaries.Length)]
        })
        .ToArray();
    }

    /// <summary>受け取った天気予報をそのまま返す</summary>
    /// <param name="input">天気予報</param>
    /// <returns>入力と同じ天気予報</returns>
    internal static WeatherForecast SavePost(WeatherForecast input)
    {
        return input;
    }
}
